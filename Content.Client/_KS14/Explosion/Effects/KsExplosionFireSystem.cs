using System.Numerics;
using Content.Shared.Explosion.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map.Components;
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
    [Dependency] private EntityQuery<KsExplosionFireComponent> _fireQuery = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    /// <summary>
    ///     The most fireballs one explosion draws. Past it, tiles are skipped evenly and the rest grow to cover them.
    /// </summary>
    public const int MaxFireballs = 300;

    private const float MaxThinningScale = 1.6f;

    /// <summary>
    ///     How much a fireball varies from the next: later by up to this many seconds, larger by up to this share, and
    ///         off its tile's centre by up to this far either way, in metres.
    /// </summary>
    private const float MaxDelay = 0.03f;

    private const float ScaleVariation = 0.35f;
    private const float PositionVariation = 0.15f;

    public void Start(Entity<KsExplosionEffectComponent> effect, ExplosionVisualsComponent explosion)
    {
        if (effect.Comp.Visuals.FireSprite is not { } fireSprite || effect.Comp.Rings == 0)
            return;

        var component = AddComp<KsExplosionFireComponent>(effect.Owner);
        component.Reveal = new KsExplosionFireReveal(effect.Comp.Rings, effect.Comp.Visuals.FireDuration);
        component.Size = effect.Comp.Visuals.FireSize;
        component.Frames = GetFrames(fireSprite);
        AddGroups(component, explosion);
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

    private void AddGroups(KsExplosionFireComponent component, ExplosionVisualsComponent explosion)
    {
        var sources = new List<(EntityUid? GridUid, int TileSize, Dictionary<int, List<Vector2i>> Rings)>();
        foreach (var (gridUid, rings) in explosion.Tiles)
        {
            if (_gridQuery.TryComp(gridUid, out var gridComponent))
                sources.Add((gridUid, gridComponent.TileSize, rings));
        }

        if (explosion.SpaceTiles is { } spaceTiles)
            sources.Add((null, explosion.SpaceTileSize, spaceTiles));

        var tileCount = 0;
        foreach (var (_, _, rings) in sources)
        {
            foreach (var tiles in rings.Values)
                tileCount += tiles.Count;
        }

        var step = Math.Max(1, (tileCount + MaxFireballs - 1) / MaxFireballs);
        var index = 0;
        foreach (var (gridUid, tileSize, rings) in sources)
        {
            var fireballs = MakeFireballs(rings, tileSize, step, ref index);
            component.Groups.Add(new KsExplosionFireGroup(gridUid, explosion.SpaceMatrix, fireballs));
        }
    }

    /// <param name="step">Only every this many tiles gets one.</param>
    /// <param name="index">Tiles seen so far, across groups.</param>
    private KsExplosionFireball[] MakeFireballs(Dictionary<int, List<Vector2i>> rings, int tileSize, int step, ref int index)
    {
        var thinningScale = MathF.Min(MathF.Sqrt(step), MaxThinningScale);
        var fireballs = new List<KsExplosionFireball>();

        foreach (var (ring, tiles) in rings)
        {
            foreach (var tile in tiles)
            {
                if (index++ % step != 0)
                    continue;

                var offset = _robustRandom.NextVector2Box(PositionVariation, PositionVariation);
                fireballs.Add(new KsExplosionFireball(
                    (tile + Vector2Helpers.Half) * tileSize + offset,
                    ring,
                    Delay: _robustRandom.NextFloat(MaxDelay),
                    Scale: thinningScale * _robustRandom.NextFloat(1f, 1f + ScaleVariation),
                    Rotation: _robustRandom.NextAngle()));
            }
        }

        return fireballs.ToArray();
    }

    /// <summary>
    ///     Lights the rings that are due, and keeps the effect going until they have burnt out.
    /// </summary>
    public void Advance(Entity<KsExplosionEffectComponent> effect)
    {
        if (!_fireQuery.TryComp(effect.Owner, out var fireComponent) || fireComponent.Reveal.Finished)
            return;

        var reveal = fireComponent.Reveal;
        var alreadyRevealed = reveal.Revealed;
        reveal.Advance(effect.Comp.Age, GetProgress(effect.Comp));

        for (var ring = alreadyRevealed; ring < reveal.Revealed; ring++)
            effect.Comp.LastUntil(reveal.GetStart(ring) + MaxDelay + reveal.GetLife(ring));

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
