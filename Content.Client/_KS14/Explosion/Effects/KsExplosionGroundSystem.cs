using System.Linq;
using Content.Client._KS14.GroundEffect;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Finds the <see cref="KsExplosionSurfacePrototype"/>s under an explosion.
/// </summary>
public sealed partial class KsExplosionGroundSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private TurfSystem _turfSystem = default!;
    [Dependency] private KsGroundEffectLookupSystem _groundEffectLookupSystem = default!;
    [Dependency] private EntityQuery<KsExplosionSurfaceSourceComponent> _sourceQuery = default!;
    [Dependency] private EntityQuery<GravityComponent> _gravityQuery = default!;

    /// <summary>
    ///     Any tile that names no surface, and where there is no floor but there is gravity.
    /// </summary>
    public static readonly ProtoId<KsExplosionSurfacePrototype> FloorSurface = "KsExplosionSurfaceFloor";

    public static readonly ProtoId<KsExplosionSurfacePrototype> SpaceSurface = "KsExplosionSurfaceSpace";

    /// <summary>
    ///     The most a liquid is brightened by: drops of it in the air are paler than a pool on the floor, and blood would be
    ///         next to black.
    /// </summary>
    private const float MaxLiquidBrightening = 2f;

    /// <summary>
    ///     What tiles changed since the last frame were before. The server breaks the first tiles in the very tick an
    ///         explosion starts, so they arrive together and the floor may be gone by the time the explosion looks at it.
    /// </summary>
    private readonly Dictionary<(EntityUid GridUid, Vector2i Indices), Tile> _changedTiles = new();

    [SubscribeLocalEvent]
    private void OnTileChanged(ref TileChangedEvent args)
    {
        foreach (var change in args.Changes)
        {
            // Ground that only just came into view was nothing before.
            if (!change.OldTile.IsEmpty)
                _changedTiles.TryAdd((args.Entity.Owner, change.GridIndices), change.OldTile);
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);
        _changedTiles.Clear();
    }

    /// <summary>
    ///     What is under <paramref name="uid"/>, or was before this frame.
    /// </summary>
    public KsExplosionGround Read(EntityUid uid)
    {
        return Read(_transformSystem.GetMapCoordinates(uid));
    }

    /// <inheritdoc cref="Read(EntityUid)"/>
    public KsExplosionGround Read(MapCoordinates coordinates)
    {
        if (!_mapSystem.TryFindGridAt(coordinates, out var gridUid, out var gridComponent))
            return WithoutFloor(coordinates.MapId);

        var indices = _mapSystem.TileIndicesFor(gridUid, gridComponent, coordinates);
        if (!_changedTiles.TryGetValue((gridUid, indices), out var tile) &&
            !_mapSystem.TryGetTile(gridComponent, indices, out tile) ||
            _turfSystem.IsSpace(tile))
            return WithoutFloor(coordinates.MapId);

        var layers = GetLayersOnTile((gridUid, gridComponent), indices).ToList();
        if (layers.All(layer => !layer.Surface.Covers))
            layers.Add(new KsExplosionGroundLayer(ProtoMan.Index(GetTileSurface(tile)), Color.White));

        return new KsExplosionGround(true, layers);
    }

    /// <summary>
    ///     Open space and lattice: weightless only if the map has no gravity. A grid's own has no say, as nothing under
    ///         it holds anything down out here.
    /// </summary>
    private KsExplosionGround WithoutFloor(MapId mapId)
    {
        var hasGravity = _mapSystem.TryGetMap(mapId, out var mapUid) &&
            _gravityQuery.TryComp(mapUid, out var gravityComponent) &&
            gravityComponent.Enabled;

        var surface = hasGravity ? FloorSurface : SpaceSurface;
        return new KsExplosionGround(false, [new KsExplosionGroundLayer(ProtoMan.Index(surface), Color.White)]);
    }

    private ProtoId<KsExplosionSurfacePrototype> GetTileSurface(Tile tile)
    {
        var definition = _turfSystem.GetContentTileDefinition(tile);
        if (definition.KsExplosionSurface is { } surface)
            return surface;

        return ProtoMan.TryIndex(definition.KsGroundEffect, out var groundEffect) && groundEffect.ExplosionSurface is { } groundSurface
            ? groundSurface
            : FloorSurface;
    }

    /// <summary>
    ///     What lies on a tile: carpets, and water.
    /// </summary>
    private IEnumerable<KsExplosionGroundLayer> GetLayersOnTile(Entity<MapGridComponent> grid, Vector2i indices)
    {
        var effectIndex = _groundEffectLookupSystem.ResolveAnchoredEffect(grid, indices, out var tint);
        if (_groundEffectLookupSystem.TryGetEffect(effectIndex, out var effect) &&
            ProtoMan.TryIndex(effect.ExplosionSurface, out var effectSurface))
            yield return new KsExplosionGroundLayer(effectSurface, Brighten(tint));

        var anchoredUids = _mapSystem.GetAnchoredEntitiesEnumerator(grid.Owner, grid.Comp, indices);
        while (anchoredUids.MoveNext(out var anchoredUid))
        {
            if (_sourceQuery.TryComp(anchoredUid.Value, out var sourceComponent))
                yield return new KsExplosionGroundLayer(ProtoMan.Index(sourceComponent.Surface), Color.White);
        }
    }

    private static Color Brighten(Color color)
    {
        var brightest = MathF.Max(color.R, MathF.Max(color.G, color.B));
        var scale = brightest > 0f ? MathF.Min(MaxLiquidBrightening, 1f / brightest) : 1f;
        return new Color(color.R * scale, color.G * scale, color.B * scale, color.A);
    }
}
