using System.Numerics;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Buckle.Components;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using Content.Shared.Item;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Pulling.Components;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.Server._KS14.Explosion.Shockwave;

/// <summary>
///     Nudges loose items just outside an explosion's blast as its shockwave gets to them, in step with the ring that
///         clients draw. Walls stop it, it does no harm, and it never moves a mob.
/// </summary>
public sealed partial class KsShockwavePushSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private KsShockwaveBystanderSystem _bystanderSystem = default!;
    [Dependency] private KsShockwaveReachSystem _reachSystem = default!;
    [Dependency] private SharedPhysicsSystem _physicsSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<InputMoverComponent> _inputMoverQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _mobStateQuery = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<PullableComponent> _pullableQuery = default!;
    [Dependency] private EntityQuery<StrapComponent> _strapQuery = default!;

    /// <summary>
    ///     The most waves that push things at once. An explosion past that sends out one that doesn't.
    /// </summary>
    public const int MaxWaves = 8;

    /// <summary>
    ///     The most items one wave pushes: the nearest ones.
    /// </summary>
    public const int MaxPushed = 64;

    /// <summary>
    ///     A push slower than this, in m/s, is not worth waking an item up for.
    /// </summary>
    private const float MinSpeed = 0.5f;

    private bool _enabled;
    private float _speed;

    public override void Initialize()
    {
        base.Initialize();

        // So that a wave's first step comes the tick after its blast, when the walls that took away are gone.
        UpdatesBefore.Add(typeof(ExplosionSystem));

        Subs.CVar(_configurationManager, KsCCVars.ExplosionShockwavePush, value => _enabled = value, invokeImmediately: true);
        Subs.CVar(_configurationManager, KsCCVars.ExplosionShockwavePushSpeed, value => _speed = value, invokeImmediately: true);
    }

    /// <summary>
    ///     Sends out the wave of an explosion that is about to go off, if its type makes one.
    /// </summary>
    public void Start(ExplosionVisualsComponent explosion)
    {
        if (!_enabled ||
            _speed < MinSpeed ||
            Count<KsShockwavePushComponent>() >= MaxWaves ||
            !ProtoMan.TryIndex<ExplosionPrototype>(explosion.ExplosionType, out var explosionPrototype) ||
            !ProtoMan.TryIndex(explosionPrototype.KsVisuals, out var visuals))
            return;

        var rings = explosion.Intensity.Count;
        if (!visuals.SendsShockwave(rings))
            return;

        var component = AddComp<KsShockwavePushComponent>(Spawn(null, MapCoordinates.Nullspace));
        component.Curve = new KsShockwaveCurve(rings);
        component.Epicenter = _transformSystem.ToCoordinates(explosion.Epicenter);
        component.BlastArea = new KsBlastArea(explosion);
        component.StartTime = _gameTiming.CurTime;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        var query = EntityQueryEnumerator<KsShockwavePushComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            // The grid or the map it was on may be gone, and the wave goes with that.
            if (!_transformSystem.IsValid(component.Epicenter))
            {
                QueueDel(uid);
                continue;
            }

            var age = (float)(_gameTiming.CurTime - component.StartTime).TotalSeconds;
            Advance(component, age);

            if (age >= component.Curve.Duration)
                QueueDel(uid);
        }
    }

    private void Advance(KsShockwavePushComponent component, float age)
    {
        var epicenter = _transformSystem.ToMapCoordinates(component.Epicenter);
        var rotation = _transformSystem.GetWorldRotation(component.Epicenter.EntityId);

        if (component.Reach == null)
        {
            component.Reach = _reachSystem.Measure(epicenter, rotation, component.Curve.OuterReach);
            component.Bystanders = _bystanderSystem.Find<ItemComponent>(epicenter, component.Curve, component.BlastArea, MaxPushed, CanPush);
        }

        var radius = component.Curve.Evaluate(age).Radius;
        var front = new KsShockwaveFront(epicenter.Position, rotation, component.Reach, component.Curve, component.PushedRadius, radius);
        component.PushedRadius = radius;

        foreach (var hit in _bystanderSystem.GetHits(component.Bystanders, epicenter.MapId, front))
        {
            // It may have been picked up or anchored since it was found.
            if (CanPush(hit.Uid))
                Push(hit.Uid, hit.Direction, _speed * hit.Strength);
        }
    }

    /// <summary>
    ///     Whether <paramref name="uid"/> lies loose, and moving it would move nobody.
    /// </summary>
    private bool CanPush(EntityUid uid)
    {
        if (!EntityManager.TransformQuery.TryComp(uid, out var transformComponent) ||
            EntityManager.IsQueuedForDeletion(uid) ||
            Paused(uid))
            return false;

        // In a container, or stuck to something.
        if (transformComponent.Anchored ||
            transformComponent.ParentUid != transformComponent.GridUid && transformComponent.ParentUid != transformComponent.MapUid)
            return false;

        return _physicsQuery.TryComp(uid, out var physicsComponent) &&
               physicsComponent.BodyType == BodyType.Dynamic &&
               !_mobStateQuery.HasComp(uid) &&
               !_inputMoverQuery.HasComp(uid) &&
               !(_pullableQuery.TryComp(uid, out var pullableComponent) && pullableComponent.BeingPulled) &&
               !(_strapQuery.TryComp(uid, out var strapComponent) && strapComponent.BuckledEntities.Count > 0);
    }

    /// <summary>
    ///     Brings an item up to <paramref name="speed"/>, and not past it, so that many waves at once don't add up. Not a
    ///         throw: a thrown item hurts who it hits.
    /// </summary>
    private void Push(EntityUid uid, Vector2 direction, float speed)
    {
        if (speed < MinSpeed || !_physicsQuery.TryComp(uid, out var physicsComponent))
            return;

        var change = Math.Clamp(speed - Vector2.Dot(physicsComponent.LinearVelocity, direction), 0f, speed);
        if (change > 0f)
            _physicsSystem.SetLinearVelocity(uid, physicsComponent.LinearVelocity + direction * change, body: physicsComponent);
    }
}
