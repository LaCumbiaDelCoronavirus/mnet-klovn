#nullable enable
using System.Collections.Generic;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Explosion.Shockwave;
using Content.Client._KS14.Particles;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using Content.Shared.Maps;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     The dust a shockwave raises as it passes.
/// </summary>
[TestFixture]
[TestOf(typeof(KsShockwaveDustSystem))]
public sealed class KsShockwaveDustTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestDustExplosion";
    private readonly ProtoId<ContentTileDefinition> _floor = "FloorSteel";
    private readonly EntProtoId _wall = "KsTestDustWall";

    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestDustExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  lightColor: '#00000000'
  ksVisuals: KsTestDustVisuals

- type: ksExplosionVisuals
  id: KsTestDustVisuals
  shockwaveDust:
    particles: KsTestDust
    floorDensity: 1
    wallDensity: 6
    speed: 3

- type: ksParticles
  id: KsTestDust
  space: Local
  count: 1000
  spawning: 0
  lifespan: 30
  friction: 0.999
  tickRate: 20

- type: entity
  id: KsTestDustWall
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

    private List<KsParticle> GetDust()
    {
        var dust = new List<KsParticle>();
        var query = CEntMan.AllEntityQueryEnumerator<KsParticleEmitterComponent>();
        while (query.MoveNext(out var emitterComponent))
        {
            if (emitterComponent.Prototype?.ID == "KsTestDust")
                dust.AddRange(emitterComponent.Particles.AsSpan(0, emitterComponent.Alive).ToArray());
        }

        return dust;
    }

    private void Explode(MapCoordinates epicenter)
    {
        var visuals = CProtoMan.Index<KsExplosionVisualsPrototype>(CProtoMan.Index(_explosion).KsVisuals!.Value);
        var source = CEntMan.Spawn(null, epicenter);
        var component = CEntMan.AddComponent<ExplosionVisualsComponent>(source);
        component.Epicenter = epicenter;
        component.ExplosionType = _explosion;
        for (var i = 0; i < visuals.TierRings[KsExplosionTier.Normal]; i++)
            component.Intensity.Add(1f);

        Assert.That(CEntMan.System<KsExplosionEffectSystem>().TryStart((source, component)), Is.True);
        // Effects are culled by what was last drawn, and nothing is drawn here.
        CEntMan.System<KsParticlesSystem>().RecordView(epicenter.MapId, Box2.CenteredAround(epicenter.Position, new Vector2(20f)));
    }

    /// <summary>
    ///     Off the floor and back off a wall, which stops it; none in open space.
    /// </summary>
    [Test]
    public async Task RisesFromFloorAndWalls([Values(true, false)] bool onFloor)
    {
        await OverrideCVar(Side.Client, Content.Shared._KS14.CCVar.KsCCVars.ExplosionParticleCull, false);
        var testMap = await Pair.CreateTestMap();
        await Server.WaitPost(() =>
        {
            var mapSystem = SEntMan.System<SharedMapSystem>();
            var tile = new Tile(SProtoMan.Index(_floor).TileId);
            var gridComponent = SEntMan.GetComponent<MapGridComponent>(testMap.Grid);
            for (var x = -8; x <= 8; x++)
            {
                for (var y = -8; y <= 8; y++)
                    mapSystem.SetTile(testMap.Grid, gridComponent, new Vector2i(x, y), tile);
            }

            // A wall across the way east, its face 3 m from where the blast goes off.
            for (var y = -3; y <= 3; y++)
                SEntMan.SpawnEntity(_wall, new EntityCoordinates(testMap.Grid, new Vector2(4f, y + 0.5f)));
        });
        await Pair.RunTicksSync(5);

        var center = Vector2.Zero;
        await Client.WaitPost(() =>
        {
            var gridUid = CEntMan.GetEntity(SEntMan.GetNetEntity(testMap.Grid));
            center = CEntMan.System<SharedTransformSystem>().ToMapCoordinates(new EntityCoordinates(gridUid, new Vector2(0.5f, 0.5f))).Position;
            if (!onFloor)
                center += new Vector2(100f, 0f);

            Explode(new MapCoordinates(center, testMap.MapId));
        });

        await Client.WaitRunTicks(20);
        await Client.WaitAssertion(() =>
        {
            var dust = GetDust();
            if (!onFloor)
            {
                Assert.That(dust, Is.Empty, "Dust out of open space.");
                return;
            }

            // The emitter is at the blast, square to the grid, so a particle's position is its offset from there.
            Assert.That(dust, Is.Not.Empty, "No dust was raised.");
            using (Assert.EnterMultipleScope())
            {
                Assert.That(dust, Has.Some.Matches<KsParticle>(particle => particle.Position.X < -2f && particle.Velocity.X < 0f), "None off the floor.");
                Assert.That(dust, Has.Some.Matches<KsParticle>(particle => particle.Position.X > 2f && particle.Velocity.X < 0f), "None came back off the wall.");
                Assert.That(dust, Has.None.Matches<KsParticle>(particle => particle.Position.X > 4f && MathF.Abs(particle.Position.Y) < 2f), "Dust behind a wall the wave never passed.");
            }
        });
    }
}
