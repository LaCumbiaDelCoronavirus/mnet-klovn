using System.Numerics;
using Content.Shared._KS14.HitReaction;
using Content.Shared._KS14.Impacts;
using Content.Shared._KS14.SurfaceMarks;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Destructible;
using Content.Shared.Destructible.Thresholds.Triggers;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Decides which hits leave a mark, and which one: shots that pierce leave holes, hot ones scorches, blades slashes
///         and points holes again. Blunt hits leave none. A shot's mark is sized by how near its damage came to destroying what
///     it hit. <see cref="KsSurfaceMarksSystem"/> makes and keeps the marks.
/// </summary>
public sealed partial class KsSurfaceMarkHitsSystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> PiercingDamage = "Piercing";
    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";

    /// <summary>
    ///     What a shot's damage is measured against on a surface no damage destroys: about a plain wall.
    /// </summary>
    public const float FallbackDestroyDamage = 200f;

    [Dependency] private KsImpactSurfaceSystem _impactSurfaceSystem = default!;
    [Dependency] private KsSurfaceMarksSystem _surfaceMarksSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<KsImpactSurfaceComponent> _surfaceQuery = default!;
    [Dependency] private EntityQuery<DestructibleComponent> _destructibleQuery = default!;

    /// <summary>
    ///     Marks every surface a melee attack hit.
    /// </summary>
    public void MarkMeleeHit(KsMeleeHit hit)
    {
        var attackerCoordinates = _transformSystem.GetMapCoordinates(hit.Attacker);
        foreach (var targetUid in hit.Targets)
        {
            if (!CanMark(targetUid) ||
                GetMeleeMark(_impactSurfaceSystem.PickMaterial(targetUid), hit.Impact) is not { } mark)
                continue;

            var targetCoordinates = _transformSystem.GetMapCoordinates(targetUid);
            if (targetCoordinates.MapId != attackerCoordinates.MapId)
                continue;

            var blow = targetCoordinates.Position - attackerCoordinates.Position;
            var entry = _impactSurfaceSystem.GetEntryPoint(targetUid, Transform(targetUid).Coordinates, blow);
            _surfaceMarksSystem.AddMark(targetUid, mark, entry, blow);
        }
    }

    [SubscribeLocalEvent]
    private void OnKsImpactPlayed(ref KsImpactPlayedEvent args)
    {
        if (CanMark(args.Target) && GetShotMark(args.Material, args.RawDamage) is { } mark)
            _surfaceMarksSystem.AddMark(args.Target, mark, args.Coordinates, args.Direction, GetDamageShare(args.Target, args.DealtDamage));
    }

    private float GetDamageShare(EntityUid targetUid, DamageSpecifier? dealtDamage)
    {
        return dealtDamage == null ? 0f : (float)dealtDamage.GetTotal() / GetDestroyDamage(targetUid);
    }

    /// <summary>
    ///     The least total damage at which one of the surface's thresholds goes off, which on a wall, window or door is
    ///         what breaks it; the higher ones are for overkill. A client has the thresholds but not what they do.
    /// </summary>
    private float GetDestroyDamage(EntityUid targetUid)
    {
        var destroyDamage = float.PositiveInfinity;
        if (_destructibleQuery.TryComp(targetUid, out var destructibleComponent))
        {
            foreach (var threshold in destructibleComponent.Thresholds)
            {
                if (threshold.Trigger is DamageTrigger damageTrigger && damageTrigger.Damage > FixedPoint2.Zero)
                    destroyDamage = MathF.Min(destroyDamage, (float)damageTrigger.Damage);
            }
        }

        return float.IsPositiveInfinity(destroyDamage) ? FallbackDestroyDamage : destroyDamage;
    }

    /// <summary>
    ///     Only what stays put, and is solid all over, holds a mark.
    /// </summary>
    private bool CanMark(EntityUid targetUid)
    {
        return !TerminatingOrDeleted(targetUid) &&
               _surfaceQuery.TryComp(targetUid, out var surfaceComponent) &&
               surfaceComponent.Marks &&
               Transform(targetUid).Anchored;
    }

    private ProtoId<KsSurfaceMarkPrototype>? GetShotMark(ProtoId<KsImpactMaterialPrototype> materialId, DamageSpecifier? damage)
    {
        if (damage == null || !ProtoMan.TryIndex(materialId, out var material))
            return null;

        if (damage.DamageDict.GetValueOrDefault(PiercingDamage) > FixedPoint2.Zero)
            return material.HoleMark;

        return damage.DamageDict.GetValueOrDefault(HeatDamage) > FixedPoint2.Zero ? material.ScorchMark : null;
    }

    private ProtoId<KsSurfaceMarkPrototype>? GetMeleeMark(ProtoId<KsImpactMaterialPrototype> materialId, KsMeleeImpact impact)
    {
        if (!ProtoMan.TryIndex(materialId, out var material))
            return null;

        return impact switch
        {
            KsMeleeImpact.Slash => material.SlashMark,
            KsMeleeImpact.Pierce => material.HoleMark,
            _ => null,
        };
    }
}
