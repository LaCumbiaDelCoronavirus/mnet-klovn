#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._KS14.BloodSpray;
using Content.Server.Decals;
using Content.Shared._KS14.BloodSpray;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Decals;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._KS14.BloodSpray;

/// <summary>
///     The marks those who bleed leave: a trail of drops where they go, and a pool that spreads where they lie.
/// </summary>
[TestFixture]
[TestOf(typeof(KsBloodDripsSystem))]
[TestOf(typeof(KsBloodPoolSystem))]
public sealed class KsBleedingMarksTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private readonly EntProtoId _mob = "KsBleedingMarksTestMob";

    private const int FloorLength = 48;
    private const int MaxBleed = 10;
    private static readonly Vector2 Start = new(1.5f, 3.5f);

    /// <summary>
    ///     It never stops bleeding by itself, and spills no puddles.
    /// </summary>
    [TestPrototypes]
    private static readonly string Prototypes = $@"
- type: entity
  id: KsBleedingMarksTestMob
  components:
  - type: SolutionContainerManager
  - type: MobState
  - type: Bloodstream
    bleedReductionAmount: 0
    maxBleedAmount: {MaxBleed}
    bleedPuddleThreshold: 1000
    bloodReferenceSolution:
      reagents:
      - ReagentId: Blood
        Quantity: 5000
    bloodlossThreshold: 0
    bloodlossDamage:
      types:
        Bloodloss: 0
    bloodlossHealDamage:
      types:
        Bloodloss: 0
";

    private async Task<(EntityUid GridUid, EntityUid MobUid)> SpawnMobOnFloor()
    {
        var testMap = await Pair.CreateTestMap();
        var mobUid = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            for (var x = 0; x < FloorLength; x++)
            {
                for (var y = 0; y < 8; y++)
                    SEntMan.System<SharedMapSystem>().SetTile(testMap.Grid, new Vector2i(x, y), testMap.Tile.Tile);
            }

            mobUid = SEntMan.SpawnEntity(_mob, new EntityCoordinates(testMap.Grid, Start));
        });
        await RunTicksSync(5);
        return (testMap.Grid, mobUid);
    }

    private Task SetBleed(EntityUid mobUid, float amount) => Server.WaitPost(() =>
    {
        var bleedAmount = SEntMan.GetComponent<BloodstreamComponent>(mobUid).BleedAmount;
        SEntMan.System<SharedBloodstreamSystem>().TryModifyBleedAmount(mobUid, amount - bleedAmount);
    });

    private Task SetState(EntityUid mobUid, MobState state)
        => Server.WaitPost(() => SEntMan.System<MobStateSystem>().ChangeMobState(mobUid, state));

    private async Task Walk(EntityUid mobUid, float metres)
    {
        const float step = 0.1f;
        for (var walked = 0f; walked < metres; walked += step)
        {
            await Server.WaitPost(() =>
            {
                var transformComponent = SEntMan.GetComponent<TransformComponent>(mobUid);
                SEntMan.System<SharedTransformSystem>().SetCoordinates(mobUid, transformComponent.Coordinates.Offset(new Vector2(step, 0f)));
            });
            await Server.WaitRunTicks(1);
        }
    }

    private List<(DecalIndex Index, Decal Decal)> Marks(EntityUid gridUid)
        => SEntMan.System<DecalSystem>()
            .GetDecalsIntersecting(gridUid, new Box2(-2f, -2f, FloorLength + 2f, 10f))
            .Where(mark => mark.Decal.KsDrying != null)
            .ToList();

    private async Task<List<Decal>> TakeMarks(EntityUid gridUid)
    {
        var marks = new List<(DecalIndex Index, Decal Decal)>();
        await Server.WaitPost(() =>
        {
            marks = Marks(gridUid);
            foreach (var (index, _) in marks)
                SEntMan.System<DecalSystem>().RemoveDecal(gridUid, index);
        });
        return marks.ConvertAll(mark => mark.Decal);
    }

    [Test]
    public async Task ABleedingMobLeavesATrailWhereItGoes()
    {
        const float metres = 40f;
        var (gridUid, mobUid) = await SpawnMobOnFloor();

        await Walk(mobUid, 5f);
        Assert.That(await TakeMarks(gridUid), Is.Empty, "one that isn't bleeding left blood");

        async Task<List<Decal>> Trail(float bleed)
        {
            await SetBleed(mobUid, bleed);
            await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(mobUid, new EntityCoordinates(gridUid, Start)));
            await Server.WaitRunTicks(2);
            await TakeMarks(gridUid);
            await Walk(mobUid, metres);
            return await TakeMarks(gridUid);
        }

        var light = await Trail(MaxBleed * 0.1f);
        var heavy = await Trail(MaxBleed);
        var bloodColor = Color.Transparent;
        await Server.WaitPost(() => SEntMan.System<BloodSpraySystem>().TryGetBloodColor(mobUid, out bloodColor));

        var ends = heavy.Select(mark => mark.Coordinates.X + 0.5f).Order().ToList();
        Assert.Multiple(() =>
        {
            Assert.That(light, Is.Not.Empty, "a light wound leaves a trail too");
            Assert.That(heavy, Has.Count.GreaterThan(light.Count * 2), "the worse it bleeds, the more it leaves");
            Assert.That(heavy.All(mark => Math.Abs(mark.Coordinates.Y + 0.5f - Start.Y) < 0.5f), "the drops are along its way");
            Assert.That(ends.Zip(ends.Skip(1), (one, next) => next - one).Max(), Is.LessThan(metres / 10f), "the trail has no long gap");
            Assert.That(heavy.All(mark => mark.Color!.Value.WithAlpha(1f) == bloodColor.WithAlpha(1f)), "the drops are of its own blood");
            Assert.That(heavy.All(mark => mark.Cleanable), "they can be cleaned up");
        });

        // It has just been shown to drip as it goes, so this is down to its standing still.
        await Server.WaitRunTicks(300);
        Assert.That(await TakeMarks(gridUid), Is.Empty, "it left more blood standing still");
    }

    [Test]
    public async Task PacingUpAndDownDoesNotCoverTheFloor()
    {
        const float metres = 4f;
        var (gridUid, mobUid) = await SpawnMobOnFloor();
        await SetBleed(mobUid, MaxBleed);

        async Task<int> Pace(int times)
        {
            for (var i = 0; i < times; i++)
            {
                await Walk(mobUid, metres);
                await Server.WaitPost(() => SEntMan.System<SharedTransformSystem>().SetCoordinates(mobUid, new EntityCoordinates(gridUid, Start)));
            }

            var count = 0;
            await Server.WaitPost(() => count = Marks(gridUid).Count);
            return count;
        }

        var once = await Pace(2);
        var often = await Pace(38);
        Assert.That(once, Is.Positive);
        Assert.That(often, Is.LessThan(once * 10), $"twenty times the way, {once} drops became {often}");
    }

    /// <summary>
    ///     Waits for <paramref name="isDone"/>, and returns whether it came.
    /// </summary>
    private async Task<bool> WaitFor(Func<bool> isDone, float maxSeconds = 120f)
    {
        var tickRate = Server.ResolveDependency<IGameTiming>().TickRate;
        for (var i = 0; i < maxSeconds * 2f; i++)
        {
            var done = false;
            await Server.WaitPost(() => done = isDone());
            if (done)
                return true;

            await Server.WaitRunTicks(tickRate / 2);
        }

        return false;
    }

    private bool IsPool(Decal decal) => decal.Id.StartsWith("KsBloodPool");

    private bool IsFullGrown(Decal decal) => IsPool(decal) && SProtoMan.Index<DecalPrototype>(decal.Id).KsGrowsInto == null;

    [Test]
    public async Task APoolSpreadsUnderABodyAndStaysThere([Values(MobState.Critical, MobState.Dead)] MobState state)
    {
        var (gridUid, mobUid) = await SpawnMobOnFloor();

        // One that bleeds on its feet, and one that lies there unhurt, pool nothing in the time the other fills a pool.
        await SetBleed(mobUid, MaxBleed);
        Assert.That(await WaitFor(() => Marks(gridUid).Count > 0, maxSeconds: 30f), Is.False, "a pool under one on its feet");
        await SetBleed(mobUid, 0f);
        await SetState(mobUid, state);
        Assert.That(await WaitFor(() => Marks(gridUid).Count > 0, maxSeconds: 30f), Is.False, "a pool under one that isn't bleeding");

        await SetBleed(mobUid, MaxBleed);
        Assert.That(await WaitFor(() => Marks(gridUid).Count > 0), "no pool");
        var firstId = Marks(gridUid).Single().Decal.Id;
        Assert.That(await WaitFor(() => Marks(gridUid).Any(mark => IsFullGrown(mark.Decal))), "it never stopped spreading");
        var pool = Marks(gridUid).Single().Decal;
        Assert.That(pool.Id, Is.Not.EqualTo(firstId));
        Assert.That(Vector2.Distance(pool.Coordinates + new Vector2(0.75f), Start), Is.LessThan(0.2f), "the pool isn't under the body");

        await Walk(mobUid, 5f);
        Assert.That(await WaitFor(() => Marks(gridUid).Count(mark => IsPool(mark.Decal)) > 1), "no pool where the body was dragged to");
        Assert.That(Marks(gridUid).Select(mark => mark.Decal), Has.Member(pool), "the first pool didn't stay as it was");
    }

    [Test]
    public async Task APoolSpreadsNoMoreOnceCleanedOrFadingOrDryOfWounds()
    {
        var (gridUid, mobUid) = await SpawnMobOnFloor();
        await SetState(mobUid, MobState.Dead);
        await SetBleed(mobUid, MaxBleed);
        Assert.That(await WaitFor(() => Marks(gridUid).Count > 0), "no pool");

        // Its place is given to another mark at once, which must not be taken for it.
        await TakeMarks(gridUid);
        await Server.WaitPost(() => SEntMan.System<KsSharedBloodMarksSystem>().AddMark("KsBloodPoolA0", new EntityCoordinates(gridUid, Start), Color.Red, Angle.Zero));
        var other = Marks(gridUid).Single().Decal;
        await WaitFor(() => false, maxSeconds: 30f);
        Assert.That(Marks(gridUid).Select(mark => mark.Decal), Is.EqualTo(new[] { other }), "a pool that was cleaned up went on spreading");
        await TakeMarks(gridUid);

        // Another, somewhere else, which begins to fade.
        await Walk(mobUid, 5f);
        await TakeMarks(gridUid);
        Assert.That(await WaitFor(() => Marks(gridUid).Count > 0), "no second pool");
        await Server.WaitPost(() =>
        {
            var (index, mark) = Marks(gridUid).Single();
            SEntMan.System<DecalSystem>().KsSetDrying(gridUid, index, mark.KsDrying!.Value.Fade(Server.ResolveDependency<IGameTiming>().CurTime + TimeSpan.FromHours(1)));
        });
        await WaitFor(() => false, maxSeconds: 20f);
        Assert.That(Marks(gridUid).Single().Decal.KsDrying!.Value.IsFading, "a fading pool came back");

        // And a third, on a body that stops bleeding.
        await Walk(mobUid, 5f);
        await TakeMarks(gridUid);
        Assert.That(await WaitFor(() => Marks(gridUid).Count > 0), "no third pool");
        await SetBleed(mobUid, 0f);
        var last = Marks(gridUid).Single().Decal;
        await WaitFor(() => false, maxSeconds: 30f);
        Assert.That(Marks(gridUid).Single().Decal, Is.SameAs(last), "it spread without bleeding");
    }
}
