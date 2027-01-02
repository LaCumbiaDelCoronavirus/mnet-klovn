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
    ///         It spends and changes nothing. Of a round that hits something with blood in it, it is what the round looks
    ///         like it does (<see cref="KsGetBodyOutcome"/>).
    /// </summary>
    /// <remarks>
    ///     Says <see cref="KsRoundOutcome.Exited"/> of one that something it goes through then takes elsewhere
    ///         (<see cref="KsTryContinuePenetrating"/>): that can only be asked by doing it.
    /// </remarks>
    private KsRoundOutcome KsForeseeOutcome(Entity<ProjectileComponent> projectile, Entity<DamageableComponent?> target, DamageSpecifier damageToDeal, FixedPoint2 damageRequired, DamageSpecifier hitDamage)
    {
        var bleeds = _ksBloodstreamQuery.HasComp(target);
        var mayPenetrate = projectile.Comp.PenetrationThreshold > 0;
        var mayLookExited = bleeds && _ksExitsBodiesQuery.HasComp(projectile);

        // Most rounds do neither, and only for those that may is there something to work out.
        DamageSpecifier? foreseenDamage = null;
        if (mayPenetrate || mayLookExited)
            foreseenDamage = _damageable.PreviewDamage(target, damageToDeal, ignoreResistances: projectile.Comp.IgnoreResistances, origin: projectile.Comp.Shooter);

        var penetrates = mayPenetrate && TryPenetrate(projectile, foreseenDamage!, damageRequired, hitDamage.GetTotal(), foresee: true);
        return bleeds
            ? KsGetBodyOutcome(projectile, hitDamage, penetrates || mayLookExited && !_ksImpactSurfaceSystem.HitsArmor(target, hitDamage, foreseenDamage))
            : KsGetOutcome(projectile, hitDamage, penetrates);
    }

    /// <summary>
    ///     What a round looks like it did to a body: what it is made to look like (<see cref="KsExitsBodiesComponent"/>),
    ///         unless armour soaked it, as hardly any round really goes through one. Unlike on a surface, whatever sticks
    ///         in what it hits (an arrow, a shard of glass) counts as a round that stayed.
    /// </summary>
    private KsRoundOutcome KsGetBodyOutcome(EntityUid projectileUid, DamageSpecifier hitDamage, bool exited)
    {
        return _ksEmbeddableQuery.HasComp(projectileUid)
            ? KsRoundOutcome.Embedded
            : KsGetOutcome(projectileUid, hitDamage, exited);
    }
}
