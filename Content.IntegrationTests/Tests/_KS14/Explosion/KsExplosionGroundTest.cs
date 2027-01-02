#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Particles;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Fluids.EntitySystems;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared._KS14.Particles;
using Content.Shared.Chemistry.Components;
using Content.Shared.Explosion;
using Content.Shared.Gravity;
using Content.Shared.Maps;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     What the ground under an explosion does to its particles (<see cref="KsExplosionGroundSystem"/>).
/// </summary>
[TestFixture]
[TestOf(typeof(KsExplosionGroundSystem))]
public sealed class KsExplosionGroundTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestGroundExplosion";
    private readonly ProtoId<ExplosionPrototype> _shallowExplosion = "KsTestGroundExplosionShallow";
    private readonly ProtoId<KsParticlesPrototype> _dust = "KsTestGroundDust";
    private readonly ProtoId<KsParticlesPrototype> _smoke = "KsTestGroundSmoke";
    private readonly ProtoId<KsParticlesPrototype> _thrown = "KsTestGroundThrown";
    private readonly EntProtoId _source = "KsTestGroundSource";
    private readonly ProtoId<KsExplosionSurfacePrototype> _surface = "KsTestGroundSurface";

    // Tiles are registered once at startup, so a test can't bring its own.
    private static readonly ProtoId<ContentTileDefinition> Dirt = "FloorPlanetDirt";
    private static readonly ProtoId<ContentTileDefinition> Plating = "Plating";
    private static readonly ProtoId<ContentTileDefinition> Lattice = "Lattice";
    private static readonly ProtoId<KsExplosionSurfacePrototype> DirtSurface = "KsExplosionSurfaceDirt";
    private static readonly ProtoId<KsExplosionSurfacePrototype> PuddleSurface = "KsExplosionSurfacePuddle";

    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestGroundExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestGroundVisuals

- type: explosion
  id: KsTestGroundExplosionShallow
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestGroundVisualsShallow

- type: ksExplosionVisuals
  id: KsTestGroundVisuals
  tiers:
    Tiny:
    - particles: KsTestGroundDust
      material: Dust
    - particles: KsTestGroundSmoke
      material: Smoke

- type: ksExplosionVisuals
  parent: KsTestGroundVisuals
  id: KsTestGroundVisualsShallow
  groundThrow: 0

- type: ksParticles
  id: KsTestGroundDust
  count: 4
  burst: 4
  spawning: 0
  oneShot: true
  lifespan: 1

- type: ksParticles
  parent: KsTestGroundDust
  id: KsTestGroundSmoke

- type: ksParticles
  parent: KsTestGroundDust
  id: KsTestGroundThrown

- type: ksExplosionSurface
  id: KsTestGroundSurface
  throwTint: '#0000FF'
  materials:
    Dust:
      tint: '#FF0000'
      amount: 0.5
  throws:
  - particles: KsTestGroundThrown

- type: entity
  id: KsTestGroundSource
  components:
  - type: Transform
    anchored: true
  - type: KsExplosionSurfaceSource
    surface: KsTestGroundSurface
";

    [Test]
    public async Task SurfaceChangesAndAddsParticles()
    {
        var coordinates = await PrepareAsync();
        await Server.WaitPost(() => SEntMan.SpawnEntity(_source, coordinates));
        await Pair.RunTicksSync(5);

        var seen = await ExplodeAsync(coordinates, _explosion);
        Assert.That(seen.Keys, Is.EquivalentTo(new[] { _dust, _smoke, _thrown }));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(seen[_dust], Is.EqualTo((Color.Red, 0.5f)), "The dust did not take the ground's colour and amount.");
            Assert.That(seen[_smoke], Is.EqualTo((Color.White, 1f)), "The surface does not name smoke.");
            Assert.That(seen[_thrown].Color, Is.EqualTo(Color.Blue), "What was thrown up has the wrong colour.");
        }
    }

    [Test]
    public async Task ShallowExplosionThrowsNothingUp()
    {
        var coordinates = await PrepareAsync();
        await Server.WaitPost(() => SEntMan.SpawnEntity(_source, coordinates));
        await Pair.RunTicksSync(5);

        var seen = await ExplodeAsync(coordinates, _shallowExplosion);
        Assert.That(seen.Keys, Is.EquivalentTo(new[] { _dust, _smoke }));
    }

    [Test]
    public async Task NoDustOrSmokeInSpace()
    {
        var coordinates = await PrepareAsync();
        var mapUid = SEntMan.GetComponent<TransformComponent>(coordinates.EntityId).MapUid!.Value;
        var seen = await ExplodeAsync(new EntityCoordinates(mapUid, 100.5f, 100.5f), _explosion);

        Assert.That(seen, Is.Not.Empty);
        Assert.That(seen.Keys, Has.None.EqualTo(_dust).And.None.EqualTo(_smoke));
    }

    /// <summary>
    ///     Lattice and open space are weightless by the map's gravity, whatever the grid's. A floor is a floor either way.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task WithoutAFloorOnlyTheMapsGravityCounts(bool mapGravity)
    {
        var coordinates = await PrepareAsync();
        var mapUid = SEntMan.GetComponent<TransformComponent>(coordinates.EntityId).MapUid!.Value;
        await Server.WaitPost(() =>
        {
            SetGravity(mapUid, mapGravity);
            SetGravity(coordinates.EntityId, !mapGravity);
        });

        // A second tile, so that the grid keeps its floor.
        var lattice = coordinates.Offset(new Vector2(1f, 0f));
        await SetTileAsync(lattice, Lattice);
        await Pair.RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var groundSystem = CEntMan.System<KsExplosionGroundSystem>();
            var transformSystem = CEntMan.System<SharedTransformSystem>();
            KsExplosionGround Read(EntityCoordinates at) =>
                groundSystem.Read(transformSystem.ToMapCoordinates(CEntMan.GetCoordinates(SEntMan.GetNetCoordinates(at))));

            var expected = mapGravity ? KsExplosionGroundSystem.FloorSurface : KsExplosionGroundSystem.SpaceSurface;
            var openSpace = new EntityCoordinates(mapUid, 100.5f, 100.5f);
            using (Assert.EnterMultipleScope())
            {
                foreach (var (at, name) in new[] { (lattice, "lattice"), (openSpace, "open space") })
                {
                    var ground = Read(at);
                    Assert.That(ground.Exists, Is.False, $"There is a floor on {name}.");
                    Assert.That(ground.Layers.Select(layer => (ProtoId<KsExplosionSurfacePrototype>)layer.Surface.ID),
                        Is.EqualTo(new[] { expected }), $"Wrong surface on {name}.");
                }

                Assert.That(Read(coordinates).Exists, Is.True, "A floor is no longer one.");
            }
        });
    }

    private void SetGravity(EntityUid uid, bool enabled)
    {
        var gravityComponent = SEntMan.EnsureComponent<GravityComponent>(uid);
        gravityComponent.Enabled = enabled;
        gravityComponent.Inherent = true;
        SEntMan.Dirty(uid, gravityComponent);
    }

    /// <summary>
    ///     A tile that breaks in the tick the explosion starts is still what the explosion went off on, and a puddle adds
    ///         to it.
    /// </summary>
    [Test]
    public async Task BrokenTileAndPuddleAreRead()
    {
        var coordinates = await PrepareAsync();
        await SetTileAsync(coordinates, Dirt);
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<PuddleSystem>().TrySpillAt(coordinates, new Solution("Blood", 20), out _, sound: false)));
        await Pair.RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var clientCoordinates = CEntMan.GetCoordinates(SEntMan.GetNetCoordinates(coordinates));
            var gridUid = clientCoordinates.EntityId;
            var mapSystem = CEntMan.System<SharedMapSystem>();
            var gridComponent = CEntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(gridUid);
            var tile = mapSystem.TileIndicesFor(gridUid, gridComponent, clientCoordinates);
            var probeUid = CEntMan.SpawnEntity(null, clientCoordinates);
            var groundSystem = CEntMan.System<KsExplosionGroundSystem>();
            mapSystem.SetTile(gridUid, gridComponent, tile, new Tile(CProtoMan.Index(Plating).TileId));

            var broken = groundSystem.Read(probeUid).Layers.Select(layer => (ProtoId<KsExplosionSurfacePrototype>)layer.Surface.ID);
            Assert.That(broken, Is.EqualTo(new[] { PuddleSurface, DirtSurface }));

            groundSystem.FrameUpdate(0f);
            var later = groundSystem.Read(probeUid).Layers.Select(layer => (ProtoId<KsExplosionSurfacePrototype>)layer.Surface.ID);
            Assert.That(later, Is.EqualTo(new[] { PuddleSurface, KsExplosionGroundSystem.FloorSurface }));
            CEntMan.DeleteEntity(probeUid);
        });
    }

    /// <summary>
    ///     A puddle sprays in its liquid's colour, over the cloud of any look: dark liquids such as blood were lost under it.
    /// </summary>
    [Test]
    public async Task BloodSpraysOverTheCloud()
    {
        var coordinates = await PrepareAsync();
        await Server.WaitAssertion(() =>
            Assert.That(SEntMan.System<PuddleSystem>().TrySpillAt(coordinates, new Solution("Blood", 20), out _, sound: false)));
        await Pair.RunTicksSync(5);

        var seen = await ExplodeAsync(coordinates, _explosion);
        await Client.WaitAssertion(() =>
        {
            var highestCloud = CProtoMan.EnumeratePrototypes<KsExplosionVisualsPrototype>()
                .SelectMany(visuals => Enum.GetValues<KsExplosionTier>().SelectMany(visuals.GetStages))
                .Where(stage => stage.Material is KsExplosionMaterial.Dust or KsExplosionMaterial.Smoke)
                .Max(stage => CProtoMan.Index(stage.Particles).Layer);

            using (Assert.EnterMultipleScope())
            {
                foreach (var stage in CProtoMan.Index(PuddleSurface).Throws)
                {
                    Assert.That(seen, Contains.Key(stage.Particles), "The puddle did not spray.");
                    Assert.That(seen[stage.Particles].Color.R, Is.GreaterThan(seen[stage.Particles].Color.G), "The spray is not the blood's red.");
                    Assert.That(CProtoMan.Index(stage.Particles).Layer, Is.GreaterThan(highestCloud), $"{stage.Particles} can be drawn under a cloud.");
                }
            }
        });
    }

    private async Task<EntityCoordinates> PrepareAsync()
    {
        // A headless client draws nothing, so it has no views to cull by.
        await OverrideCVar(Side.Client, KsCCVars.ExplosionParticleCull, false);
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);
        return testMap.GridCoords;
    }

    private async Task SetTileAsync(EntityCoordinates coordinates, ProtoId<ContentTileDefinition> tile)
    {
        await Server.WaitPost(() => SEntMan.System<SharedMapSystem>().SetTile(coordinates.EntityId,
            SEntMan.GetComponent<Robust.Shared.Map.Components.MapGridComponent>(coordinates.EntityId), coordinates, new Tile(SProtoMan.Index(tile).TileId)));
    }

    /// <summary>
    ///     Every kind of particles the explosion threw out, with its colour and amount.
    /// </summary>
    private async Task<Dictionary<ProtoId<KsParticlesPrototype>, (Color Color, float Amount)>> ExplodeAsync(
        EntityCoordinates coordinates,
        ProtoId<ExplosionPrototype> explosion)
    {
        await Server.WaitPost(() => SEntMan.System<ExplosionSystem>().QueueExplosion(
            SEntMan.System<SharedTransformSystem>().ToMapCoordinates(coordinates), explosion, totalIntensity: 10f, slope: 5f,
            maxTileIntensity: 10f, cause: null, canCreateVacuum: false));

        var seen = new Dictionary<ProtoId<KsParticlesPrototype>, (Color, float)>();
        for (var tick = 0; tick < 60; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                var emitters = CEntMan.AllEntityQueryEnumerator<KsParticleEmitterComponent, KsParticlesComponent>();
                while (emitters.MoveNext(out _, out _, out var particlesComponent))
                {
                    if (particlesComponent.Prototype is { } prototype)
                        seen[prototype] = (particlesComponent.Color, particlesComponent.Amount);
                }
            });
        }

        return seen;
    }
}
