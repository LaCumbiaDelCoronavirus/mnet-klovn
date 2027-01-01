#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._KS14.Weapons.GunEffects;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Weapons;

/// <summary>
///     Casings shown flying out of the gun.
/// </summary>
[TestOf(typeof(KsCasingFlightSystem))]
public sealed class KsCasingFlightTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman"; // combat mode and hands, to fire a gun

    private const string TestGun = "KsCasingFlightTestGun";
    private readonly EntProtoId _testCartridge = "KsCasingFlightTestCartridge";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: CartridgePistol
  id: KsCasingFlightTestCartridge

- type: entity
  id: {TestGun}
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
    proto: KsCasingFlightTestCartridge
    capacity: 10
    count: 10
";

    /// <param name="predicted">Whether the client fires, or only hears of the shot from the server.</param>
    [Test]
    public async Task ACasingFliesAndThenLiesWhereItIs([Values] bool predicted)
    {
        var gunNetEntity = await PlaceInHands(TestGun);
        await SetCombatMode(true);
        await RunSeconds(2f); // the pickup cooldown

        await Fire(gunNetEntity, predicted);

        var highest = 0f;
        var deepest = int.MinValue;
        var seen = false;
        for (var tick = 0; tick < CTiming.TickRate; tick++)
        {
            await RunTicks(1);
            await Client.WaitPost(() =>
            {
                var query = CEntMan.AllEntityQueryEnumerator<KsCasingFlightComponent, CartridgeAmmoComponent, SpriteComponent>();
                while (query.MoveNext(out _, out _, out var cartridge, out var sprite))
                {
                    // Where it is thrown from is random and can cancel the arc, so only the arc is left to measure.
                    cartridge.KsEjectedFrom = Vector2.Zero;
                    if (seen)
                        highest = MathF.Max(highest, sprite.Offset.Length());

                    seen = true;
                    deepest = Math.Max(deepest, sprite.DrawDepth);
                }
            });
        }

        await Client.WaitAssertion(() =>
        {
            var resting = CEntMan.GetComponent<SpriteComponent>(CEntMan.SpawnEntity(_testCartridge, MapCoordinates.Nullspace));
            var casingUid = GetCasings().Single();
            var sprite = CEntMan.GetComponent<SpriteComponent>(casingUid);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(highest, Is.GreaterThan(0.3f), "the casing should rise out of the gun");
                Assert.That(deepest, Is.EqualTo((int)Content.Shared.DrawDepth.DrawDepth.OverMobs), "over whoever fired");

                Assert.That(CEntMan.HasComponent<KsCasingFlightComponent>(casingUid), Is.False, "its flight should be over");
                Assert.That(sprite.Offset, Is.EqualTo(resting.Offset));
                Assert.That(sprite.Rotation, Is.EqualTo(resting.Rotation));
                Assert.That(sprite.DrawDepth, Is.EqualTo(resting.DrawDepth));
            }
        });
    }

    [Test]
    public async Task ACasingSeenLongAfterTheShotLiesStill()
    {
        await Server.WaitPost(() =>
        {
            var casingUid = SEntMan.SpawnEntity(_testCartridge, MapData.MapCoords);
            var component = SEntMan.GetComponent<CartridgeAmmoComponent>(casingUid);
            component.KsEjectedAt = STiming.CurTime - KsCasingFlightSystem.Duration * 2;
            SEntMan.Dirty(casingUid, component);
        });

        for (var tick = 0; tick < 10; tick++)
        {
            await RunTicks(1);
            await Client.WaitAssertion(() => Assert.That(CEntMan.EntityQuery<KsCasingFlightComponent>(), Is.Empty));
        }

        await Client.WaitAssertion(() => Assert.That(GetCasings(), Has.Length.EqualTo(1), "the client should have the casing"));
    }

    /// <summary>
    ///     It starts at the gun, is on the floor where the bounce starts, and ends there.
    /// </summary>
    [Test]
    public void ACasingBouncesOnce()
    {
        var heights = Enumerable.Range(0, 101).Select(step => KsCasingFlightSystem.GetHeight(step / 100f)).ToArray();
        var peaks = Enumerable.Range(1, 99).Where(step => heights[step] > heights[step - 1] && heights[step] >= heights[step + 1]).ToArray();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(peaks, Has.Length.EqualTo(2), "it should go up twice");
            Assert.That(heights[peaks[^1]], Is.LessThan(heights[peaks[0]] / 2f), "the second time much less");
            Assert.That(heights[0], Is.Zero.Within(0.001f));
            Assert.That(heights[^1], Is.Zero.Within(0.001f));
        }
    }

    private async Task Fire(NetEntity gunNetEntity, bool predicted)
    {
        var position = Vector2.Zero;
        await Server.WaitPost(() => position = SEntMan.System<SharedTransformSystem>().GetWorldPosition(SPlayer));
        var target = new EntityCoordinates(MapData.MapUid, position + new Vector2(0f, 10f));

        if (predicted)
        {
            var coordinates = SEntMan.GetNetCoordinates(target);
            await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new RequestShootEvent { Gun = gunNetEntity, Coordinates = coordinates }));
            return;
        }

        await Server.WaitPost(() =>
        {
            var gunUid = SEntMan.GetEntity(gunNetEntity);
            SEntMan.System<SharedGunSystem>().AttemptShoot(SPlayer, (gunUid, SEntMan.GetComponent<GunComponent>(gunUid)), target);
        });
    }

    private EntityUid[] GetCasings()
    {
        return CEntMan.AllEntities<CartridgeAmmoComponent>()
            .Where(cartridge => CEntMan.GetComponent<MetaDataComponent>(cartridge).EntityPrototype?.ID == _testCartridge.Id && !CEntMan.IsClientSide(cartridge))
            .Select(cartridge => cartridge.Owner)
            .ToArray();
    }
}
