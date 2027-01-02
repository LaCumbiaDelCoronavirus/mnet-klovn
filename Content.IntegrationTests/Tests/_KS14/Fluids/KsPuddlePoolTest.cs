#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._KS14.Fluids.Pools;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Fluids.EntitySystems;
using Content.Shared.Body.Components;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Fluids.Components;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._KS14.Fluids;

/// <summary>
///     Puddles of blood drawn as pools that widen as they fill, from where they started, with the puddles they join.
/// </summary>
[TestFixture]
[TestOf(typeof(KsPuddlePoolSystem))]
public sealed class KsPuddlePoolTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private readonly ProtoId<ReagentPrototype> _poolingReagent = "KsPuddlePoolTestPooling";
    private readonly ProtoId<ReagentPrototype> _otherReagent = "KsPuddlePoolTestOther";
    private static readonly EntProtoId WallPrototype = "WallSolid";
    private static readonly ProtoId<ReagentPrototype> WaterReagent = "Water";

    /// <summary>
    ///     Long enough for a pool to spread all the way and to fade.
    /// </summary>
    private const float SettleSeconds = 4f;

    private const string BiologicalGroup = "Biological";

    private static readonly Vector2i Middle = new(4, 4);

    [TestPrototypes]
    private const string Prototypes = @"
- type: reagent
  id: KsPuddlePoolTestPooling
  name: reagent-name-blood
  desc: reagent-desc-blood
  physicalDesc: reagent-physical-desc-ferrous
  color: '#800000'
  ksPools: true

- type: reagent
  id: KsPuddlePoolTestOther
  name: reagent-name-water
  desc: reagent-desc-water
  physicalDesc: reagent-physical-desc-translucent
  color: '#75b1f0'
";

    private async Task<Entity<MapGridComponent>> SpawnFloor()
    {
        var testMap = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            for (var x = 0; x < 9; x++)
            {
                for (var y = 0; y < 9; y++)
                    SEntMan.System<SharedMapSystem>().SetTile(testMap.Grid, new Vector2i(x, y), testMap.Tile.Tile);
            }
        });
        return testMap.Grid;
    }

    /// <param name="fullness">How much to add, as a share of what the puddle holds before it overflows.</param>
    private async Task<EntityUid> Spill(Entity<MapGridComponent> grid, Vector2i tile, ProtoId<ReagentPrototype> reagent, float fullness, bool settle = true)
    {
        var puddleUid = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var solution = new Solution(reagent, new PuddleComponent().OverflowVolume * fullness);
            var coordinates = SEntMan.System<SharedMapSystem>().GridTileToLocal(grid, grid, tile);
            Assert.That(SEntMan.System<PuddleSystem>().TrySpillAt(coordinates, solution, out puddleUid, sound: false));
        });
        if (settle)
            await RunTicksSync(SettleTicks);
        return puddleUid;
    }

    private int SettleTicks => (int)(SettleSeconds * Server.ResolveDependency<IGameTiming>().TickRate);

    /// <summary>
    ///     How wide the pool is drawn, in stages, and whether the puddle's own sprite is. Null for a pool that isn't drawn.
    /// </summary>
    private async Task<(int? Pool, bool Puddle)> Drawn(EntityUid serverPuddleUid)
    {
        (int? Pool, bool Puddle) drawn = default;
        await Client.WaitPost(() =>
        {
            if (!CEntMan.TryGetEntity(SEntMan.GetNetEntity(serverPuddleUid), out var puddleUid))
                return;

            var spriteComponent = CEntMan.GetComponent<SpriteComponent>(puddleUid.Value);
            int? pool = null;
            if (CEntMan.System<SpriteSystem>().LayerMapTryGet((puddleUid.Value, spriteComponent), KsPuddlePoolLayers.Pool, out var index, logMissing: false) &&
                spriteComponent[index] is { Visible: true } layer &&
                layer.Color.A > 0f)
                pool = int.Parse(layer.RsiState.Name!.Split('-').Last());
            drawn = (pool, spriteComponent[0].Visible);
        });
        return drawn;
    }

    private static readonly (int? Pool, bool Puddle) PuddleOnly = (null, true);

    [Test]
    public async Task APoolWidensWithWhatIsInIt()
    {
        var grid = await SpawnFloor();

        var puddleUid = await Spill(grid, Middle, _poolingReagent, 0.1f);
        var small = await Drawn(puddleUid);
        await Spill(grid, Middle, _poolingReagent, 0.3f);
        var middling = await Drawn(puddleUid);
        await Spill(grid, Middle, _poolingReagent, 0.5f);
        var large = await Drawn(puddleUid);

        await Server.WaitPost(() =>
        {
            var puddleComponent = SEntMan.GetComponent<PuddleComponent>(puddleUid);
            SEntMan.System<SharedSolutionContainerSystem>().SplitSolution(puddleComponent.Solution!.Value, puddleComponent.OverflowVolume * 0.5f);
        });
        await RunTicksSync(SettleTicks);
        var mopped = await Drawn(puddleUid);

        Assert.That(small.Pool, Is.Not.Null, "no pool");
        Assert.That(middling.Pool, Is.Not.Null, "no pool once added to");
        Assert.Multiple(() =>
        {
            Assert.That(middling.Pool, Is.GreaterThan(small.Pool!.Value), "it didn't spread");
            Assert.That(large.Pool, Is.GreaterThan(middling.Pool!.Value), "it didn't spread further");
            Assert.That(mopped.Pool, Is.EqualTo(middling.Pool), "it didn't shrink as it was taken up");
            Assert.That(new[] { small, middling, large, mopped }.Select(drawn => drawn.Puddle), Has.All.False, "the puddle shows through its pool");
        });
    }

    [Test]
    public async Task OnlyWhatIsMostlyBloodPools()
    {
        var grid = await SpawnFloor();

        var puddleUid = await Spill(grid, Middle, _otherReagent, 0.3f);
        Assert.That(await Drawn(puddleUid), Is.EqualTo(PuddleOnly), "another liquid pools");

        await Spill(grid, Middle, _poolingReagent, 0.4f);
        Assert.That((await Drawn(puddleUid)).Pool, Is.Not.Null, "mostly blood, and it doesn't pool");

        await Spill(grid, Middle, _otherReagent, 0.2f);
        Assert.That(await Drawn(puddleUid), Is.EqualTo(PuddleOnly), "watered down, and it still pools");
    }

    [Test]
    public async Task APuddleShowsWithItsPoolOnceItJoinsAnother()
    {
        var grid = await SpawnFloor();
        await Server.WaitPost(() => SEntMan.SpawnEntity(WallPrototype, SEntMan.System<SharedMapSystem>().GridTileToLocal(grid, grid, Middle + Vector2i.Down)));

        var puddleUid = await Spill(grid, Middle, _poolingReagent, 0.9f);
        Assert.That((await Drawn(puddleUid)).Puddle, Is.False, "it joined a wall");

        var otherUid = await Spill(grid, Middle + Vector2i.Right, _poolingReagent, 0.2f);
        Assert.That((await Drawn(puddleUid)).Puddle, Is.False, "it joined a puddle too small to");

        await Spill(grid, Middle + Vector2i.Right, _poolingReagent, 0.6f);
        foreach (var uid in new[] { puddleUid, otherUid })
        {
            var (pool, puddle) = await Drawn(uid);
            Assert.That(puddle, "it isn't drawn joined");
            Assert.That(pool, Is.Not.Null, "it lost its pool");
        }

        await Server.WaitPost(() => SEntMan.DeleteEntity(otherUid));
        await RunTicksSync(SettleTicks);
        var left = await Drawn(puddleUid);
        Assert.That(left.Pool, Is.Not.Null);
        Assert.That(left.Puddle, Is.False, "the one that is left is still drawn joined");
    }

    /// <summary>
    ///     Where the client draws the pool, from the middle of its tile. Null without one.
    /// </summary>
    private async Task<Vector2?> PoolOffset(EntityUid serverPuddleUid)
    {
        Vector2? offset = null;
        await Client.WaitPost(() =>
        {
            var puddleUid = CEntMan.GetEntity(SEntMan.GetNetEntity(serverPuddleUid));
            var spriteComponent = CEntMan.GetComponent<SpriteComponent>(puddleUid);
            if (CEntMan.System<SpriteSystem>().LayerMapTryGet((puddleUid, spriteComponent), KsPuddlePoolLayers.Pool, out var index, logMissing: false))
                offset = spriteComponent.LayerData[index].Offset;
        });
        return offset;
    }

    [Test]
    public async Task APoolLiesWhereItStarted()
    {
        var grid = await SpawnFloor();
        var start = new Vector2(0.25f, -0.125f);
        var puddleUid = EntityUid.Invalid;

        async Task SpillAt(Vector2 offset, float fullness)
        {
            await Server.WaitAssertion(() =>
            {
                var solution = new Solution(_poolingReagent, new PuddleComponent().OverflowVolume * fullness);
                var middle = SEntMan.System<SharedMapSystem>().GridTileToLocal(grid, grid, Middle);
                Assert.That(SEntMan.System<PuddleSystem>().TrySpillAt(middle.Offset(offset), solution, out puddleUid, sound: false));
            });
            await RunTicksSync(SettleTicks);
        }

        await SpillAt(start, 0.3f);
        Assert.That(await PoolOffset(puddleUid), Is.EqualTo(start), "it isn't where it was spilled");

        await SpillAt(-start, 0.3f);
        Assert.That(await PoolOffset(puddleUid), Is.EqualTo(start), "it moved to where more was spilled");

        // More than the tile holds.
        await SpillAt(start, 1.4f);
        EntityUid? overflowUid = null;
        await Server.WaitPost(() =>
        {
            var tile = SEntMan.System<SharedMapSystem>().GetTileRef(grid, grid, Middle + Vector2i.Right);
            if (SEntMan.System<PuddleSystem>().TryGetPuddle(tile, out var uid))
                overflowUid = uid;
        });
        Assert.That(overflowUid, Is.Not.Null, "it didn't overflow");
        var overflowOffset = await PoolOffset(overflowUid!.Value);
        Assert.That(overflowOffset, Is.Not.Null);
        Assert.Multiple(() =>
        {
            Assert.That(overflowOffset!.Value.X, Is.LessThan(-0.4f), "what it overflowed onto doesn't start at the edge between them");
            Assert.That(overflowOffset.Value.Y, Is.EqualTo(start.Y), "it starts beside where it came from");
        });
    }

    /// <summary>
    ///     One that comes into view may have lain there for long, so it isn't seen to spread. One that is added to is.
    /// </summary>
    [Test]
    public async Task APoolSpreadsGraduallyOnceSeen()
    {
        var grid = await SpawnFloor();

        async Task<List<int>> StagesAfterSpilling(float fullness)
        {
            var puddleUid = await Spill(grid, Middle, _poolingReagent, fullness, settle: false);
            var stages = new List<int>();
            for (var i = 0; i < SettleTicks; i++)
            {
                await RunTicksSync(1);
                if ((await Drawn(puddleUid)).Pool is { } stage && (stages.Count == 0 || stages[^1] != stage))
                    stages.Add(stage);
            }

            return stages;
        }

        var first = await StagesAfterSpilling(0.1f);
        Assert.That(first, Has.Count.EqualTo(1), "it was seen to spread as it came into view");

        var then = await StagesAfterSpilling(0.8f);
        Assert.That(then, Has.Count.GreaterThan(3), "it spread at once");
        Assert.That(then, Is.Ordered);
    }

    /// <summary>
    ///     Species whose blood is a foodstuff (gingerbread) are left out: a spill of sugar is no pool of blood.
    /// </summary>
    [Test]
    public async Task TheBloodOfEverySpeciesPools()
    {
        await Server.WaitAssertion(() =>
        {
            var bloods = new HashSet<string>();
            foreach (var speciesPrototype in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
            {
                if (!SProtoMan.Index(speciesPrototype.Prototype).TryGetComponent<BloodstreamComponent>(out var bloodstreamComponent, SEntMan.ComponentFactory))
                    continue;

                foreach (var (reagent, _) in bloodstreamComponent.BloodReferenceSolution.Contents)
                {
                    var reagentPrototype = SProtoMan.Index<ReagentPrototype>(reagent.Prototype);
                    if (reagentPrototype.Group != BiologicalGroup)
                        continue;

                    bloods.Add(reagent.Prototype);
                    Assert.That(reagentPrototype.KsPools, $"{reagent.Prototype}, the blood of {speciesPrototype.ID}, doesn't pool");
                }
            }

            Assert.That(bloods, Has.Count.GreaterThan(1));
            Assert.That(SProtoMan.Index(WaterReagent).KsPools, Is.False);
        });
    }
}
