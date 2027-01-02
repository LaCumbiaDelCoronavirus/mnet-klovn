using Content.Shared._KS14.HitReaction;
using Content.Shared._KS14.Weapons.Melee;
using Content.Shared.Damage;

namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem
{
    [Dependency] private KsSharedHitReactionSystem _ksHitReactionSystem = default!;

    /// <param name="damage">What the attack dealt, to all of <paramref name="targets"/> together.</param>
    /// <param name="weaponDamage">
    ///     What it would deal to something that resists nothing, which is what it looks like: a wall shrugs off most of a
    ///         blade's slash but is slashed all the same.
    /// </param>
    private void KsPlayHitReaction(EntityUid user, EntityUid weaponUid, List<EntityUid> targets, DamageSpecifier damage, DamageSpecifier weaponDamage, bool heavy)
    {
        var damageEach = (float)damage.GetTotal() / targets.Count;
        _ksHitReactionSystem.PlayMeleeHit(new KsMeleeHit(user, targets, damageEach, heavy, KsSharedHitReactionSystem.GetImpact(weaponDamage), HasComp<KsMeleeHitEffectsComponent>(weaponUid)));
    }
}
