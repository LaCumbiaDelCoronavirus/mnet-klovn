using System.Numerics;
using Content.Shared._KS14.Destructible;
using Content.Shared._KS14.HitReaction;
using Content.Shared._KS14.Impacts;
using Content.Shared._KS14.Projectiles;
using Content.Shared._KS14.SurfaceMarks;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Decides which hits leave a mark, and which one: shots that pierce leave holes, hot ones scorches, blades slashes
///         and points holes again. Blunt hits leave none. A round that stays in the surface is seen in its hole, and one that
///         goes through leaves a hole on either face. A shot's mark is sized by how near its damage came to destroying what
///         it hit. <see cref="KsSurfaceMarksSystem"/> makes and keeps the marks.
/// </summary>
public sealed partial class KsSurfaceMarkHitsSystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> PiercingDamage = "Piercing";
    private static readonly ProtoId<DamageTypePrototype> HeatDamage = "Heat";

    /// <summary>
    ///     What a shot's damage is measured against on a surface no damage destroys: about a plain wall.
    /// </summary>
    public const float FallbackDestroyDamage = 200f;

    /// <summary>
    ///     A round's way through a surface shorter than this, in metres, shows one hole, not one for each face.
    /// </summary>
    private const float ThinSurface = 0.5f;

    [Dependency] private KsDestroyedAtSystem _destroyedAtSystem = default!;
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
        if (!CanMark(args.Target) || !ProtoMan.TryIndex(args.Material, out var material))
            return;

        var damageShare = GetDamageShare(args.Target, args.DealtDamage);
        var exited = TryGetExit(args, material, out var exitMark, out var exitCoordinates);

        // Something thin has one hole through it, as torn as the exit.
        if (GetShotMark(material, args.RawDamage, args.Outcome) is { } mark &&
            !(exited && IsThin(args.Coordinates, exitCoordinates)))
            _surfaceMarksSystem.AddMark(args.Target, mark, args.Coordinates, args.Direction, damageShare);

        // On the far face, and in from it: as if it was hit from that side.
        if (exited)
            _surfaceMarksSystem.AddMark(args.Target, exitMark, exitCoordinates, -args.Direction, damageShare);
    }

    private static bool TryGetExit(KsImpactPlayedEvent args, KsImpactMaterialPrototype material, out ProtoId<KsSurfaceMarkPrototype> exitMark, out EntityCoordinates exitCoordinates)
    {
        exitMark = material.ExitMark ?? default;
        exitCoordinates = args.ExitCoordinates ?? default;
        return material.ExitMark != null && args.ExitCoordinates != null && Pierces(args.RawDamage);
    }

    private bool IsThin(EntityCoordinates entry, EntityCoordinates exit)
    {
        return Vector2.Distance(_transformSystem.ToMapCoordinates(entry).Position, _transformSystem.ToMapCoordinates(exit).Position) < ThinSurface;
    }

    private float GetDamageShare(EntityUid targetUid, DamageSpecifier? dealtDamage)
    {
        if (dealtDamage == null)
            return 0f;

        var destroyedAt = _destroyedAtSystem.GetDestroyedAt(targetUid);
        return (float)dealtDamage.GetTotal() / (destroyedAt == FixedPoint2.MaxValue ? FallbackDestroyDamage : (float)destroyedAt);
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

    private static ProtoId<KsSurfaceMarkPrototype>? GetShotMark(KsImpactMaterialPrototype material, DamageSpecifier? damage, KsRoundOutcome outcome)
    {
        if (Pierces(damage))
        {
            return outcome switch
            {
                KsRoundOutcome.Embedded => material.EmbedMark ?? material.HoleMark,
                KsRoundOutcome.Exited => material.EntryMark ?? material.HoleMark,
                _ => material.HoleMark,
            };
        }

        return HasDamage(damage, HeatDamage) ? material.ScorchMark : null;
    }

    private static bool Pierces(DamageSpecifier? damage) => HasDamage(damage, PiercingDamage);

    private static bool HasDamage(DamageSpecifier? damage, ProtoId<DamageTypePrototype> damageType)
    {
        return damage != null && damage.DamageDict.GetValueOrDefault(damageType) > FixedPoint2.Zero;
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
