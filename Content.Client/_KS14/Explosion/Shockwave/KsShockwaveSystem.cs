using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Particles;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;

namespace Content.Client._KS14.Explosion.Shockwave;

/// <summary>
///     Gives an explosion its shockwave, which <see cref="KsShockwaveOverlay"/> draws, and takes it away once it has died out.
/// </summary>
public sealed partial class KsShockwaveSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private KsShockwaveReachSystem _reachSystem = default!;
    [Dependency] private KsParticlesSystem _particlesSystem = default!;
    [Dependency] private EntityQuery<KsShockwaveComponent> _shockwaveQuery = default!;

    /// <summary>
    ///     The most waves there are at once. A new one replaces the oldest.
    /// </summary>
    public const int MaxShockwaves = 4;

    private bool _reducedMotion;
    private int _lastSerial;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, CCVars.ReducedMotion, value => _reducedMotion = value, true);
    }

    /// <summary>
    ///     Sends out an explosion's wave.
    /// </summary>
    public void Start(Entity<KsExplosionEffectComponent> effect)
    {
        if (effect.Comp.Rings == 0)
            return;

        MakeRoom();

        var component = AddComp<KsShockwaveComponent>(effect.Owner);
        component.Curve = new KsShockwaveCurve(effect.Comp.Rings);
        component.Distorts = !_reducedMotion;
        component.Serial = ++_lastSerial;
        effect.Comp.LastUntil(component.Curve.Duration);
    }

    private void MakeRoom()
    {
        var count = 0;
        var oldestAge = float.NegativeInfinity;
        EntityUid? oldestUid = null;

        var query = AllEntityQuery<KsShockwaveComponent, KsExplosionEffectComponent>();
        while (query.MoveNext(out var uid, out _, out var effectComponent))
        {
            count++;
            if (effectComponent.Age <= oldestAge)
                continue;

            oldestAge = effectComponent.Age;
            oldestUid = uid;
        }

        if (count >= MaxShockwaves && oldestUid is { } removedUid)
            RemComp<KsShockwaveComponent>(removedUid);
    }

    public void Advance(Entity<KsExplosionEffectComponent> effect)
    {
        if (!_shockwaveQuery.TryComp(effect.Owner, out var component))
            return;

        component.Reach ??= MeasureReach(effect.Owner, component.Curve);
        PushThings((effect.Owner, component), component.Reach, effect.Comp.Age);

        // Smoke can go on for seconds after this.
        if (effect.Comp.Age >= component.Curve.Duration)
            RemComp(effect.Owner, component);
    }

    /// <summary>
    ///     Shoves aside what the wave ran over since the last time.
    /// </summary>
    private void PushThings(Entity<KsShockwaveComponent> wave, KsShockwaveReach reach, float age)
    {
        var component = wave.Comp;
        var radius = component.Curve.Evaluate(age).Radius;
        if (radius <= component.PushedRadius)
            return;

        var coordinates = _transformSystem.GetMapCoordinates(wave.Owner);
        var front = new KsShockwaveFront(coordinates.Position, GetRotation(wave.Owner), reach, component.Curve, component.PushedRadius, radius);
        component.PushedRadius = radius;
        _particlesSystem.Push(coordinates.MapId, front, component.Serial, age);
    }

    private KsShockwaveReach MeasureReach(EntityUid uid, KsShockwaveCurve curve)
    {
        // To the outer edge of the ring where it ends.
        return _reachSystem.Measure(_transformSystem.GetMapCoordinates(uid), GetRotation(uid), curve.Reach + curve.Thickness / 2f);
    }

    /// <summary>
    ///     How the axes of a wave's <see cref="KsShockwaveComponent.Reach"/> are turned on the map: with the grid it is on.
    /// </summary>
    public Angle GetRotation(EntityUid uid)
    {
        return Transform(uid).GridUid is { } gridUid ? _transformSystem.GetWorldRotation(gridUid) : Angle.Zero;
    }
}
