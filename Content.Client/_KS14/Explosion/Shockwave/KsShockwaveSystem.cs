using Content.Client._KS14.Explosion.Effects;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;

namespace Content.Client._KS14.Explosion.Shockwave;

/// <summary>
///     Gives an explosion its wave of distorted air, which <see cref="KsShockwaveOverlay"/> draws, and takes it away once
///         it has died out.
/// </summary>
public sealed partial class KsShockwaveSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private EntityQuery<KsShockwaveComponent> _shockwaveQuery = default!;

    /// <summary>
    ///     The most waves there are at once. A new one replaces the oldest.
    /// </summary>
    public const int MaxShockwaves = 4;

    private bool _reducedMotion;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, CCVars.ReducedMotion, value => _reducedMotion = value, true);
    }

    /// <summary>
    ///     Sends out an explosion's wave. Nothing for a player who asked for less motion.
    /// </summary>
    public void Start(Entity<KsExplosionEffectComponent> effect)
    {
        if (_reducedMotion || effect.Comp.Rings == 0)
            return;

        MakeRoom();

        var component = AddComp<KsShockwaveComponent>(effect.Owner);
        component.Curve = new KsShockwaveCurve(effect.Comp.Rings);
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
        // Smoke can go on for seconds after this.
        if (_shockwaveQuery.TryComp(effect.Owner, out var component) && effect.Comp.Age >= component.Curve.Duration)
            RemComp(effect.Owner, component);
    }
}
