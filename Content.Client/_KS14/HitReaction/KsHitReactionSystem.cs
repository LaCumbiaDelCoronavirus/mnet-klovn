using System.Numerics;
using Content.Client._KS14.SurfaceMarks;
using Content.Client._KS14.Weapons.Melee;
using Content.Client.Effects;
using Content.Shared._KS14.HitReaction;
using Content.Shared.Mobs.Components;
using Robust.Shared.Timing;

namespace Content.Client._KS14.HitReaction;

/// <summary>
///     Takes every hit this client is to show, its own predicted ones and those the server sends, and hands it to what
///         shows each part of it.
/// </summary>
public sealed partial class KsHitReactionSystem : KsSharedHitReactionSystem
{
    /// <summary>
    ///     How much further a wide swing knocks whoever it hits than a light attack of the same damage.
    /// </summary>
    private const float HeavyJoltScale = 1.8f;

    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private KsHitFlashSystem _hitFlashSystem = default!;
    [Dependency] private KsHitJoltSystem _hitJoltSystem = default!;
    [Dependency] private KsMeleeCameraKickSystem _meleeCameraKickSystem = default!;
    [Dependency] private KsMeleeContactSystem _meleeContactSystem = default!;
    [Dependency] private KsSurfaceMarkHitsSystem _surfaceMarkHitsSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;

    public override void PlayMeleeHit(KsMeleeHit hit)
    {
        if (_gameTiming.IsFirstTimePredicted)
            ShowMeleeHit(hit);
    }

    public override void PlayHit(EntityUid target, Vector2 direction, float damage)
    {
        ShowHit(target, direction, damage, joltScale: 1f);
    }

    private void ShowHit(EntityUid target, Vector2 direction, float damage, float joltScale)
    {
        // Only mobs flinch: a wall or a locker stays put.
        if (damage <= 0f || TerminatingOrDeleted(target) || !_mobStateQuery.HasComp(target))
            return;

        // Someone disguised as something else is drawn as that.
        var targetEv = new GetFlashEffectTargetEvent(target);
        RaiseLocalEvent(target, ref targetEv);

        _hitJoltSystem.Jolt(targetEv.Target, direction, damage, joltScale);
        _hitFlashSystem.Flash(targetEv.Target);
    }

    [SubscribeNetworkEvent]
    private void OnKsMeleeHitReaction(KsMeleeHitReactionEvent ev)
    {
        // Whoever attacked may be out of sight, and so may some of those they hit.
        if (!TryGetEntity(ev.Attacker, out var attackerUid))
            return;

        var targets = new List<EntityUid>(ev.Targets.Count);
        foreach (var netTarget in ev.Targets)
        {
            if (TryGetEntity(netTarget, out var targetUid))
                targets.Add(targetUid.Value);
        }

        ShowMeleeHit(new KsMeleeHit(attackerUid.Value, targets, ev.Damage, ev.Heavy, ev.Impact, ev.Effects));
    }

    [SubscribeNetworkEvent]
    private void OnKsHitReaction(KsHitReactionEvent ev)
    {
        if (TryGetEntity(ev.Target, out var targetUid))
            PlayHit(targetUid.Value, ev.Direction, ev.Damage);
    }

    private void ShowMeleeHit(KsMeleeHit hit)
    {
        _surfaceMarkHitsSystem.MarkMeleeHit(hit);
        if (!hit.Effects)
            return;

        var attackerPosition = _transformSystem.GetWorldPosition(hit.Attacker);
        foreach (var targetUid in hit.Targets)
        {
            ShowHit(targetUid, _transformSystem.GetWorldPosition(targetUid) - attackerPosition, hit.Damage, hit.Heavy ? HeavyJoltScale : 1f);
        }

        _meleeCameraKickSystem.Kick(hit);
        _meleeContactSystem.Record(hit);
    }
}
