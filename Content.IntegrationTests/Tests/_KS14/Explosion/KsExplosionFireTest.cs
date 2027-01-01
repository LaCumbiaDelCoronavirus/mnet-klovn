#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._KS14.CCVar;
using Content.Server.Explosion.EntitySystems;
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

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     An explosion's fire on a real floor: there when the floor breaks, and held by the walls that withstand the blast.
/// </summary>
[TestFixture]
[TestOf(typeof(KsExplosionFireSystem))]
public sealed class KsExplosionFireTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestFireExplosion";
    private readonly ProtoId<ContentTileDefinition> _floor = "FloorSteel";
    private readonly EntProtoId _wall = "WallReinforced";

    private const int HalfWidth = 6;
    private const int WallColumn = 2;

    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestFireExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 1 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestFireVisuals

- type: ksExplosionVisuals
  id: KsTestFireVisuals
  fireSprite:
    sprite: /Textures/Effects/explosion.rsi
    state: explosionfast
";

    private async Task<EntityUid> MakeFloorAsync(Robust.UnitTesting.Pool.TestMapData testMap, bool wall)
    {
        await Server.WaitPost(() =>
        {
            var mapSystem = SEntMan.System<SharedMapSystem>();
            var floorTile = new Tile(SProtoMan.Index(_floor).TileId);
            for (var x = -HalfWidth; x <= HalfWidth; x++)
            {
                for (var y = -HalfWidth; y <= HalfWidth; y++)
                {
                    var indices = new Vector2i(x, y);
                    mapSystem.SetTile(testMap.Grid.Owner, testMap.Grid.Comp, indices, floorTile);
                    if (wall && x == WallColumn)
                        SEntMan.SpawnEntity(_wall, mapSystem.GridTileToLocal(testMap.Grid.Owner, testMap.Grid.Comp, indices));
                }
            }
        });
        await Pair.RunTicksSync(10);
        return ToClientUid(testMap.Grid.Owner);
    }

    private async Task ExplodeAsync(Robust.UnitTesting.Pool.TestMapData testMap)
    {
        await Server.WaitPost(() =>
        {
            var coordinates = SEntMan.System<SharedMapSystem>()
                .GridTileToLocal(testMap.Grid.Owner, testMap.Grid.Comp, Vector2i.Zero);
            SEntMan.System<ExplosionSystem>().QueueExplosion(SEntMan.System<SharedTransformSystem>().ToMapCoordinates(coordinates),
                _explosion, totalIntensity: 200f, slope: 5f, maxTileIntensity: 10f, cause: null, canCreateVacuum: false);
        });
    }

    private int MaxTicks => (int)Server.ResolveDependency<IGameTiming>().TickRate * 5;

    [Test]
    public async Task FireIsThereWhenTheFloorBreaks()
    {
        var testMap = await Pair.CreateTestMap();
        var gridUid = await MakeFloorAsync(testMap, wall: false);
        await ExplodeAsync(testMap);

        var broken = 0;
        var late = new List<Vector2i>();
        for (var tick = 0; tick < MaxTicks && broken == 0; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                var mapSystem = CEntMan.System<SharedMapSystem>();
                var gridComponent = CEntMan.GetComponent<MapGridComponent>(gridUid);
                var floorId = CProtoMan.Index(_floor).TileId;

                var rings = new Dictionary<Vector2i, int>();
                var sources = CEntMan.AllEntityQueryEnumerator<ExplosionVisualsComponent>();
                while (sources.MoveNext(out _, out var visualsComponent))
                {
                    if (!visualsComponent.Tiles.TryGetValue(gridUid, out var tilesByRing))
                        continue;

                    foreach (var (ring, tiles) in tilesByRing)
                    {
                        foreach (var indices in tiles)
                            rings.TryAdd(indices, ring);
                    }
                }

                var revealed = 0;
                var fires = CEntMan.AllEntityQueryEnumerator<KsExplosionFireComponent>();
                while (fires.MoveNext(out _, out var fireComponent))
                    revealed = fireComponent.Reveal.Revealed;

                for (var x = -HalfWidth; x <= HalfWidth; x++)
                {
                    for (var y = -HalfWidth; y <= HalfWidth; y++)
                    {
                        var indices = new Vector2i(x, y);
                        if (mapSystem.GetTileRef(gridUid, gridComponent, indices).Tile.TypeId == floorId)
                            continue;

                        broken++;
                        if (!rings.TryGetValue(indices, out var ring) || ring >= revealed)
                            late.Add(indices);
                    }
                }
            });
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(broken, Is.GreaterThan(1), "The explosion never broke the floor.");
            Assert.That(late, Is.Empty, "These tiles were seen broken before their fire.");
        }
    }

    /// <summary>
    ///     A headless client draws nothing, so to it every explosion is out of view until culling is turned off.
    /// </summary>
    [Test]
    public async Task FireOutOfViewIsNotLaidOut()
    {
        var testMap = await Pair.CreateTestMap();
        await MakeFloorAsync(testMap, wall: false);
        await ExplodeAsync(testMap);

        var effects = 0;
        var laidOut = 0;
        for (var tick = 0; tick < MaxTicks; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                var fires = CEntMan.AllEntityQueryEnumerator<KsExplosionFireComponent>();
                while (fires.MoveNext(out _, out var fireComponent))
                {
                    effects++;
                    laidOut += fireComponent.Groups.Count;
                }
            });
        }

        Assert.That(effects, Is.GreaterThan(0), "There was no explosion to see.");
        Assert.That(laidOut, Is.Zero, "Fire nothing can see was laid out.");
    }

    [Test]
    public async Task AWallThatHoldsGetsNoFire()
    {
        await OverrideCVar(Side.Client, KsCCVars.ExplosionParticleCull, false);
        var testMap = await Pair.CreateTestMap();
        var gridUid = await MakeFloorAsync(testMap, wall: true);
        await ExplodeAsync(testMap);

        var wallsHit = 0;
        var fireballs = new List<KsExplosionFireball>();
        for (var tick = 0; tick < MaxTicks && fireballs.Count == 0; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                var fires = CEntMan.AllEntityQueryEnumerator<KsExplosionFireComponent>();
                while (fires.MoveNext(out _, out var fireComponent))
                {
                    fireballs.AddRange(fireComponent.Groups.Where(group => group.GridUid == gridUid)
                        .SelectMany(group => group.Fireballs));
                }

                var sources = CEntMan.AllEntityQueryEnumerator<ExplosionVisualsComponent>();
                while (sources.MoveNext(out _, out var visualsComponent))
                {
                    if (visualsComponent.Tiles.TryGetValue(gridUid, out var tilesByRing))
                        wallsHit = tilesByRing.Values.SelectMany(tiles => tiles).Count(indices => indices.X == WallColumn);
                }
            });
        }

        Assert.That(wallsHit, Is.GreaterThan(0), "The blast never reached the wall.");
        Assert.That(fireballs, Is.Not.Empty, "There was no fire at all.");

        // How far a fireball may lick past a wall's face is the layout's test; here, only that it was told of the walls.
        var pastFace = fireballs.Max(fireball => Enumerable.Range(-HalfWidth, HalfWidth * 2 + 1)
            .Max(y => fireball.Radius - KsExplosionFireLayoutTest.DistanceToTile(fireball.Position, new Vector2i(WallColumn, y))));
        Assert.That(pastFace, Is.LessThanOrEqualTo(0.5f + 1e-3f), "A fireball shows through the wall.");
    }
}
