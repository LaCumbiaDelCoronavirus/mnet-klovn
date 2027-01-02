using System.Numerics;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage;
using Robust.Shared.Map;
using Robust.Shared.Network;
using Robust.Shared.Timing;

namespace Content.Shared._KS14.BloodSpray;

public sealed partial class BloodSpraySystem : EntitySystem
{
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private INetManager _netManager = default!;

    /// <summary>
    ///     A hit that loses its target no more blood than this sprays none.
    /// </summary>
    private const float MinSprayBloodloss = 5f;

    /// <summary>
    ///     How many ticks apart two hits on one target may land and still be of one shot, whose sprays share their mist.
    /// </summary>
    private const int CrowdingTicks = 1;

    /// <summary>
    ///     How many ticks a client remembers where a predicted hit bled from: more than it ever re-predicts.
    /// </summary>
    private const int PredictedHitOriginTicks = 256;

    /// <summary>
    ///     Where a hit on <see cref="Target"/> predicted on <see cref="Tick"/> bled from, in the frame of
    ///         <see cref="Broadphase"/>. A transient cache on the client, pruned by tick, not per-entity state.
    /// </summary>
    private record struct PredictedHitOrigin(EntityUid Target, GameTick Tick, EntityUid Broadphase, Vector2 LocalPosition, Vector2 LocalDeltaUnit);

    private readonly List<PredictedHitOrigin> _predictedHitOrigins = new();

    /// <summary>
    ///     What is known of the hit blood is sprayed for, inside the open <see cref="BeginHit"/>.
    /// </summary>
    /// <param name="Seed">What seeds its rolls. Null for the tick.</param>
    /// <param name="ShotOrdinal">Which of the shots fired at once it is of. Null if that isn't known.</param>
    /// <param name="Kept">
    ///     Whether it is the hit of a client's kept copy of its own shot, which is never run again and must leave
    ///         networked state alone.
    /// </param>
    /// <param name="Outcome">Whether it is of a round that stays in the target or goes on through it.</param>
    internal readonly record struct Hit(int? Seed, int? ShotOrdinal, bool Kept, KsRoundOutcome Outcome);

    private Hit _hit;

    /// <summary>
    ///     What seeds the rolls of the blood sprayed now: the open <see cref="BeginHit"/>'s seed, or else the tick.
    /// </summary>
    private int HitSeed => _hit.Seed ?? (int)_gameTiming.CurTick.Value;

    /// <summary>
    ///     What the round whose hit's blood is sprayed now looks like it does: stays in the target, or goes on through it.
    ///         None outside a round's <see cref="BeginHit"/>.
    /// </summary>
    public KsRoundOutcome HitOutcome => _hit.Outcome;

    /// <summary>
    ///     Opens a scope in which the blood a hit sprays is rolled from <paramref name="seed"/>, a number the client that
    ///         predicts the hit and the server both have (a bullet's shot), rather than from the tick each of them
    ///         happens to run it on.
    /// </summary>
    /// <param name="seed">Null rolls from the tick, as outside any scope.</param>
    /// <param name="kept">Whether this is the hit of a client's kept copy of its own shot.</param>
    /// <param name="shotOrdinal">
    ///     Which of the shots fired at once this is, from 0: all of a blast's make one pattern on the floor. Known to both
    ///         sides, as the seed is. Null counts the hits on the target instead.
    /// </param>
    /// <param name="outcome">What is to become of the round that hit, if one did.</param>
    public HitScope BeginHit(int? seed, bool kept, int? shotOrdinal = null, KsRoundOutcome outcome = KsRoundOutcome.None)
    {
        var scope = new HitScope(this, _hit);
        _hit = new Hit(seed, shotOrdinal, kept, outcome);
        return scope;
    }

    /// <summary>
    ///     Restores the scope before it when disposed. See <see cref="BeginHit"/>.
    /// </summary>
    public readonly struct HitScope : IDisposable
    {
        private readonly BloodSpraySystem _system;
        private readonly Hit _previousHit;

        internal HitScope(BloodSpraySystem system, Hit previousHit)
        {
            _system = system;
            _previousHit = previousHit;
        }

        public void Dispose()
        {
            _system._hit = _previousHit;
        }
    }

    public void HandleBleedEffects(Entity<BloodstreamComponent?> entity, DamageSpecifier bloodlossSpecifier, EntityUid originUid)
        => HandleBleedEffects(entity, (float)bloodlossSpecifier.GetTotal(), originUid);

    /// <summary>
    ///     Sprays blood for a hit that dealt <paramref name="damage"/>: away from <paramref name="originUid"/>, as much of
    ///         it and in the shape that damage gives.
    /// </summary>
    public void HandleHit(Entity<BloodstreamComponent?> entity, DamageSpecifier damage, float bloodloss, EntityUid originUid)
        => HandleBleedEffects(entity, bloodloss, originUid, damage: (float)damage.GetTotal(), shape: KsBloodPatterns.GetShape(damage));

    /// <summary>
    ///     Sprays blood away from <paramref name="originUid"/>, whatever caused the bleeding.
    /// </summary>
    /// <param name="damage">
    ///     The damage the hit dealt, which sizes the spray of particles. Null sizes it by <paramref name="bloodloss"/>.
    /// </param>
    public void HandleBleedEffects(Entity<BloodstreamComponent?> entity, float bloodloss, EntityUid originUid, float? damage = null, KsBloodPatternShape shape = KsBloodPatternShape.Fan)
    {
        if (!Resolve(entity, ref entity.Comp) ||
            TerminatingOrDeleted(originUid))
            return;

        var worldDeltaUnit = _transformSystem.GetWorldPosition(entity.Owner) - _transformSystem.GetWorldPosition(originUid);

        Vector2Helpers.Normalize(ref worldDeltaUnit);
        HandleBleedEffects(entity!, bloodloss, worldDeltaUnit, damage: damage, shape: shape);
    }

    /// <summary>
    ///     Sprays blood from <paramref name="entity"/> along <paramref name="worldDeltaUnit"/>, marking the floor and
    ///         staining whatever wall stops the spray. Of a round that stays in (<see cref="HitOutcome"/>), only a little,
    ///         the other way.
    /// </summary>
    /// <param name="damage">
    ///     The damage the hit dealt, which sizes the spray of particles. Null sizes it by <paramref name="bloodloss"/>.
    /// </param>
    /// <param name="shape">How the blood falls. A <see cref="KsBloodPatternShape.Blot"/> needs no spray to.</param>
    public void HandleBleedEffects(Entity<BloodstreamComponent> entity, float bloodloss, Vector2 worldDeltaUnit, float? damage = null, KsBloodPatternShape shape = KsBloodPatternShape.Fan)
    {
        var sprays = bloodloss > MinSprayBloodloss;
        if (!sprays && shape != KsBloodPatternShape.Blot)
            return;

        if (!TryGetBloodColor(entity.AsNullable(), out var bloodColor))
            return;

        // Everything from here on is worked out in the frame of the broadphase the entity is on.
        if (!TryResolveHitOrigin(entity.Owner, worldDeltaUnit, out var broadphaseUid, out var localPosition, out var localDeltaUnit))
            return;

        var origin = new EntityCoordinates(broadphaseUid, localPosition);
        var crowdedOrdinal = CountCrowdedSpray(entity.Owner) - 1;
        if (sprays)
        {
            var sprayAmount = Math.Clamp((damage ?? bloodloss) / ReferenceSprayDamage, MinSprayAmount, MaxSprayAmount) / (crowdedOrdinal + 1);
            SpawnHitParticles(entity.Owner, origin, bloodColor, localDeltaUnit, sprayAmount, damage ?? 0f);
        }

        // A round that stayed in throws nothing out behind the victim, only a little back at whoever fired it.
        if (HitOutcome == KsRoundOutcome.Embedded && shape != KsBloodPatternShape.Blot)
        {
            shape = KsBloodPatternShape.BackSpatter;
            localDeltaUnit = -localDeltaUnit;
        }

        // Blood thrown no way at all (a victim's own hand) just falls.
        if (localDeltaUnit.LengthSquared() <= float.Epsilon)
            shape = KsBloodPatternShape.Blot;

        // A client's count is no use: it counts a hit again each time it re-predicts it.
        var shotOrdinal = _hit.ShotOrdinal ?? (_netManager.IsServer ? crowdedOrdinal : 0);
        LayMarks(entity.Owner, origin, localDeltaUnit, bloodColor, shape, GetStrength(shape, bloodloss, damage ?? bloodloss), shotOrdinal);
    }

    /// <summary>
    ///     Counts a spray from <paramref name="uid"/>, and returns which one of its shot it is, from 1. Sized by one over
    ///         that, a blast of pellets comes to a few times one pellet's mist rather than all of them on top of each
    ///         other, a solid near-black ball.
    /// </summary>
    private int CountCrowdedSpray(EntityUid uid)
    {
        var crowdingComponent = EnsureComp<KsBloodSprayCrowdingComponent>(uid);
        var tick = _gameTiming.CurTick;
        // Either way: a client goes back to re-predict.
        var sameShot = Math.Abs((long)tick.Value - crowdingComponent.LastTick.Value) <= CrowdingTicks;

        crowdingComponent.Count = sameShot ? crowdingComponent.Count + 1 : 1;
        crowdingComponent.LastTick = tick;
        return crowdingComponent.Count;
    }

    /// <summary>
    ///     Where the hit on <paramref name="targetUid"/> bleeds from, in the frame of the broadphase it is on (its
    ///         grid, or its map in space): that is the frame the ray is cast in, the frame its hit point comes back
    ///         in, and the frame the decals are placed in.
    /// </summary>
    /// <remarks>
    ///     A client re-predicts a hit's tick after every server state, with the target wherever that state put it.
    ///         Worked out afresh each time, a moving target's predicted decals would follow it until the server's
    ///         arrived. So the client keeps the origin of the tick's first prediction and reuses it.
    /// </remarks>
    private bool TryResolveHitOrigin(EntityUid targetUid, Vector2 worldDeltaUnit, out EntityUid broadphaseUid, out Vector2 localPosition, out Vector2 localDeltaUnit)
    {
        var tick = _gameTiming.CurTick;
        if (_netManager.IsClient)
        {
            _predictedHitOrigins.RemoveAll(origin => origin.Tick.Value + PredictedHitOriginTicks < tick.Value);
            foreach (var origin in _predictedHitOrigins)
            {
                if (origin.Target != targetUid || origin.Tick != tick || TerminatingOrDeleted(origin.Broadphase))
                    continue;

                broadphaseUid = origin.Broadphase;
                localPosition = origin.LocalPosition;
                localDeltaUnit = origin.LocalDeltaUnit;
                return true;
            }
        }

        localPosition = default;
        localDeltaUnit = default;
        var targetTransform = Transform(targetUid);
        if ((targetTransform.GridUid ?? targetTransform.MapUid) is not { } resolvedBroadphaseUid)
        {
            broadphaseUid = default;
            return false;
        }

        broadphaseUid = resolvedBroadphaseUid;
        var broadphaseInvWorldMatrix = _transformSystem.GetInvWorldMatrix(broadphaseUid);
        localPosition = Vector2.Transform(_transformSystem.GetWorldPosition(targetTransform), broadphaseInvWorldMatrix);
        // `Transform` instead of `TransformNormal` would apply translation, which a direction must not have.
        localDeltaUnit = Vector2.TransformNormal(worldDeltaUnit, broadphaseInvWorldMatrix);

        if (_netManager.IsClient)
            _predictedHitOrigins.Add(new PredictedHitOrigin(targetUid, tick, broadphaseUid, localPosition, localDeltaUnit));

        return true;
    }
}
