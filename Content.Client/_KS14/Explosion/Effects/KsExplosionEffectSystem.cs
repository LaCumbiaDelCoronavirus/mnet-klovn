using System.Numerics;
using Content.Client._KS14.Explosion.Shockwave;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Starts an explosion's effects when the server's visuals entity arrives, runs their one clock, and ends them. The
///         parts each have a system: fire, light, particles, later sounds, shockwave and camera shake.
/// </summary>
public sealed partial class KsExplosionEffectSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private KsExplosionFireSystem _fireSystem = default!;
    [Dependency] private KsExplosionLightSystem _lightSystem = default!;
    [Dependency] private KsExplosionLookSystem _lookSystem = default!;
    [Dependency] private KsExplosionStageSystem _stageSystem = default!;
    [Dependency] private KsExplosionSoundSystem _soundSystem = default!;
    [Dependency] private KsExplosionShakeSystem _shakeSystem = default!;
    [Dependency] private KsShockwaveSystem _shockwaveSystem = default!;

    private static readonly EntProtoId EffectPrototype = "KsExplosionEffect";

    /// <summary>
    ///     How recent, in seconds, and how near, in tiles, another explosion is to crowd this one.
    /// </summary>
    public const float CrowdWindow = 0.75f;

    public const float CrowdRange = 12f;

    /// <summary>
    ///     With this many explosions around, a new one makes no shockwave.
    /// </summary>
    private const int ShockwaveMaxCrowd = 3;

    private const float MinRadius = 1f;
    private const float MaxRadius = 20f;

    /// <summary>
    ///     The most an effect ages in one frame, in seconds. A hitch, likely with a big explosion, drops time rather
    ///         than skipping the flash.
    /// </summary>
    private const float MaxFrameTime = 0.1f;

    public override void Initialize()
    {
        base.Initialize();

        // The views drawn last frame are cleared when the particles update.
        UpdatesBefore.Add(typeof(Particles.KsParticlesSystem));
    }

    /// <summary>
    ///     Starts our effect for the explosion <paramref name="source"/>. False if its type leaves its looks to upstream.
    /// </summary>
    public bool TryStart(Entity<ExplosionVisualsComponent> source)
    {
        if (!ProtoMan.TryIndex<ExplosionPrototype>(source.Comp.ExplosionType, out var explosionPrototype) ||
            !ProtoMan.TryIndex(explosionPrototype.KsVisuals, out var visuals))
            return false;

        var epicenter = source.Comp.Epicenter;

        // The map may have been deleted. There is then nowhere to show anything, upstream's included.
        if (_mapSystem.MapExists(epicenter.MapId))
            Start(source, epicenter, explosionPrototype, visuals);

        return true;
    }

    private void Start(
        Entity<ExplosionVisualsComponent> source,
        MapCoordinates epicenter,
        ExplosionPrototype explosionPrototype,
        KsExplosionVisualsPrototype visuals)
    {
        var rings = source.Comp.Intensity.Count;
        visuals = _lookSystem.Apply(visuals, rings, source.Comp.KsLook ?? explosionPrototype.KsLook);

        // Counted before this one exists.
        var crowd = CountCrowd(epicenter);

        var uid = Spawn(EffectPrototype, epicenter);
        var component = AddComp<KsExplosionEffectComponent>(uid);
        component.Visuals = visuals;
        component.Source = source.Owner;
        component.LastPosition = epicenter;
        component.Rings = rings;
        component.Radius = GetRadius(source.Comp);
        component.Tier = visuals.GetTier(rings);
        component.Crowd = crowd;
        component.LastUntil(CrowdWindow);

        Entity<KsExplosionEffectComponent> effect = (uid, component);
        _fireSystem.Start(effect, source.Comp);
        _lightSystem.Start(effect, explosionPrototype.LightColor);
        _stageSystem.Start(effect);
        _soundSystem.Start(effect);
        _shakeSystem.Shake(effect);

        if (visuals.Shockwave && component.Tier > KsExplosionTier.Tiny && crowd <= ShockwaveMaxCrowd)
            _shockwaveSystem.Start(effect);
    }

    /// <summary>
    ///     How many explosions went off near <paramref name="epicenter"/> just now.
    /// </summary>
    private int CountCrowd(MapCoordinates epicenter)
    {
        var count = 0;
        var query = AllEntityQuery<KsExplosionEffectComponent, TransformComponent>();
        while (query.MoveNext(out var component, out var transformComponent))
        {
            if (component.Age < CrowdWindow &&
                transformComponent.MapID == epicenter.MapId &&
                Vector2.DistanceSquared(_transformSystem.GetWorldPosition(transformComponent), epicenter.Position) < CrowdRange * CrowdRange)
                count++;
        }

        return count;
    }

    private static float GetRadius(ExplosionVisualsComponent explosion)
    {
        var tileCount = CountTiles(explosion.SpaceTiles);
        foreach (var tiles in explosion.Tiles.Values)
            tileCount += CountTiles(tiles);

        return Math.Clamp(MathF.Sqrt(tileCount / MathF.PI), MinRadius, MaxRadius);
    }

    private static int CountTiles(Dictionary<int, List<Vector2i>>? rings)
    {
        var count = 0;
        if (rings == null)
            return count;

        foreach (var tiles in rings.Values)
            count += tiles.Count;

        return count;
    }

    /// <summary>
    ///     Moves an effect whose grid was deleted, or went out of view, back onto the map where it was. False if the map
    ///         is gone too.
    /// </summary>
    private bool TryStayOnMap(Entity<KsExplosionEffectComponent> effect)
    {
        var transformComponent = Transform(effect.Owner);
        if (transformComponent.MapID != MapId.Nullspace)
        {
            effect.Comp.LastPosition = _transformSystem.GetMapCoordinates(transformComponent);
            return true;
        }

        if (!_mapSystem.TryGetMap(effect.Comp.LastPosition.MapId, out var mapUid))
            return false;

        _transformSystem.SetCoordinates(effect.Owner, new EntityCoordinates(mapUid.Value, effect.Comp.LastPosition.Position));
        return true;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        frameTime = MathF.Min(frameTime, MaxFrameTime);

        // Paused ones too: an effect on a grid that left view must still end.
        var query = AllEntityQuery<KsExplosionEffectComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            Entity<KsExplosionEffectComponent> effect = (uid, component);
            if (!TryStayOnMap(effect))
            {
                QueueDel(uid);
                continue;
            }

            component.Age += frameTime;

            // All of them run even on the last frame, as each may make the effect last longer.
            _fireSystem.Advance(effect);
            _lightSystem.Advance(effect);
            _stageSystem.Advance(effect);
            _soundSystem.Advance(effect);
            _shockwaveSystem.Advance(effect);

            if (component.Age >= component.EndAge)
                QueueDel(uid);
        }
    }
}
