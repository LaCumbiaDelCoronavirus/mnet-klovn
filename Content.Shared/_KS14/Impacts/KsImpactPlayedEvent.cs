using System.Numerics;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Damage;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.Impacts;

/// <summary>
///     Broadcast on a client when <see cref="KsImpactSurfaceSystem.PlayImpact"/> shows a shot's hit: once for each hit.
/// </summary>
/// <param name="Coordinates">Where the shot met the target.</param>
/// <param name="Direction">Which way the shot was flying, in the world. Not normalised.</param>
/// <param name="RawDamage">The shot's damage before anything resisted it.</param>
/// <param name="DealtDamage">The damage the hit dealt, if any.</param>
/// <param name="Outcome">What became of the round, if the shot was one.</param>
/// <param name="ExitCoordinates">Where a round that exited came out of the target's far side. Null for any other.</param>
[ByRefEvent]
public readonly record struct KsImpactPlayedEvent(
    EntityUid Target,
    ProtoId<KsImpactMaterialPrototype> Material,
    EntityCoordinates Coordinates,
    Vector2 Direction,
    DamageSpecifier? RawDamage,
    DamageSpecifier? DealtDamage,
    KsRoundOutcome Outcome,
    EntityCoordinates? ExitCoordinates);
