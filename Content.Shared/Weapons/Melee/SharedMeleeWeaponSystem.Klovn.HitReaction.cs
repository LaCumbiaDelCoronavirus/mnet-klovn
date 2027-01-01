using Content.Shared._KS14.HitReaction;
using Content.Shared.Damage;

namespace Content.Shared.Weapons.Melee;

public abstract partial class SharedMeleeWeaponSystem
{
    [Dependency] private KsSharedHitReactionSystem _ksHitReactionSystem = default!;

    /// <param name="damage">What the attack dealt, to all of <paramref name="targets"/> together.</param>
    private void KsPlayHitReaction(EntityUid user, List<EntityUid> targets, DamageSpecifier damage, bool heavy)
    {
        var damageEach = (float)damage.GetTotal() / targets.Count;
        _ksHitReactionSystem.PlayMeleeHit(new KsMeleeHit(user, targets, damageEach, heavy, KsSharedHitReactionSystem.GetImpact(damage)));
    }
}
