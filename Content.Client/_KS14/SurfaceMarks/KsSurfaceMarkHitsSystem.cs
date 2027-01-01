using System.Numerics;
using Content.Shared._KS14.HitReaction;
using Content.Shared._KS14.Impacts;
using Content.Shared._KS14.SurfaceMarks;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Decides which hits leave a mark, and which one: shots that pierce leave holes, hot ones scorches, blades slashes
///         and points holes again. Blunt hits leave none. <see cref="KsSurfaceMarksSystem"/> makes and keeps the marks.
/// </summary>
public sealed partial class KsSurfaceMarkHitsSystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> PiercingDamage = "Piercing";
    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";

    [Dependency] private KsImpactSurfaceSystem _impactSurfaceSystem = default!;
    [Dependency] private KsSurfaceMarksSystem _surfaceMarksSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<KsImpactSurfaceComponent> _surfaceQuery = default!;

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
            _surfaceMarksSystem.AddMark(args.Target, mark, args.Coordinates, args.Direction);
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
