using System.Numerics;
using Content.Shared.Explosion.Components;
using Content.Shared.Physics;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Random;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;
using DependencyAttribute = Robust.Shared.IoC.DependencyAttribute;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Works out an explosion's fireballs, and lights them ring by ring. <see cref="KsExplosionFireOverlay"/> draws them.
/// </summary>
public sealed partial class KsExplosionFireSystem : EntitySystem
{
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private IRobustRandom _robustRandom = default!;
    [Dependency] private AppearanceSystem _appearanceSystem = default!;
    [Dependency] private KsExplosionStageSystem _stageSystem = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private EntityQuery<FixturesComponent> _fixturesQuery = default!;
    [Dependency] private EntityQuery<KsExplosionFireComponent> _fireQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    /// <summary>
    ///     The most fireballs one explosion draws on one grid. Past it, some are skipped evenly and the rest grow to cover
    ///         for them.
    /// </summary>
    public const int MaxFireballs = 300;

    private const float MaxThinningScale = 1.6f;

    /// <summary>
    ///     The least of a tile that has to be wall for fire to stop at it. A thin window has fire on both sides.
    /// </summary>
    private const float MinWallArea = 0.5f;

    public void Start(Entity<KsExplosionEffectComponent> effect, ExplosionVisualsComponent explosion)
    {
        if (effect.Comp.Visuals.FireSprite is not { } fireSprite || effect.Comp.Rings == 0)
            return;

        var component = AddComp<KsExplosionFireComponent>(effect.Owner);
        component.Unlaid = explosion;
        component.Reveal = new KsExplosionFireReveal(effect.Comp.Rings, effect.Comp.Visuals.FireDuration);
        component.Frames = GetFrames(fireSprite);
    }

    private Texture[] GetFrames(SpriteSpecifier.Rsi sprite)
    {
        var path = SpriteSpecifierSerializer.TextureRoot / sprite.RsiPath;
        if (_resourceCache.TryGetResource<RSIResource>(path, out var resource) &&
            resource.RSI.TryGetState(sprite.RsiState, out var state))
            return state.GetFrames(RsiDirection.South);

        Log.Error($"Explosion fire sprite {path}, state '{sprite.RsiState}', does not exist.");
        return [];
    }

    private void LayFireballs(KsExplosionFireComponent component, ExplosionVisualsComponent explosion, KsExplosionEffectComponent effect)
    {
        // At least the centre burns.
        var burningRings = Math.Max(1, (int)MathF.Ceiling(effect.Rings * effect.Visuals.FireReach));
        var radius = effect.Radius * effect.Visuals.FireReach;
        foreach (var (gridUid, rings) in explosion.Tiles)
        {
            if (!_gridQuery.TryComp(gridUid, out var gridComponent))
                continue;

            var walls = new HashSet<Vector2i>();
            var openTiles = GetOpenTiles((gridUid, gridComponent), rings, burningRings, walls);
            var fireballs = MakeFireballs(openTiles, walls, radius);
            component.Groups.Add(new KsExplosionFireGroup(gridUid, explosion.SpaceMatrix, gridComponent.TileSize, fireballs));
        }

        if (explosion.SpaceTiles is { } spaceRings)
        {
            var fireballs = MakeFireballs(GetRingsByTile(spaceRings, burningRings), [], radius);
            component.Groups.Add(new KsExplosionFireGroup(null, explosion.SpaceMatrix, explosion.SpaceTileSize, fireballs));
        }
    }

    private KsExplosionFireball[] MakeFireballs(Dictionary<Vector2i, int> openTiles, HashSet<Vector2i> walls, float radius)
    {
        var fireballs = Thin(KsExplosionFireLayout.Fill(openTiles, walls, radius, _robustRandom));

        // The largest are drawn last, over the small ones around them.
        fireballs.Reverse();
        return fireballs.ToArray();
    }

    private static List<KsExplosionFireball> Thin(List<KsExplosionFireball> fireballs)
    {
        if (fireballs.Count <= MaxFireballs)
            return fireballs;

        var step = (fireballs.Count + MaxFireballs - 1) / MaxFireballs;
        var scale = MathF.Min(MathF.Sqrt(step), MaxThinningScale);
        var kept = new List<KsExplosionFireball>();
        for (var i = 0; i < fireballs.Count; i += step)
            kept.Add(fireballs[i] with { Radius = fireballs[i].Radius * scale });

        return kept;
    }

    private static Dictionary<Vector2i, int> GetRingsByTile(Dictionary<int, List<Vector2i>> rings, int burningRings)
    {
        var ringsByTile = new Dictionary<Vector2i, int>();
        foreach (var (ring, tiles) in rings)
        {
            if (ring >= burningRings)
                continue;

            foreach (var tile in tiles)
                ringsByTile.TryAdd(tile, ring);
        }

        return ringsByTile;
    }

    /// <summary>
    ///     The tiles of an explosion that fire fits in. It counts walls among its tiles even where they withstand it.
    /// </summary>
    /// <param name="burningRings">How many of its rings have fire.</param>
    /// <param name="walls">Gets the walls among its tiles and right beside them.</param>
    private Dictionary<Vector2i, int> GetOpenTiles(
        Entity<MapGridComponent> grid,
        Dictionary<int, List<Vector2i>> rings,
        int burningRings,
        HashSet<Vector2i> walls)
    {
        var openTiles = GetRingsByTile(rings, burningRings);
        var nearby = new HashSet<Vector2i>();
        foreach (var tile in openTiles.Keys)
        {
            for (var x = -1; x <= 1; x++)
            {
                for (var y = -1; y <= 1; y++)
                    nearby.Add(tile + new Vector2i(x, y));
            }
        }

        foreach (var tile in nearby)
        {
            // One that went off inside a wall still burns there.
            if (!IsWall(grid, tile) || openTiles.TryGetValue(tile, out var ring) && ring == 0)
                continue;

            walls.Add(tile);
            openTiles.Remove(tile);
        }

        return openTiles;
    }

    private bool IsWall(Entity<MapGridComponent> grid, Vector2i tile)
    {
        var anchoredUids = _mapSystem.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, tile);
        while (anchoredUids.MoveNext(out var uid))
        {
            if (_fixturesQuery.TryComp(uid.Value, out var fixturesComponent) &&
                BlocksTile(fixturesComponent, grid.Comp.TileSize))
                return true;
        }

        return false;
    }

    private static bool BlocksTile(FixturesComponent fixtures, float tileSize)
    {
        foreach (var fixture in fixtures.Fixtures.Values)
        {
            if (!fixture.Hard || (fixture.CollisionLayer & (int)CollisionGroup.Impassable) == 0)
                continue;

            var bounds = fixture.Shape.ComputeAABB(Robust.Shared.Physics.Transform.Empty, 0);
            if (bounds.Width * bounds.Height >= MinWallArea * tileSize * tileSize)
                return true;
        }

        return false;
    }

    /// <summary>
    ///     Lights the rings that are due, and keeps the effect going until they have burnt out.
    /// </summary>
    public void Advance(Entity<KsExplosionEffectComponent> effect)
    {
        if (!_fireQuery.TryComp(effect.Owner, out var fireComponent) || fireComponent.Reveal.Finished)
            return;

        if (fireComponent.Unlaid is { } explosion && _stageSystem.IsInView(effect))
        {
            fireComponent.Unlaid = null;
            LayFireballs(fireComponent, explosion, effect.Comp);
        }

        var reveal = fireComponent.Reveal;
        var alreadyRevealed = reveal.Revealed;
        reveal.Advance(effect.Comp.Age, GetProgress(effect.Comp));

        for (var ring = alreadyRevealed; ring < reveal.Revealed; ring++)
            effect.Comp.LastUntil(reveal.GetStart(ring) + reveal.GetLife(ring) * KsExplosionFireLayout.MaxLifeScale);

        // Still waiting on the server.
        if (!reveal.Finished)
            effect.Comp.LastUntil(effect.Comp.Age + reveal.GetLife(reveal.Revealed));
    }

    /// <summary>
    ///     The last ring the server has dealt damage to, or the last there is once it is done.
    /// </summary>
    private int GetProgress(KsExplosionEffectComponent effect)
    {
        if (!TerminatingOrDeleted(effect.Source) &&
            _appearanceSystem.TryGetData(effect.Source, ExplosionAppearanceData.Progress, out int progress))
            return progress;

        return int.MaxValue;
    }
}
