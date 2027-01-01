#nullable enable
using System.Linq;
using System.Numerics;
using Content.Client._KS14.Weapons.GunEffects;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._KS14.Weapons.GunEffects;
using Content.Shared.Projectiles;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Weapons;

/// <summary>
///     The streaks drawn behind projectiles.
/// </summary>
[TestOf(typeof(KsTracerSystem))]
public sealed class KsTracerTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string Tracer = "KsTracerTestProjectile";

    private static readonly EntProtoId RifleBullet = "BulletRifle";
    private static readonly EntProtoId Grenade = "BulletGrenadeFrag";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {Tracer}
  components:
  - type: Sprite
    sprite: Objects/Weapons/Guns/Projectiles/projectiles2.rsi
    state: bullet
  - type: KsTracer
    duration: 0.5
";

    [Test]
    public async Task AStreakFollowsAProjectileToItsHitAndThenFades()
    {
        var gridUid = await CreateGrid();
        var projectileUid = await Launch(gridUid);

        await MoveTo(projectileUid, new EntityCoordinates(gridUid, 1.5f, 0.5f));
        await Pair.RunTicksSync(1);

        await Client.WaitAssertion(() =>
        {
            AssertRun(Streak(), 0.5f, 1.5f);

            // As a hit does: moved and deleted in one tick, never drawn there
            CEntMan.System<SharedTransformSystem>().SetCoordinates(projectileUid, new EntityCoordinates(gridUid, 2.5f, 0.5f));
            CEntMan.DeleteEntity(projectileUid);

            AssertRun(Streak(), 0.5f, 2.5f);
        });

        await Pair.RunTicksSync(Client.Timing.TickRate);
        await Client.WaitAssertion(() => Assert.That(Streaks(), Is.Empty, "it should have faded"));
    }

    [Test]
    public async Task AStreakFadesAwayFromAProjectileStuckInSomething()
    {
        var gridUid = await CreateGrid();
        var projectileUid = await Launch(gridUid);
        await MoveTo(projectileUid, new EntityCoordinates(gridUid, 1.5f, 0.5f));
        await Pair.RunTicksSync(1);

        // As an embed does: it stays, in what it hit
        await Client.WaitPost(() => CEntMan.EnsureComponent<EmbeddableProjectileComponent>(projectileUid).EmbeddedIntoUid = gridUid);
        await Pair.RunTicksSync(Client.Timing.TickRate);

        await Client.WaitAssertion(() => Assert.That(Streaks(), Is.Empty, "a stuck projectile should keep no streak"));
    }

    [Test]
    public async Task AHiddenProjectileHasNone()
    {
        var gridUid = await CreateGrid();
        var projectileUid = await Launch(gridUid);

        await Client.WaitPost(() => CEntMan.System<SpriteSystem>().SetVisible(projectileUid, false));
        await Pair.RunTicksSync(Client.Timing.TickRate);
        await MoveTo(projectileUid, new EntityCoordinates(gridUid, 1.5f, 0.5f));
        await Pair.RunTicksSync(1);

        await Client.WaitAssertion(() => Assert.That(Streak().Points, Is.Empty));
    }

    [Test]
    public async Task AStreakStaysWhereItIsWhenItsProjectileLeavesTheGrid()
    {
        var gridUid = await CreateGrid();

        // Away from the map's origin, or both would have the same coordinates
        await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetWorldPosition(Pair.ToServerUid(gridUid), new Vector2(10f, 5f)));
        await Pair.RunTicksSync(Client.Timing.TickRate);

        var projectileUid = await Launch(gridUid);

        await Client.WaitAssertion(() =>
        {
            var mapUid = CEntMan.GetComponent<TransformComponent>(gridUid).MapUid!.Value;
            CEntMan.System<SharedTransformSystem>().SetCoordinates(projectileUid, new EntityCoordinates(mapUid, 20.5f, 5.5f));
        });
        await Pair.RunTicksSync(1);

        await Client.WaitAssertion(() =>
        {
            Assert.That(Streak().Frame, Is.Not.EqualTo(gridUid), "the projectile should be off the grid");
            AssertRun(Streak(), 10.5f, 20.5f);
        });
    }

    [Test]
    public async Task BulletsHaveStreaksAndGrenadesDoNot()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Index<KsTracerComponent>(RifleBullet).Color.A, Is.GreaterThan(0f));
                Assert.That(Index<KsTracerComponent>(Grenade).Color.A, Is.Zero);
                Assert.That(Index<ProjectileComponent>(RifleBullet).ImpactEffect, Is.Not.Null, "what upstream gives bullets should still be there");
            }
        });
    }

    private async Task<EntityUid> CreateGrid()
    {
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);
        return Pair.ToClientUid(testMap.Grid);
    }

    /// <summary>
    ///     Makes a projectile on the client, and has it drawn once.
    /// </summary>
    private async Task<EntityUid> Launch(EntityUid gridUid)
    {
        var projectileUid = EntityUid.Invalid;
        await Client.WaitPost(() => projectileUid = CEntMan.SpawnEntity(Tracer, new EntityCoordinates(gridUid, 0.5f, 0.5f)));
        await Pair.RunTicksSync(1);
        return projectileUid;
    }

    private async Task MoveTo(EntityUid uid, EntityCoordinates coordinates)
    {
        await Client.WaitPost(() => CEntMan.System<SharedTransformSystem>().SetCoordinates(uid, coordinates));
    }

    private KsTracerStreak[] Streaks() => CEntMan.System<KsTracerSystem>().Streaks.ToArray();

    private KsTracerStreak Streak() => Streaks().Single();

    private static void AssertRun(KsTracerStreak streak, float from, float to)
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(streak.Points[0].Position.X, Is.EqualTo(from).Within(0.01f), "where the streak starts");
            Assert.That(streak.Points[^1].Position.X, Is.EqualTo(to).Within(0.01f), "where the streak ends");
            Assert.That(streak.GetStrength(streak.Points[^1].Age), Is.GreaterThan(streak.GetStrength(streak.Points[0].Age)), "it should be brightest at the projectile");
        }
    }

    private T Index<T>(EntProtoId id) where T : IComponent, new()
    {
        Assert.That(SProtoMan.Index(id).TryComp<T>(out var component, SEntMan.ComponentFactory), $"{id} has no {typeof(T).Name}");
        return component!;
    }
}
