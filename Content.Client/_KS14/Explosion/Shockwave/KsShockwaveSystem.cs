using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Particles;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared.CCVar;
using Content.Shared.Explosion.Components;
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
    [Dependency] private KsShockwaveDustSystem _dustSystem = default!;
    [Dependency] private KsShockwaveJoltSystem _joltSystem = default!;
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
    public void Start(Entity<KsExplosionEffectComponent> effect, ExplosionVisualsComponent explosion)
    {
        if (effect.Comp.Rings == 0)
            return;

        MakeRoom();

        var component = AddComp<KsShockwaveComponent>(effect.Owner);
        component.Curve = new KsShockwaveCurve(effect.Comp.Rings);
        component.BlastArea = new KsBlastArea(explosion);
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

        if (component.Reach == null)
        {
            var epicenter = _transformSystem.GetMapCoordinates(effect.Owner);
            component.Reach = _reachSystem.Measure(epicenter, GetRotation(effect.Owner), component.Curve.OuterReach);
            component.Mobs = _joltSystem.FindMobs(epicenter, component.Curve, component.BlastArea);
        }

        Sweep(effect, component, component.Reach);

        // Smoke can go on for seconds after this.
        if (effect.Comp.Age >= component.Curve.Duration)
            RemComp(effect.Owner, component);
    }

    /// <summary>
    ///     What the wave does to what it ran over since the last time: shoves the smoke aside, raises dust and jolts mobs.
    /// </summary>
    private void Sweep(Entity<KsExplosionEffectComponent> effect, KsShockwaveComponent component, KsShockwaveReach reach)
    {
        var age = effect.Comp.Age;
        var radius = component.Curve.Evaluate(age).Radius;
        if (radius <= component.PushedRadius)
            return;

        var coordinates = _transformSystem.GetMapCoordinates(effect.Owner);
        var front = new KsShockwaveFront(coordinates.Position, GetRotation(effect.Owner), reach, component.Curve, component.PushedRadius, radius);
        component.PushedRadius = radius;
        _particlesSystem.Push(coordinates.MapId, front, component.Serial, age);
        _dustSystem.Raise(effect, coordinates.MapId, front, ref component.DustUid);
        _joltSystem.Jolt(component.Mobs, coordinates.MapId, front);
    }

    /// <summary>
    ///     How the axes of a wave's <see cref="KsShockwaveComponent.Reach"/> are turned on the map: with the grid it is on.
    /// </summary>
    public Angle GetRotation(EntityUid uid)
    {
        return Transform(uid).GridUid is { } gridUid ? _transformSystem.GetWorldRotation(gridUid) : Angle.Zero;
    }
}
