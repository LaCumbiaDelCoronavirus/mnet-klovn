using Content.Shared._KS14.Impacts;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Projectiles;

namespace Content.Shared._Trauma.Projectiles;

// What became of a round that hit something, for what shows it. The server and the client that predicts the shot work it out
//      from the same numbers; any other client is told (KsPredictedSpawnImpactEvent).
public sealed partial class PredictedProjectileSystem
{
    private KsRoundOutcome KsGetOutcome(EntityUid projectileUid, DamageSpecifier hitDamage, bool exited)
    {
        if (!KsImpactSurfaceSystem.IsBallistic(hitDamage) || _ksEmbeddableQuery.HasComp(projectileUid))
            return KsRoundOutcome.None;

        return exited ? KsRoundOutcome.Exited : KsRoundOutcome.Embedded;
    }

    /// <summary>
    ///     What is to become of a round, asked before its damage is dealt, as the blood that damage sprays depends on it.
    ///         It spends and changes nothing.
    /// </summary>
    /// <remarks>
    ///     Says <see cref="KsRoundOutcome.Exited"/> of one that something it goes through then takes elsewhere
    ///         (<see cref="KsTryContinuePenetrating"/>): that can only be asked by doing it.
    /// </remarks>
    private KsRoundOutcome KsForeseeOutcome(Entity<ProjectileComponent> projectile, Entity<DamageableComponent?> target, DamageSpecifier damageToDeal, FixedPoint2 damageRequired, DamageSpecifier hitDamage)
    {
        // Hardly any round penetrates, and only for those is there something to work out.
        var exits = projectile.Comp.PenetrationThreshold > 0 &&
                    TryPenetrate(projectile,
                        _damageable.PreviewDamage(target, damageToDeal, ignoreResistances: projectile.Comp.IgnoreResistances, origin: projectile.Comp.Shooter),
                        damageRequired,
                        hitDamage.GetTotal(),
                        foresee: true);

        return KsGetOutcome(projectile, hitDamage, exits);
    }
}
