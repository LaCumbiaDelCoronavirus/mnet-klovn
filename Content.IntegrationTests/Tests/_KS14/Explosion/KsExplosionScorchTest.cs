#nullable enable
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Decals;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Decals;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Decals;
using Content.Shared.Explosion;
using Content.Shared.Maps;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     The scorch marks an explosion leaves on the floor: one large one where it went off, and a bounded number of small
///         ones around.
/// </summary>
[TestFixture]
[TestOf(typeof(ExplosionSystem))]
public sealed class KsExplosionScorchTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Dirty = true };

    private readonly ProtoId<ExplosionPrototype> _scorching = "KsTestScorchExplosion";
    private readonly ProtoId<ExplosionPrototype> _clean = "KsTestCleanExplosion";
    private readonly ProtoId<ExplosionPrototype> _tiny = "KsTestTinyScorchExplosion";
    private readonly ProtoId<ContentTileDefinition> _floor = "FloorSteel";

    private const int HalfWidth = 12;
    private const string LargeTag = "KsScorchLarge";

    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestScorchExplosion
  damagePerIntensity: { types: { Blunt: 0 } }
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestScorchVisuals

- type: explosion
  id: KsTestCleanExplosion
  damagePerIntensity: { types: { Blunt: 0 } }
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestCleanVisuals

- type: explosion
  id: KsTestTinyScorchExplosion
  damagePerIntensity: { types: { Blunt: 0 } }
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestTinyScorchVisuals

- type: ksExplosionVisuals
  id: KsTestScorchVisuals
  tierRings: { Small: 1 }

- type: ksExplosionVisuals
  parent: KsTestScorchVisuals
  id: KsTestCleanVisuals
  scorchTag: null

- type: ksExplosionVisuals
  id: KsTestTinyScorchVisuals
  tierRings: { Tiny: 1 }
";

    private async Task<TestMapData> MakeFloorAsync()
    {
        var testMap = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            var mapSystem = SEntMan.System<SharedMapSystem>();
            var floorTile = new Tile(SProtoMan.Index(_floor).TileId);
            for (var x = -HalfWidth; x <= HalfWidth; x++)
            {
                for (var y = -HalfWidth; y <= HalfWidth; y++)
                    mapSystem.SetTile(testMap.Grid.Owner, testMap.Grid.Comp, new Vector2i(x, y), floorTile);
            }
        });
        await Pair.RunTicksSync(5);
        return testMap;
    }

    private async Task ExplodeAsync(TestMapData testMap, ProtoId<ExplosionPrototype> explosion)
    {
        await Server.WaitPost(() =>
        {
            var coordinates = SEntMan.System<SharedMapSystem>()
                .GridTileToLocal(testMap.Grid.Owner, testMap.Grid.Comp, Vector2i.Zero);
            SEntMan.System<ExplosionSystem>().QueueExplosion(SEntMan.System<SharedTransformSystem>().ToMapCoordinates(coordinates),
                explosion, totalIntensity: 20000f, slope: 3f, maxTileIntensity: 100f, cause: null, canCreateVacuum: false);
        });
        await Pair.RunTicksSync(60);
    }

    /// <summary>
    ///     The large marks' coordinates, and how many small ones there are.
    /// </summary>
    private async Task<(Vector2[] Large, int Burnt)> GetMarksAsync(TestMapData testMap)
    {
        var marks = (System.Array.Empty<Vector2>(), 0);
        await Server.WaitPost(() =>
        {
            var decals = SEntMan.System<DecalSystem>()
                .GetDecalsIntersecting(testMap.Grid.Owner, Box2.CenteredAround(Vector2.Zero, new Vector2(HalfWidth * 4)))
                .Select(pair => (pair.Decal, Tags: SProtoMan.Index<DecalPrototype>(pair.Decal.Id).Tags))
                .ToList();
            marks = (decals.Where(pair => pair.Tags.Contains(LargeTag)).Select(pair => pair.Decal.Coordinates).ToArray(),
                decals.Count(pair => pair.Tags.Contains(KsDecalTags.Burnt)));
        });
        return marks;
    }

    [Test]
    public async Task MarksAreLeftAndBounded()
    {
        var testMap = await MakeFloorAsync();

        await ExplodeAsync(testMap, _scorching);
        var first = await GetMarksAsync(testMap);
        await ExplodeAsync(testMap, _scorching);
        var second = await GetMarksAsync(testMap);

        using (Assert.EnterMultipleScope())
        {
            // Half a tile down and left of the middle of the tile it went off on, which is what cleaning looks for.
            Assert.That(first.Large, Is.EqualTo(new[] { new Vector2(-0.5f, -0.5f) }));
            Assert.That(first.Burnt, Is.InRange(1, ExplosionSystem.KsMaxBurnMarks));
            Assert.That(second.Large, Has.Length.EqualTo(1), "A second large mark was stacked on the first.");
            Assert.That(second.Burnt - first.Burnt, Is.LessThanOrEqualTo(ExplosionSystem.KsMaxBurnMarks));
        }
    }

    [Test]
    public async Task SomeExplosionsLeaveLess()
    {
        var testMap = await MakeFloorAsync();

        await ExplodeAsync(testMap, _clean);
        var clean = await GetMarksAsync(testMap);

        await OverrideCVar(Side.Server, KsCCVars.ExplosionScorch, false);
        await ExplodeAsync(testMap, _scorching);
        var turnedOff = await GetMarksAsync(testMap);

        await OverrideCVar(Side.Server, KsCCVars.ExplosionScorch, true);
        await ExplodeAsync(testMap, _tiny);
        var tiny = await GetMarksAsync(testMap);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((clean.Large.Length, clean.Burnt), Is.EqualTo((0, 0)), "Looks without a scorch tag mark nothing.");
            Assert.That((turnedOff.Large.Length, turnedOff.Burnt), Is.EqualTo((0, 0)), "Scorch marks are turned off.");
            Assert.That(tiny.Large, Is.Empty, "A tiny explosion got a large mark.");
            Assert.That(tiny.Burnt, Is.GreaterThan(0));
        }
    }
}
