#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._KS14.BloodSpray;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Damage.Events;
using Content.Shared._KS14.Destructible;
using Content.Shared._KS14.Impacts;
using Content.Shared._KS14.PredictedSpawning;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Damage.Systems;
using Content.Shared.Destructible;
using Content.Shared.FixedPoint;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager.Attributes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._KS14.Impacts;

/// <summary>
///     Whether a round stayed in what it hit or went through it (<see cref="KsRoundOutcome"/>): the client that fired it
///         works out what the server does, and everyone else is told.
/// </summary>
[TestOf(typeof(KsRoundOutcome))]
public sealed class KsRoundOutcomeTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman"; // combat mode and hands, to fire a gun

    private const string Wall = "KsRoundOutcomeTestWall";
    private const string PenetratorGun = "KsRoundOutcomeTestPenetratorGun";
    private const string ArrowGun = "KsRoundOutcomeTestArrowGun";
    private const string HotGun = "KsRoundOutcomeTestHotGun";
    private const string ExitingGun = "KsRoundOutcomeTestExitingGun";
    private const string PlainGun = "KsRoundOutcomeTestPlainGun";
    private const string Body = "KsRoundOutcomeTestBody";
    private const string ArmouredBody = "KsRoundOutcomeTestArmouredBody";

    private readonly EntProtoId _wall = Wall;

    /// <summary>
    ///     What it takes to break a test wall, and, with <see cref="MinShots"/>, to go through one. The penetrating round
    ///         has enough for one wall and not for two.
    /// </summary>
    private const int WallHealth = 200;
    private const float MinShots = 2f;

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Wall}
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.5,-0.5,0.5,0.5""
        layer:
        - WallLayer
        mask:
        - FullTileMask
  - type: Damageable
  - type: Injurable
    damageContainer: StructuralInorganic
  - type: Destructible
    thresholds:
    - trigger:
        !type:DamageTrigger
        damage: 200
      behaviors:
      - !type:DoActsBehavior
        acts: [ ""Destruction"" ]
  - type: KsRoundOutcomeProbe

- type: entity
  parent: BaseBullet
  id: KsRoundOutcomeTestPenetrator
  components:
  - type: Projectile
    damage:
      types:
        Piercing: 20
        Structural: 80
    penetrationThreshold: 150
    penetrationDamageTypeRequirement:
    - Structural

- type: entity
  parent: BaseBullet
  id: KsRoundOutcomeTestPlain

- type: entity
  parent: BaseBullet
  id: KsRoundOutcomeTestExiting
  components:
  - type: KsExitsBodies

- type: entity
  id: {Body}
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
          radius: 0.35
        layer:
        - MobLayer
        mask:
        - MobMask
  - type: MobState
  - type: Damageable
  - type: Injurable
  - type: SolutionContainerManager
  - type: Bloodstream
    bloodlossDamage:
      types:
        Bloodloss: 1
    bloodlossHealDamage:
      types:
        Bloodloss: -1
  - type: KsRoundOutcomeProbe

- type: entity
  parent: {Body}
  id: {ArmouredBody}
  components:
  - type: KsRoundOutcomeProbe
    taken: 0.5

- type: entity
  parent: BaseBullet
  id: KsRoundOutcomeTestArrow
  components:
  - type: EmbeddableProjectile
  - type: Projectile
    deleteOnCollide: false
    damage:
      types:
        Piercing: 5

- type: entity
  parent: BaseBullet
  id: KsRoundOutcomeTestHot
  components:
  - type: Projectile
    damage:
      types:
        Heat: 5

- type: entity
  id: {PenetratorGun}
  components:
  - type: Item
  - type: Gun
    fireRate: 2
    minAngle: 0
    maxAngle: 0
    selectedMode: SemiAuto
    availableModes:
    - SemiAuto
  - type: BasicEntityAmmoProvider
    proto: KsRoundOutcomeTestPenetrator
    capacity: 1
    count: 1

- type: entity
  parent: {PenetratorGun}
  id: {ArrowGun}
  components:
  - type: BasicEntityAmmoProvider
    proto: KsRoundOutcomeTestArrow
    capacity: 1
    count: 1

- type: entity
  parent: {PenetratorGun}
  id: {HotGun}
  components:
  - type: BasicEntityAmmoProvider
    proto: KsRoundOutcomeTestHot
    capacity: 1
    count: 1

- type: entity
  parent: {PenetratorGun}
  id: {ExitingGun}
  components:
  - type: BasicEntityAmmoProvider
    proto: KsRoundOutcomeTestExiting
    capacity: 1
    count: 1

- type: entity
  parent: {PenetratorGun}
  id: {PlainGun}
  components:
  - type: BasicEntityAmmoProvider
    proto: KsRoundOutcomeTestPlain
    capacity: 1
    count: 1
";

    /// <summary>
    ///     A round that has enough in it for one wall goes through that and stays in the next, as its shooter and anyone else
    ///         sees it, and for as much damage.
    /// </summary>
    [Test]
    public async Task RoundGoesThroughOneWallAndStaysInTheNext([Values] bool ownShot)
    {
        await SetMinShots();
        var (near, far) = await SpawnWalls();
        await Fire(PenetratorGun, ownShot);

        var expected = new[] { (ToClient(near), KsRoundOutcome.Exited), (ToClient(far), KsRoundOutcome.Embedded) };
        var played = CEntMan.System<KsRoundOutcomeProbeSystem>().Played;
        Assert.Multiple(() =>
        {
            Assert.That(played.Select(hit => (hit.Target, hit.Outcome)), Is.EqualTo(expected));
            Assert.That(played.Select(hit => hit.Dealt), Is.EqualTo(new[] { Damage(near), Damage(far) }), "the hits shown are not the ones the server dealt");
            Assert.That(Damage(near), Is.EqualTo(WallHealth / MinShots).Within(1f), "precondition: the round did what going through the first takes");
        });
    }

    /// <summary>
    ///     What sprays blood off a hit's damage is told beforehand what becomes of the round, on both sides.
    /// </summary>
    [Test]
    public async Task OutcomeIsKnownAsTheDamageIsDealt()
    {
        await SetMinShots();
        var (near, far) = await SpawnWalls();
        await Fire(PenetratorGun, ownShot: true);

        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.System<KsRoundOutcomeProbeSystem>().Foreseen,
                Is.EqualTo(new[] { (near, KsRoundOutcome.Exited), (far, KsRoundOutcome.Embedded) }), "on the server");
            Assert.That(CEntMan.System<KsRoundOutcomeProbeSystem>().Foreseen,
                Is.EqualTo(new[] { (ToClient(near), KsRoundOutcome.Exited), (ToClient(far), KsRoundOutcome.Embedded) }), "on the shooter's client");
        });
    }

    [Test]
    public async Task ArrowsAndBoltsAreNoRounds([Values(ArrowGun, HotGun)] string gun)
    {
        var (near, _) = await SpawnWalls();
        await Fire(gun, ownShot: true);

        Assert.That(CEntMan.System<KsRoundOutcomeProbeSystem>().Played.Select(hit => (hit.Target, hit.Outcome)),
            Is.EqualTo(new[] { (ToClient(near), KsRoundOutcome.None) }));
    }

    /// <summary>
    ///     A round looks like it goes through a body if it is made to, unless armour soaked it; any other, and whatever sticks
    ///         in what it hits, looks like it stays. Both sides say so as the blood is sprayed.
    /// </summary>
    [Test]
    [TestCase(ExitingGun, Body, KsRoundOutcome.Exited)]
    [TestCase(ExitingGun, ArmouredBody, KsRoundOutcome.Embedded)]
    [TestCase(PlainGun, Body, KsRoundOutcome.Embedded)]
    [TestCase(ArrowGun, Body, KsRoundOutcome.Embedded)]
    [TestCase(HotGun, Body, KsRoundOutcome.None)]
    public async Task BodiesAreExitedByAmmunition(string gun, string body, KsRoundOutcome expected)
    {
        var bodyUid = EntityUid.Invalid;
        await Server.WaitPost(() => bodyUid = SEntMan.SpawnEntity(body, FromPlayer(5f)));
        await RunTicks(5);
        ClearProbes();
        await Fire(gun, ownShot: true);

        Assert.Multiple(() =>
        {
            Assert.That(SEntMan.System<KsRoundOutcomeProbeSystem>().Foreseen, Is.EqualTo(new[] { (bodyUid, expected) }), "on the server");
            Assert.That(CEntMan.System<KsRoundOutcomeProbeSystem>().Foreseen, Is.EqualTo(new[] { (ToClient(bodyUid), expected) }), "on the shooter's client");
        });
    }

    /// <summary>
    ///     A round that looks like it goes through people still stays in a wall it doesn't penetrate.
    /// </summary>
    [Test]
    public async Task ExitingBodiesIsNotPenetration()
    {
        var (near, _) = await SpawnWalls();
        await Fire(ExitingGun, ownShot: true);

        Assert.That(CEntMan.System<KsRoundOutcomeProbeSystem>().Played.Select(hit => (hit.Target, hit.Outcome)),
            Is.EqualTo(new[] { (ToClient(near), KsRoundOutcome.Embedded) }));
    }

    /// <summary>
    ///     A client, which isn't told what damage thresholds do, still knows what destroys everything the server does.
    /// </summary>
    [Test]
    public async Task ClientKnowsWhatDestroysThings()
    {
        var onServer = new Dictionary<string, FixedPoint2>();
        await Server.WaitPost(() =>
        {
            var destructibleSystem = SEntMan.System<SharedDestructibleSystem>();
            foreach (var prototype in ProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (prototype.TryComp<DestructibleComponent>(out var destructibleComponent, SEntMan.ComponentFactory))
                    onServer[prototype.ID] = destructibleSystem.DestroyedAt(EntityUid.Invalid, destructibleComponent);
            }
        });
        Assert.That(onServer.Values, Has.Some.LessThan(FixedPoint2.MaxValue));

        await Client.WaitAssertion(() =>
        {
            var destroyedAtSystem = CEntMan.System<KsDestroyedAtSystem>();
            var clientPrototypeManager = Client.ResolveDependency<IPrototypeManager>();
            var wrong = onServer
                .Where(pair => destroyedAtSystem.GetPrototypeDestroyedAt(clientPrototypeManager.Index<EntityPrototype>(pair.Key)) != pair.Value)
                .Select(pair => pair.Key);
            Assert.That(wrong, Is.Empty);
        });
    }

    private async Task SetMinShots()
    {
        await Server.WaitPost(() => Server.CfgMan.SetCVar(KsCCVars.GunPenetrationMinShots, MinShots));
        await RunTicks(5); // replicated
    }

    private async Task<(EntityUid Near, EntityUid Far)> SpawnWalls()
    {
        EntityUid near = default, far = default;
        await Server.WaitPost(() =>
        {
            near = SEntMan.SpawnEntity(_wall, FromPlayer(5f));
            far = SEntMan.SpawnEntity(_wall, FromPlayer(8f));
        });
        await RunTicks(5);

        ClearProbes();
        return (near, far);
    }

    /// <summary>
    ///     The pair, and so these systems, may have served another test.
    /// </summary>
    private void ClearProbes()
    {
        SEntMan.System<KsRoundOutcomeProbeSystem>().Clear();
        CEntMan.System<KsRoundOutcomeProbeSystem>().Clear();
    }

    /// <summary>
    ///     Fires a gun at the walls, and waits until whatever it fired has hit them and every client knows.
    /// </summary>
    /// <param name="ownShot">Whether this client's player fires, rather than someone it only watches.</param>
    private async Task Fire(string gun, bool ownShot)
    {
        if (ownShot)
        {
            var gunNetEntity = await PlaceInHands(gun);
            await SetCombatMode(true);
            await RunSeconds(2f); // the pickup cooldown
            var target = SEntMan.GetNetCoordinates(STransform.ToCoordinates(FromPlayer(40f)));
            await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = gunNetEntity, Coordinates = target }));
        }
        else
        {
            await Server.WaitPost(() =>
            {
                var gunUid = SEntMan.SpawnEntity(gun, FromPlayer(2f));
                using (SEntMan.System<KsSharedPredictedSpawnSystem>().BeginUserPrediction(null))
                {
                    Assert.That(SEntMan.System<SharedGunSystem>().AttemptShoot(gunUid,
                            (gunUid, SEntMan.GetComponent<GunComponent>(gunUid)),
                            STransform.ToCoordinates(FromPlayer(40f))),
                        "the gun did not fire");
                }
            });
        }

        await RunTicks(60);
    }

    private SharedTransformSystem STransform => SEntMan.System<SharedTransformSystem>();

    private MapCoordinates FromPlayer(float x) => STransform.GetMapCoordinates(SPlayer).Offset(new Vector2(x, 0f));

    private float Damage(EntityUid uid) => (float)SEntMan.System<DamageableSystem>().GetTotalDamage(uid);
}

/// <summary>
///     Marks what <see cref="KsRoundOutcomeProbeSystem"/> listens to the hits on.
/// </summary>
[RegisterComponent]
public sealed partial class KsRoundOutcomeProbeComponent : Component
{
    /// <summary>
    ///     How much of a hit's damage gets through to it, as through armour.
    /// </summary>
    [DataField]
    public float Taken = 1f;
}

/// <summary>
///     Notes what each side makes of the rounds that hit anything with a <see cref="KsRoundOutcomeProbeComponent"/>.
/// </summary>
public sealed partial class KsRoundOutcomeProbeSystem : EntitySystem
{
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private BloodSpraySystem _bloodSpraySystem = default!;

    /// <summary>
    ///     The impacts this client showed.
    /// </summary>
    public readonly List<(EntityUid Target, KsRoundOutcome Outcome, float Dealt)> Played = new();

    /// <summary>
    ///     What was known of the round as its damage was dealt, or previewed for a client's own shot.
    /// </summary>
    public readonly List<(EntityUid Target, KsRoundOutcome Outcome)> Foreseen = new();

    public void Clear()
    {
        Played.Clear();
        Foreseen.Clear();
    }

    [SubscribeLocalEvent]
    private void OnKsImpactPlayed(ref KsImpactPlayedEvent args)
    {
        if (HasComp<KsRoundOutcomeProbeComponent>(args.Target))
            Played.Add((args.Target, args.Outcome, (float)(args.DealtDamage?.GetTotal() ?? 0)));
    }

    // By value: DamageChangedEvent is a class event, and so can't have an Entity<T> handler.
    [SubscribeLocalEvent]
    private void OnDamageChanged(EntityUid uid, KsRoundOutcomeProbeComponent component, DamageChangedEvent args)
    {
        // Not the server's damage reaching a client by a state.
        if (!_gameTiming.ApplyingState)
            Foreseen.Add((uid, _bloodSpraySystem.HitOutcome));
    }

    [SubscribeLocalEvent]
    private void OnDamageModify(EntityUid uid, KsRoundOutcomeProbeComponent component, DamageModifyEvent args)
    {
        args.Damage *= component.Taken;
    }

    [SubscribeLocalEvent]
    private void OnKsPreviewedDamage(Entity<KsRoundOutcomeProbeComponent> entity, ref KsPreviewedDamageEvent args)
    {
        Foreseen.Add((entity, _bloodSpraySystem.HitOutcome));
    }
}
