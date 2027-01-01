using System.Linq;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Spawners;
using Robust.Shared.Timing;

namespace Content.Client._KS14.Explosion.Shockwave;

/// <summary>
///     Starts the waves of distorted air that <see cref="KsShockwaveOverlay"/> draws.
/// </summary>
public sealed partial class KsShockwaveSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IGameTiming _gameTiming = default!;

    private bool _reducedMotion;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, CCVars.ReducedMotion, value => _reducedMotion = value, true);
    }

    /// <summary>
    ///     Sends out the wave of an explosion at <paramref name="epicenter"/>. Nothing for a player who asked for less
    ///         motion.
    /// </summary>
    /// <param name="epicenter">Where it starts.</param>
    /// <param name="intensities">The explosion's intensity in each ring of tiles.</param>
    public void Start(MapCoordinates epicenter, List<float> intensities)
    {
        if (_reducedMotion || intensities.Count == 0)
            return;

        var component = Factory.GetComponent<KsShockwaveComponent>();
        component.StartTime = _gameTiming.CurTime;
        component.Width = intensities.Count * 0.175f;
        component.Sharpness = intensities.Max() * 0.16f;
        component.FalloffPower = MathF.Max(73f - intensities.Average(), 10f);

        var uid = Spawn(null, epicenter);
        AddComp(uid, component);
        EnsureComp<TimedDespawnComponent>(uid).Lifetime = component.Width / 2f;
    }
}
