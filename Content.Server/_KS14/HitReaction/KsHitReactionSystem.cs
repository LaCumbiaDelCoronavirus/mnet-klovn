using System.Numerics;
using Content.Shared._KS14.HitReaction;
using Content.Shared._KS14.Player;
using Robust.Shared.Player;

namespace Content.Server._KS14.HitReaction;

public sealed partial class KsHitReactionSystem : KsSharedHitReactionSystem
{
    public override void PlayMeleeHit(KsMeleeHit hit)
    {
        if (hit.Targets.Count == 0)
            return;

        // The attacker's client showed it already.
        var filter = Filter.PvsExcept(hit.Attacker, entityManager: EntityManager);
        RaiseNetworkEvent(new KsMeleeHitReactionEvent
        {
            Attacker = GetNetEntity(hit.Attacker),
            Targets = GetNetEntityList(hit.Targets),
            Damage = hit.Damage,
            Heavy = hit.Heavy,
            Impact = hit.Impact,
            Effects = hit.Effects,
        }, KsViewFilter.AddRemoteViewersOf(filter, hit.Targets, EntityManager));
    }

    public override void SendHit(EntityUid target, Vector2 direction, float damage)
    {
        RaiseNetworkEvent(new KsHitReactionEvent
        {
            Target = GetNetEntity(target),
            Direction = direction,
            Damage = damage,
        }, KsViewFilter.View(target, EntityManager));
    }
}
