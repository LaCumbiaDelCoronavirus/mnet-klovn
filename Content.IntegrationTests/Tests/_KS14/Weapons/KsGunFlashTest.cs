#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._KS14.Weapons.GunEffects;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Weapons.GunEffects;
using Content.Shared.Weapons.Hitscan.Components;
using Content.Shared.Weapons.Hitscan.Events;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Events;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Spawners;
using Robust.Shared.Utility;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.IntegrationTests.Tests._KS14.Weapons;

/// <summary>
///     The light muzzle flashes and hitscan beams cast.
/// </summary>
[TestOf(typeof(KsFlashLightSystem))]
[TestOf(typeof(KsMuzzleFlashSystem))]
[TestOf(typeof(KsHitscanLightSystem))]
public sealed class KsGunFlashTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string LitGun = "KsGunFlashTestGun";
    private const string Flash = "KsGunFlashTestFlash";
    private const string Ray = "KsGunFlashTestRay";

    private static readonly Color GunLightColor = Color.FromHex("#00ff00");
    private static readonly Color FlashColor = Color.FromHex("#0000ff");
    private static readonly Color MuzzleColor = Color.FromHex("#ff0000");
    private static readonly Color BeamColor = Color.FromHex("#ffff00");
    private static readonly Color ImpactColor = Color.FromHex("#ff00ff");

    private static readonly EntProtoId ShotgunShell = "ShellShotgun";
    private static readonly EntProtoId RifleCartridge = "CartridgeRifle";
    private static readonly EntProtoId RedLaser = "RedLaser";
    private static readonly EntProtoId DisablerBolt = "BulletDisabler";
    private static readonly EntProtoId ShuttleBolt = "BulletKineticShuttle";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {LitGun}
  components:
  - type: PointLight
    color: '#00ff00'
    radius: 1.5
    energy: 2

- type: entity
  id: {Flash}
  components:
  - type: Sprite
    sprite: Objects/Weapons/Guns/Projectiles/projectiles.rsi
    state: muzzle_bullet
  - type: TimedDespawn
    lifetime: 5
  - type: AnimationPlayer
  - type: KsMuzzleFlash
    light:
      color: '#0000ff'
      duration: 0.2

- type: entity
  id: {Ray}
  components:
  - type: HitscanAmmo
  - type: HitscanBasicRaycast
    maxDistance: 10
  - type: HitscanBasicVisuals
    impactFlash:
      sprite: Objects/Weapons/Guns/Projectiles/projectiles.rsi
      state: impact_laser
  - type: KsHitscanLights
    muzzle:
      color: '#ff0000'
    beam:
      color: '#ffff00'
    impact:
      color: '#ff00ff'
";

    /// <summary>
    ///     A flash used to take over the gun's own light, and switch it off when done.
    /// </summary>
    [Test]
    public async Task AFlashHasItsOwnLightAndLeavesTheGunsAlone()
    {
        var gunUid = await SpawnGun();

        await Client.WaitAssertion(() =>
        {
            FireFlash(gunUid);

            var lights = GetLights();
            Assert.That(lights, Has.Count.EqualTo(1), "the flash should shine");
            Assert.That(lights[0].Light.Color, Is.EqualTo(FlashColor), "in the colour its prototype gives");
            AssertGunLight(gunUid);
        });

        await Pair.RunTicksSync(Client.Timing.TickRate);

        await Client.WaitAssertion(() =>
        {
            Assert.That(GetLights(), Is.Empty, "the flash should be over");
            Assert.That(GetFlashes().Single().Light.Enabled, Is.False, "and its light off, though its sprite lives on");
            AssertGunLight(gunUid);
        });
    }

    [Test]
    public async Task ThePlayerCanTurnTheLightsOff()
    {
        var gunUid = await SpawnGun();
        await OverrideCVar(Side.Client, KsCCVars.GunFlashLights, false);

        await Client.WaitAssertion(() =>
        {
            FireFlash(gunUid);
            FireBeam(gunUid, 5f);

            Assert.That(GetLights(), Is.Empty);
            Assert.That(CEntMan.EntityQuery<KsMuzzleFlashComponent>().Count(), Is.EqualTo(1), "the flash itself should still show");
        });
    }

    [Test]
    public async Task ABeamLightsItsEndsAndItsLength()
    {
        var gunUid = await SpawnGun();

        await Client.WaitAssertion(() =>
        {
            const float distance = 8f;
            FireBeam(gunUid, distance);

            var gunPosition = CEntMan.System<SharedTransformSystem>().GetWorldPosition(gunUid);
            var along = GetLights()
                .Select(light => (light.Light.Color, CEntMan.System<SharedTransformSystem>().GetWorldPosition(light.Owner).X - gunPosition.X))
                .ToList();

            var muzzle = along.Single(light => light.Color == MuzzleColor).Item2;
            var impact = along.Single(light => light.Color == ImpactColor).Item2;
            var beam = along.Where(light => light.Color == BeamColor).Select(light => light.Item2).ToList();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(muzzle, Is.InRange(0f, 1f));
                Assert.That(impact, Is.InRange(distance - 1f, distance - 0.1f), "short of what it hit, as a light inside a wall does not shine");
                Assert.That(beam, Is.Not.Empty);
                Assert.That(beam, Is.All.InRange(muzzle, impact));
            }
        });
    }

    /// <summary>
    ///     The client learns what was fired from the event the server sends.
    /// </summary>
    [Test]
    public async Task AShotByTheServerLightsTheClientsRoom()
    {
        var gunUid = await SpawnGun();

        await Server.WaitPost(() =>
        {
            var serverGunUid = Pair.ToServerUid(gunUid);
            var coordinates = SEntMan.GetComponent<TransformComponent>(serverGunUid).Coordinates;
            Server.PlayerMan.SetAttachedEntity(ServerSession!, SEntMan.SpawnEntity(null, coordinates));

            var trace = new HitscanTraceEvent
            {
                FromCoordinates = coordinates,
                ShotDirection = Vector2.UnitX,
                Gun = serverGunUid,
            };
            SEntMan.EventBus.RaiseLocalEvent(SEntMan.SpawnEntity(Ray, coordinates), ref trace);
        });

        // A light is gone within a second, so look every tick
        var colors = new HashSet<Color>();
        for (var tick = 0; tick < Client.Timing.TickRate; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() => colors.UnionWith(GetLights().Select(light => light.Light.Color)));
        }

        Assert.That(colors, Is.EquivalentTo(new[] { MuzzleColor, BeamColor, ImpactColor }));
    }

    [Test]
    public async Task ThereAreNeverMoreLightsThanTheBudget()
    {
        // Fewer than one long beam wants, so that it would take the lot if nothing held its length back
        var budget = new KsHitscanLightsComponent().MaxBeamLights + 1;
        var gunUid = await SpawnGun();
        await OverrideCVar(Side.Client, KsCCVars.GunFlashLightsMax, budget);

        await Client.WaitAssertion(() =>
        {
            FireBeam(gunUid, 100f);
            FireBeam(gunUid, 100f);
            Assert.That(GetLights().Count(light => light.Light.Color == ImpactColor), Is.EqualTo(2),
                "one long beam should leave room for the ends of the next");

            for (var i = 0; i < budget; i++)
            {
                FireBeam(gunUid, 100f);
            }

            Assert.That(GetLights(), Has.Count.EqualTo(budget));
        });
    }

    [Test]
    public void ALightSpikesThenFallsFastestAtFirst()
    {
        var brightness = Enumerable.Range(0, 11).Select(i => KsFlashLightSystem.GetBrightness(i / 10f)).ToList();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(brightness[0], Is.EqualTo(1f));
            Assert.That(brightness[^1], Is.Zero);
            Assert.That(brightness, Is.Ordered.Descending);
            Assert.That(brightness[5], Is.LessThan(0.5f));
        }
    }

    [TestCase(0, DrawDepth.OverMobs, Description = "right")]
    [TestCase(90, DrawDepth.BelowMobs, Description = "up")]
    [TestCase(180, DrawDepth.OverMobs, Description = "left")]
    [TestCase(-90, DrawDepth.OverMobs, Description = "down")]
    public void AFlashIsHiddenOnlyByABackTurned(double degrees, DrawDepth expected)
    {
        Assert.That(KsMuzzleFlashSystem.GetDrawDepth(Angle.FromDegrees(degrees)), Is.EqualTo(expected));
    }

    /// <summary>
    ///     Partials that stopped applying look exactly like upstream's prototypes, so each is checked for the fork's part and
    ///         for what upstream's keeps.
    /// </summary>
    [Test]
    public async Task PartialsMergeIntoUpstreamsAmmo()
    {
        await Server.WaitAssertion(() =>
        {
            var shell = Index<CartridgeAmmoComponent>(ShotgunShell);
            var cartridge = Index<CartridgeAmmoComponent>(RifleCartridge);
            var disablerLight = Index<KsMuzzleFlashComponent>(Index<AmmoComponent>(DisablerBolt).MuzzleFlash!.Value).Light!;
            var visuals = Index<HitscanBasicVisualsComponent>(RedLaser);
            var beam = (SpriteSpecifier.Rsi)visuals.TravelFlash!;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Index<KsMuzzleFlashComponent>(shell.MuzzleFlash!.Value).Light, Is.Not.Null);
                Assert.That(Index<KsMuzzleFlashComponent>(cartridge.MuzzleFlash!.Value).Light, Is.Not.Null);
                Assert.That(shell.MuzzleFlash, Is.Not.EqualTo(cartridge.MuzzleFlash), "a shotgun's flash should not be a rifle's");
                Assert.That(shell.DetachedMuzzleFlash, Is.Not.Null, "the shell lost its smoke");
                Assert.That(Index<KsMuzzleFlashComponent>(Index<AmmoComponent>(ShuttleBolt).MuzzleFlash!.Value).Light, Is.Not.Null,
                    "a shuttle gun should light its muzzle");
                Assert.That(disablerLight.Color.B, Is.GreaterThan(disablerLight.Color.R), "a disabler should not flash orange");

                Assert.That(Index<KsHitscanLightsComponent>(RedLaser).Impact, Is.Not.Null);
                Assert.That(beam.RsiPath.ToString(), Does.Contain("_KS14"), "the beam should use the retimed sprites");
                Assert.That(beam.RsiState, Is.EqualTo("beam"), "the beam lost upstream's state");
            }
        });
    }

    /// <summary>
    ///     A light that outlasts its flash is cut off short of its fade.
    /// </summary>
    [Test]
    public async Task EveryFlashOutlivesItsLight()
    {
        await Server.WaitAssertion(() =>
        {
            using var scope = Assert.EnterMultipleScope();

            foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (prototype.TryComp<KsMuzzleFlashComponent>(out var flash, SEntMan.ComponentFactory) &&
                    prototype.TryComp<TimedDespawnComponent>(out var despawn, SEntMan.ComponentFactory) &&
                    flash.Light is { } light)
                    Assert.That(light.Duration.TotalSeconds, Is.LessThanOrEqualTo(despawn.Lifetime + 0.001f), prototype.ID);
            }
        });
    }

    private T Index<T>(EntProtoId id) where T : IComponent, new()
    {
        Assert.That(SProtoMan.Index(id).TryComp<T>(out var component, SEntMan.ComponentFactory), $"{id} has no {typeof(T).Name}");
        return component!;
    }

    private async Task<EntityUid> SpawnGun()
    {
        var testMap = await Pair.CreateTestMap();
        var gunUid = EntityUid.Invalid;
        await Server.WaitPost(() => gunUid = SEntMan.SpawnEntity(LitGun, new EntityCoordinates(testMap.Grid, 0.5f, 0.5f)));
        await Pair.RunTicksSync(5);
        return Pair.ToClientUid(gunUid);
    }

    private void FireFlash(EntityUid gunUid)
    {
        CEntMan.EventBus.RaiseEvent(EventSource.Local, new MuzzleFlashEvent(CEntMan.GetNetEntity(gunUid), Flash, null, Angle.Zero));
    }

    private void FireBeam(EntityUid gunUid, float distance)
    {
        var from = CEntMan.GetNetCoordinates(CEntMan.GetComponent<TransformComponent>(gunUid).Coordinates);
        CEntMan.EventBus.RaiseEvent(EventSource.Local, new SharedGunSystem.HitscanEvent { KsBeam = new(Ray, from, Angle.Zero, distance) });
    }

    private List<(EntityUid Owner, PointLightComponent Light)> GetLights()
    {
        var lights = new List<(EntityUid, PointLightComponent)>();
        var query = CEntMan.AllEntityQueryEnumerator<KsFlashLightComponent, PointLightComponent>();
        while (query.MoveNext(out var uid, out _, out var light))
        {
            lights.Add((uid, light));
        }

        return lights;
    }

    private List<(EntityUid Owner, PointLightComponent Light)> GetFlashes()
    {
        var flashes = new List<(EntityUid, PointLightComponent)>();
        var query = CEntMan.AllEntityQueryEnumerator<KsMuzzleFlashComponent, PointLightComponent>();
        while (query.MoveNext(out var uid, out _, out var light))
        {
            flashes.Add((uid, light));
        }

        return flashes;
    }

    private void AssertGunLight(EntityUid gunUid)
    {
        var light = CEntMan.GetComponent<PointLightComponent>(gunUid);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(light.Color, Is.EqualTo(GunLightColor), "the gun's own light should keep its colour");
            Assert.That(light.Energy, Is.EqualTo(2f), "and its brightness");
            Assert.That(light.Enabled, "and stay on");
        }
    }
}
