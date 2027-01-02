#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._KS14.Weapons.GunEffects;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._KS14.PredictedSpawning;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Weapons;

/// <summary>
///     The streak behind a round that was really fired, and hit something.
/// </summary>
[TestOf(typeof(KsTracerSystem))]
public sealed class KsTracerShotTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman"; // combat mode and hands, to fire a gun

    private const string Gun = "KsTracerShotTestGun";

    private const float TargetDistance = 5f;

    private readonly EntProtoId _target = "KsTracerShotTestTarget";

    // The streak lasts, so that all of where it went is still there to look at. The round covers over a tile a tick.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: BaseBullet
  id: KsTracerShotTestBullet
  components:
  - type: Projectile
    damage:
      types:
        Piercing: 5
  - type: KsTracer
    color: '#ffffff'
    duration: 30

- type: entity
  id: {Gun}
  components:
  - type: Item
  - type: Gun
    fireRate: 2
    minAngle: 0
    maxAngle: 0
    projectileSpeed: 40
    selectedMode: SemiAuto
    availableModes:
    - SemiAuto
  - type: BasicEntityAmmoProvider
    proto: KsTracerShotTestBullet
    capacity: 1
    count: 1

- type: entity
  id: KsTracerShotTestTarget
  components:
  - type: Physics
    bodyType: KinematicController
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeCircle
          radius: 0.35
        mask:
        - MobMask
        layer:
        - MobLayer
  - type: MobState
  - type: Damageable
  - type: Injurable
    damageContainer: Biological
";

    /// <summary>
    ///     A spent round is still moved on by the tick it hits in, over a tile, before it is gone.
    /// </summary>
    [Test]
    public async Task AStreakEndsAtTheMobThatWasHit([Values] bool ownShot)
    {
        EntityUid targetUid = default;
        await Server.WaitPost(() => targetUid = SEntMan.SpawnEntity(_target, FromPlayer(TargetDistance)));
        await RunTicks(5);

        await Fire(ownShot);

        await Client.WaitAssertion(() =>
        {
            var streak = CEntMan.System<KsTracerSystem>().Streaks.Single(candidate => candidate.Points.Count > 0);
            var transformSystem = CEntMan.System<SharedTransformSystem>();
            var targetX = transformSystem.GetWorldPosition(ToClient(targetUid)).X;
            var furthest = streak.Points.Max(point => Vector2.Transform(point.Position, transformSystem.GetWorldMatrix(streak.Frame)).X) - targetX;

            Assert.That(streak.Projectile, Is.Null, "precondition: the round is gone");
            Assert.That(furthest, Is.LessThan(0.1f), "the streak went on past the mob");
            // What another player fired is shown a little behind, and may be gone before it was drawn all the way.
            if (ownShot)
                Assert.That(furthest, Is.GreaterThan(-0.5f), "the streak stopped short of the mob");
        });
    }

    private async Task Fire(bool ownShot)
    {
        if (ownShot)
        {
            var gunNetEntity = await PlaceInHands(Gun);
            await SetCombatMode(true);
            await RunSeconds(2f); // the pickup cooldown
            var target = SEntMan.GetNetCoordinates(STransform.ToCoordinates(FromPlayer(40f)));
            await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = gunNetEntity, Coordinates = target }));
        }
        else
        {
            await Server.WaitPost(() =>
            {
                var gunUid = SEntMan.SpawnEntity(Gun, FromPlayer(1f));
                using (SEntMan.System<KsSharedPredictedSpawnSystem>().BeginUserPrediction(null))
                {
                    Assert.That(SEntMan.System<SharedGunSystem>().AttemptShoot(gunUid,
                            (gunUid, SEntMan.GetComponent<GunComponent>(gunUid)),
                            STransform.ToCoordinates(FromPlayer(40f))),
                        "the gun did not fire");
                }
            });
        }

        await RunTicks(40);
    }

    private SharedTransformSystem STransform => SEntMan.System<SharedTransformSystem>();

    private MapCoordinates FromPlayer(float x) => STransform.GetMapCoordinates(SPlayer).Offset(new Vector2(x, 0f));
}
