using Content.Shared._KS14.Impacts;

namespace Content.Client._KS14.Impacts;

/// <summary>
///     Debris and smoke thrown out of the far side of a surface by a round that went through it, along its flight. What the
///         near side throws back is <see cref="KsImpactSurfaceSystem"/>'s.
/// </summary>
public sealed partial class KsExitDebrisSystem : EntitySystem
{
    /// <summary>
    ///     How fast the debris flies, against its prototype's speed: that of an entry's full burst, and a little less.
    /// </summary>
    private const float DebrisSpeed = 0.8f;

    /// <summary>
    ///     The smoke hangs about the hole.
    /// </summary>
    private const float SmokeSpeed = 0.3f;

    [Dependency] private KsImpactSurfaceSystem _impactSurfaceSystem = default!;

    [SubscribeLocalEvent]
    private void OnKsImpactPlayed(ref KsImpactPlayedEvent args)
    {
        if (args.ExitCoordinates is not { } exitCoordinates || !ProtoMan.TryIndex(args.Material, out var material))
            return;

        _impactSurfaceSystem.SpawnImpactParticles(material.Smoke, exitCoordinates, args.Direction, amount: 1f, SmokeSpeed);
        _impactSurfaceSystem.SpawnImpactParticles(material.Debris, exitCoordinates, args.Direction, amount: 1f, DebrisSpeed);
        foreach (var exitDebris in material.ExitDebris)
        {
            _impactSurfaceSystem.SpawnImpactParticles(exitDebris, exitCoordinates, args.Direction, amount: 1f, DebrisSpeed);
        }
    }
}
