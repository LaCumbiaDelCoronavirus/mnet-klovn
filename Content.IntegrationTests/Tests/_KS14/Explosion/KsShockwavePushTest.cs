#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._KS14.HitReaction;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._KS14.Explosion.Shockwave;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared.Gravity;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using Content.Shared.Maps;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     What an explosion's shockwave does to what is beyond the blast: it nudges loose items and only jolts mobs. The blast
///         here is so weak that it barely stirs an item, so that whatever goes far was moved by the wave.
/// </summary>
[TestFixture]
[TestOf(typeof(KsShockwavePushSystem))]
public sealed class KsShockwavePushTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const int FloorRadius = 20;

    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestNudgeExplosion";
    private readonly ProtoId<ContentTileDefinition> _floor = "FloorSteel";
    private readonly EntProtoId _item = "KsTestNudgeItem";
    private readonly EntProtoId _mob = "KsTestNudgeMob";
    private readonly EntProtoId _wall = "KsTestNudgeWall";

    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestNudgeExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  lightColor: '#00000000'
  ksVisuals: KsTestNudgeVisuals

- type: ksExplosionVisuals
  id: KsTestNudgeVisuals

- type: entity
  parent: BaseItem
  id: KsTestNudgeItem

# Everything an item is, so that only being a mob can keep it where it is.
- type: entity
  parent: BaseItem
  id: KsTestNudgeMob
  components:
  - type: MobState

- type: entity
  id: KsTestNudgeWall
  components:
  - type: Transform
    anchored: true
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: '-0.5,-0.5,0.5,0.5'
        layer:
        - WallLayer
        hard: true
";

    private Entity<MapGridComponent> _grid;

    /// <summary>
    ///     The furthest tile to the east that the blast damages. It is the same to the west.
    /// </summary>
    private int _edge;

    /// <summary>
    ///     The distance the wave gets to.
    /// </summary>
    private float _reach;

    /// <summary>
    ///     What the blast's own weak throw may move an item by, in metres. The wave moves one further.
    /// </summary>
    private const float BlastShift = 0.1f;

    private async Task SetUpBlast()
    {
        var testMap = await Pair.CreateTestMap();
        _grid = testMap.Grid;

        await Server.WaitPost(() =>
        {
            var tile = new Tile(SProtoMan.Index(_floor).TileId);
            for (var x = -FloorRadius; x <= FloorRadius; x++)
            {
                for (var y = -FloorRadius; y <= FloorRadius; y++)
                    SEntMan.System<SharedMapSystem>().SetTile(_grid, new Vector2i(x, y), tile);
            }

            var gravityComponent = SEntMan.EnsureComponent<GravityComponent>(_grid);
            gravityComponent.Enabled = true;
            gravityComponent.Inherent = true;

            Explode();
        });

        // One to measure.
        await Pair.RunTicksSync(1);
        await Server.WaitAssertion(() =>
        {
            var query = SEntMan.EntityQueryEnumerator<ExplosionVisualsComponent>();
            Assert.That(query.MoveNext(out var visualsComponent), Is.True);
            _edge = visualsComponent!.Tiles[_grid].Values.SelectMany(tiles => tiles).Where(tile => tile.Y == 0).Max(tile => tile.X);
            _reach = new KsShockwaveCurve(visualsComponent.Intensity.Count).Reach * Server.CfgMan.GetCVar(KsCCVars.ExplosionShockwavePushReach);
            Assert.That(_reach, Is.InRange(_edge + 2.5f, FloorRadius), "The test needs room between the blast and the end of its wave.");
        });

        await RunUntilWaveIsOver();
    }

    private void Explode()
    {
        var epicenter = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(AtTile(0));
        SEntMan.System<ExplosionSystem>().QueueExplosion(epicenter, _explosion,
            totalIntensity: 0.003f, slope: 0.00003f, maxTileIntensity: 0.0003f, cause: null, canCreateVacuum: false);
    }

    private EntityCoordinates AtTile(int x, int y = 0) => new(_grid, x + 0.5f, y + 0.5f);

    private async Task<Dictionary<int, EntityUid>> SpawnRow(EntProtoId prototype, params int[] tiles)
    {
        var row = new Dictionary<int, EntityUid>();
        await Server.WaitPost(() =>
        {
            foreach (var x in tiles)
                row.Add(x, SEntMan.SpawnEntity(prototype, AtTile(x)));
        });

        // Until they have come to rest.
        await Pair.RunTicksSync(10);
        return row;
    }

    private async Task RunUntilWaveIsOver(Action? eachTick = null)
    {
        var ticks = (int)(new KsShockwaveCurve(100).Duration * 3f * Server.ResolveDependency<IGameTiming>().TickRate);
        for (var i = 0; i < ticks; i++)
        {
            await Pair.RunTicksSync(1);
            if (eachTick != null)
                await Client.WaitPost(eachTick);
        }

        await Server.WaitAssertion(() => Assert.That(SEntMan.Count<KsShockwavePushComponent>(), Is.Zero, "The wave never ended."));
    }

    /// <summary>
    ///     How far east something is of where it was put.
    /// </summary>
    private float GetShift(int tile, EntityUid uid)
    {
        return SEntMan.GetComponent<TransformComponent>(uid).LocalPosition.X - AtTile(tile).X;
    }

    [TestCase(true)]
    [TestCase(false)]
    public async Task ItemsAreNudgedOnlyBeyondTheBlast(bool enabled)
    {
        await OverrideCVar(Side.Server, KsCCVars.ExplosionShockwavePush, enabled);
        await SetUpBlast();

        var outside = _edge + 1;
        var beyond = (int)_reach + 1;
        var items = await SpawnRow(_item, _edge - 1, _edge, outside, beyond, -outside);

        await Server.WaitPost(Explode);
        await RunUntilWaveIsOver();

        await Server.WaitAssertion(() =>
        {
            TestContext.Out.WriteLine($"edge {_edge}, reach {_reach}, nudged by {GetShift(outside, items[outside])} m, in the blast {GetShift(_edge, items[_edge])} m and {GetShift(_edge - 1, items[_edge - 1])} m");
            using (Assert.EnterMultipleScope())
            {
                foreach (var tile in new[] { _edge - 1, _edge, beyond })
                    Assert.That(GetShift(tile, items[tile]), Is.Zero.Within(BlastShift), $"The item on tile {tile} moved; the blast ends at {_edge} and its wave at {_reach}.");

                if (enabled)
                {
                    Assert.That(GetShift(outside, items[outside]), Is.InRange(BlastShift * 2f, 2f), "The item just outside the blast was not given a small push.");
                    Assert.That(GetShift(-outside, items[-outside]), Is.InRange(-2f, -BlastShift * 2f), "It is pushed away from the blast, whichever side it is on.");
                }
                else
                {
                    Assert.That(GetShift(outside, items[outside]), Is.Zero.Within(0.01f), "The push is turned off.");
                }
            }
        });
    }

    [Test]
    public async Task WallsBlockIt()
    {
        await SetUpBlast();

        var wall = _edge + 1;
        var behind = _edge + 2;
        await Server.WaitPost(() =>
        {
            for (var y = -2; y <= 2; y++)
                SEntMan.SpawnEntity(_wall, AtTile(wall, y));
        });
        var items = await SpawnRow(_item, behind, -behind);

        await Server.WaitPost(Explode);
        await RunUntilWaveIsOver();

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(GetShift(-behind, items[-behind]), Is.LessThan(-BlastShift), "Nothing was in the way of this one.");
                Assert.That(GetShift(behind, items[behind]), Is.Zero.Within(0.001f), "The wave went through the wall.");
            }
        });
    }

    [Test]
    public async Task MobsAreJoltedButNeverMoved()
    {
        await SetUpBlast();

        var outside = _edge + 1;
        var mobs = await SpawnRow(_mob, outside, 1);
        var clientMobs = mobs.ToDictionary(pair => pair.Key, pair => ToClientUid(pair.Value));

        await Server.WaitPost(Explode);
        var jolted = new HashSet<int>();
        await RunUntilWaveIsOver(() => jolted.UnionWith(clientMobs.Where(pair => CEntMan.HasComponent<KsHitJoltComponent>(pair.Value)).Select(pair => pair.Key)));

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(jolted, Is.EquivalentTo(new[] { outside }), "Only the mob outside the blast is jolted by the wave.");
                Assert.That(GetShift(outside, mobs[outside]), Is.Zero.Within(0.001f), "The mob was moved.");
            }
        });
    }

    [Test]
    public async Task EndsWithTheGridItIsOn()
    {
        await SetUpBlast();
        await SpawnRow(_item, _edge + 1);

        await Server.WaitPost(Explode);
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.Count<KsShockwavePushComponent>(), Is.EqualTo(1), "The wave is to be on its way when the grid goes.");
            SEntMan.DeleteEntity(_grid);
        });

        await RunUntilWaveIsOver();
    }
}
