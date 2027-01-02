using Content.Shared._KS14.BloodSpray;
using Content.Shared.Body.Components;
using Content.Shared.Decals;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._KS14.BloodSpray;

/// <summary>
///     Leaves a trail of drops behind whatever bleeds as it goes: the worse it bleeds, the closer together and the
///         bigger. One that stays where it is leaves none. Only looks: the blood itself is in the puddles.
/// </summary>
public sealed partial class KsBloodDripsSystem : EntitySystem
{
    [Dependency] private BloodSpraySystem _bloodSpraySystem = default!;
    [Dependency] private KsBloodMarksSystem _bloodMarksSystem = default!;
    [Dependency] private IRobustRandom _random = default!;

    /// <summary>
    ///     From the smallest to the biggest.
    /// </summary>
    private static readonly ProtoId<DecalPrototype>[] DripDecals = ["KsBloodFine0", "KsBloodDrop0", "KsBloodFine2", "KsBloodDrop1", "KsBloodDrop2", "KsBloodDrop3"];

    /// <summary>
    ///     How far apart the drops of a scratch and of the worst wound are, in metres, on average.
    /// </summary>
    private const float ScratchSpacing = 2.4f;
    private const float WorstSpacing = 0.7f;

    /// <summary>
    ///     How far to either side a drop may fall, in metres.
    /// </summary>
    private const float MaxSway = 0.25f;

    /// <summary>
    ///     No drop is added this close to blood that is there already, in metres, so that pacing up and down doesn't
    ///         cover the floor.
    /// </summary>
    private const float MinGap = 0.3f;

    /// <summary>
    ///     How far off the size that fits the wound a drop may be, as a share of all of <see cref="DripDecals"/>.
    /// </summary>
    private const float SizeVariation = 0.5f;

    [SubscribeLocalEvent]
    private void OnBleedAmountChanged(ref KsBleedAmountChangedEvent args)
    {
        if (args.Entity.Comp.BleedAmount > 0f)
            EnsureComp<KsBloodDripsComponent>(args.Entity.Owner);
        else
            RemComp<KsBloodDripsComponent>(args.Entity.Owner);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<KsBloodDripsComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var dripsComponent, out var bloodstreamComponent))
        {
            if (!_bloodMarksSystem.TryGetFloorUnder(uid, out var coordinates))
            {
                dripsComponent.LastDrip = null;
                continue;
            }

            var severity = Math.Clamp(bloodstreamComponent.BleedAmount / bloodstreamComponent.MaxBleedAmount, 0f, 1f);
            if (dripsComponent.LastDrip is not { } lastDrip || lastDrip.EntityId != coordinates.EntityId)
            {
                StartNext(dripsComponent, coordinates, severity);
                continue;
            }

            if ((coordinates.Position - lastDrip.Position).LengthSquared() < dripsComponent.NextDistance * dripsComponent.NextDistance)
                continue;

            StartNext(dripsComponent, coordinates, severity);
            Drip((uid, bloodstreamComponent), coordinates, severity);
        }
    }

    private void StartNext(KsBloodDripsComponent dripsComponent, EntityCoordinates coordinates, float severity)
    {
        dripsComponent.LastDrip = coordinates;
        dripsComponent.NextDistance = MathHelper.Lerp(ScratchSpacing, WorstSpacing, severity) * _random.NextFloat(0.5f, 1.5f);
    }

    /// <param name="severity">How badly it bleeds, from 0 to 1.</param>
    private void Drip(Entity<BloodstreamComponent> entity, EntityCoordinates coordinates, float severity)
    {
        if (!_bloodSpraySystem.TryGetBloodColor(entity.AsNullable(), out var bloodColor) || bloodColor.A <= 0f)
            return;

        var dripCoordinates = coordinates.Offset(_random.NextAngle().ToVec() * _random.NextFloat(0f, MaxSway));
        if (_bloodMarksSystem.HasMarkWithin(dripCoordinates, MinGap))
            return;

        var size = severity + _random.NextFloat(-SizeVariation, SizeVariation);
        var decalId = DripDecals[Math.Clamp((int)(size * DripDecals.Length), 0, DripDecals.Length - 1)];
        _bloodMarksSystem.AddMark(decalId, dripCoordinates, bloodColor.WithAlpha(bloodColor.A * _random.NextFloat(0.8f, 1f)), _random.NextAngle());
    }
}
