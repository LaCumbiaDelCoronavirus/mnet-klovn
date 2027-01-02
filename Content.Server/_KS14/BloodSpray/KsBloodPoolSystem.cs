using Content.Shared._KS14.BloodSpray;
using Content.Shared.Body.Components;
using Content.Shared.Decals;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server._KS14.BloodSpray;

/// <summary>
///     Spreads a pool of blood under a mob that lies dead or in crit, for as long as it bleeds. The pool stays where it is
///         if the body is moved, which starts another where it comes to rest. Only looks: the blood itself is in the
///         puddles.
/// </summary>
public sealed partial class KsBloodPoolSystem : EntitySystem
{
    [Dependency] private BloodSpraySystem _bloodSpraySystem = default!;
    [Dependency] private KsBloodMarksSystem _bloodMarksSystem = default!;
    [Dependency] private MobStateSystem _mobStateSystem = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityQuery<BloodstreamComponent> _bloodstreamQuery = default!;

    /// <summary>
    ///     What a pool begins as. What it spreads into from there is <see cref="DecalPrototype.KsGrowsInto"/>.
    /// </summary>
    private static readonly ProtoId<DecalPrototype>[] FirstDecals = ["KsBloodPoolA0", "KsBloodPoolB0"];

    /// <summary>
    ///     How wide the sprite of a pool is, in tiles.
    /// </summary>
    private const float PoolSpriteSize = 1.5f;

    private const float PoolAlpha = 0.96f;

    /// <summary>
    ///     How far off the middle of the body it starts, in metres.
    /// </summary>
    private const float MaxOffset = 0.15f;

    /// <summary>
    ///     How far a body may be nudged and still bleed into the same pool, in metres.
    /// </summary>
    private const float MaxDrift = 0.4f;

    /// <summary>
    ///     How long a pool takes to spread a step from a scratch and from the worst wound.
    /// </summary>
    private static readonly TimeSpan ScratchStepTime = TimeSpan.FromSeconds(14);
    private static readonly TimeSpan WorstStepTime = TimeSpan.FromSeconds(4);

    [SubscribeLocalEvent]
    private void OnBleedAmountChanged(ref KsBleedAmountChangedEvent args)
        => UpdatePooling(args.Entity);

    [SubscribeLocalEvent]
    private void OnMobStateChanged(MobStateChangedEvent args)
    {
        if (_bloodstreamQuery.TryComp(args.Target, out var bloodstreamComponent))
            UpdatePooling((args.Target, bloodstreamComponent));
    }

    private void UpdatePooling(Entity<BloodstreamComponent> entity)
    {
        if (entity.Comp.BleedAmount <= 0f || !_mobStateSystem.IsIncapacitated(entity.Owner))
        {
            RemComp<KsBloodPoolComponent>(entity.Owner);
            return;
        }

        if (!EnsureComp<KsBloodPoolComponent>(entity.Owner, out var poolComponent))
            poolComponent.NextGrowth = _gameTiming.CurTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var now = _gameTiming.CurTime;
        var query = EntityQueryEnumerator<KsBloodPoolComponent, BloodstreamComponent>();
        while (query.MoveNext(out var uid, out var poolComponent, out var bloodstreamComponent))
        {
            if (poolComponent.NextGrowth > now)
                continue;

            var severity = Math.Clamp(bloodstreamComponent.BleedAmount / bloodstreamComponent.MaxBleedAmount, 0f, 1f);
            var stepSeconds = MathHelper.Lerp((float)ScratchStepTime.TotalSeconds, (float)WorstStepTime.TotalSeconds, severity);
            poolComponent.NextGrowth = now + TimeSpan.FromSeconds(stepSeconds * _random.NextFloat(0.7f, 1.3f));

            if (ComeToRest((uid, poolComponent)) && !poolComponent.Finished)
                Spread((uid, poolComponent, bloodstreamComponent));
        }
    }

    /// <summary>
    ///     Whether the body still lies where it did at the last step. If not it has a new resting place, without a pool.
    /// </summary>
    private bool ComeToRest(Entity<KsBloodPoolComponent> entity)
    {
        EntityCoordinates? place = _bloodMarksSystem.TryGetFloorUnder(entity.Owner, out var coordinates) ? coordinates : null;
        if (place is { } newPlace &&
            entity.Comp.RestingPlace is { } oldPlace &&
            newPlace.EntityId == oldPlace.EntityId &&
            (newPlace.Position - oldPlace.Position).LengthSquared() <= MaxDrift * MaxDrift)
            return true;

        entity.Comp.RestingPlace = place;
        entity.Comp.Pool = null;
        entity.Comp.Finished = false;
        return false;
    }

    private void Spread(Entity<KsBloodPoolComponent, BloodstreamComponent> entity)
    {
        var poolComponent = entity.Comp1;
        if (poolComponent.RestingPlace is not { } restingPlace)
            return;

        if (poolComponent.Pool is not { } pool)
        {
            poolComponent.Pool = StartPool((entity.Owner, entity.Comp2), restingPlace);
            return;
        }

        var mark = pool.Decal;
        if (ProtoMan.Index<DecalPrototype>(mark.Id).KsGrowsInto is { } nextDecalId &&
            _bloodMarksSystem.TryGrowMark(restingPlace.EntityId, pool.Index, ref mark, nextDecalId))
            poolComponent.Pool = (pool.Index, mark);
        else
            poolComponent.Finished = true;
    }

    private (DecalIndex, Decal)? StartPool(Entity<BloodstreamComponent> entity, EntityCoordinates restingPlace)
    {
        if (!_bloodSpraySystem.TryGetBloodColor(entity.AsNullable(), out var bloodColor) || bloodColor.A <= 0f)
            return null;

        var decalIndex = _bloodMarksSystem.AddMark(
            _random.Pick(FirstDecals),
            restingPlace.Offset(_random.NextAngle().ToVec() * _random.NextFloat(0f, MaxOffset)),
            bloodColor.WithAlpha(bloodColor.A * PoolAlpha),
            // By right angles only: turned any other way, the long edge of something this big shows jagged.
            Angle.FromDegrees(90 * _random.Next(4)),
            size: PoolSpriteSize);

        return decalIndex is { } index && _bloodMarksSystem.TryGetMark(restingPlace.EntityId, index, out var mark)
            ? (index, mark)
            : null;
    }
}
