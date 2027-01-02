#nullable enable
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Particles;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared._KS14.Particles;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Particles;

/// <summary>
///     Shockwaves shoving the particles already in the air (<see cref="KsParticlesSystem.Push"/>).
/// </summary>
[TestFixture]
[TestOf(typeof(KsParticlesSystem))]
public sealed class KsParticlePushTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private readonly ProtoId<KsParticlesPrototype> _pushed = "KsParticlePushTestPushed";
    private readonly ProtoId<KsParticlesPrototype> _unpushed = "KsParticlePushTestUnpushed";
    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestPushExplosion";

    [TestPrototypes]
    private const string Prototypes = @"
- type: ksParticles
  id: KsParticlePushTestPushed
  space: World
  count: 8
  spawning: 0
  lifespan: 0
  shockwavePush: 10
  tickRate: 20

- type: ksParticles
  id: KsParticlePushTestUnpushed
  space: World
  count: 8
  spawning: 0
  lifespan: 0
  tickRate: 20

- type: explosion
  id: KsTestPushExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  lightColor: '#00000000'
  ksVisuals: KsTestPushVisuals

- type: ksExplosionVisuals
  id: KsTestPushVisuals
";

    private KsParticlesSystem ClientSystem => CEntMan.System<KsParticlesSystem>();

    /// <summary>
    ///     An emitter at the origin holding one particle at <paramref name="position"/>.
    /// </summary>
    private Entity<KsParticlesComponent, KsParticleEmitterComponent> SpawnOne(MapId mapId, ProtoId<KsParticlesPrototype> prototype, Vector2 position)
    {
        var mapUid = CEntMan.System<SharedMapSystem>().GetMap(mapId);
        var uid = ClientSystem.SpawnLocal(prototype, new EntityCoordinates(mapUid, Vector2.Zero), once: true)!.Value;
        var emitter = (uid, CEntMan.GetComponent<KsParticlesComponent>(uid), CEntMan.GetComponent<KsParticleEmitterComponent>(uid));

        ClientSystem.FrameUpdate(0f);
        Assert.That(ClientSystem.Emit(emitter, position, position, Vector2.Zero, 1f, Color.White, 1), Is.EqualTo(1));
        ClientSystem.FrameUpdate(0f);
        return emitter;
    }

    private void Age(Entity<KsParticlesComponent, KsParticleEmitterComponent> emitter, float seconds)
    {
        for (var age = 0f; age < seconds; age += emitter.Comp2.TickLength)
            ClientSystem.Step(emitter.Comp1, emitter.Comp2, emitter.Comp2.Prototype!, emitter.Comp2.TickLength);
    }

    [Test]
    public async Task OnlyWhatTheWaveRanOverIsPushedAway()
    {
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var mapId = testMap.MapId;
            var inBand = SpawnOne(mapId, _pushed, new Vector2(0f, 2f));
            var beyond = SpawnOne(mapId, _pushed, new Vector2(0f, 4f));
            var behindWall = SpawnOne(mapId, _pushed, new Vector2(2f, 0f));
            var unpushed = SpawnOne(mapId, _unpushed, new Vector2(0f, 2f));
            foreach (var emitter in new[] { inBand, beyond, behindWall, unpushed })
                Age(emitter, 1f);

            var young = SpawnOne(mapId, _pushed, new Vector2(0f, 2f));

            var curve = new KsShockwaveCurve(5);
            var reach = new KsShockwaveReach(curve.Reach);
            reach.Block(new[] { new Vector2(1f, -0.5f), new Vector2(1.5f, -0.5f), new Vector2(1.5f, 0.5f), new Vector2(1f, 0.5f) });
            var front = new KsShockwaveFront(Vector2.Zero, Angle.Zero, reach, curve, 1f, 3f);
            ClientSystem.Push(mapId, front, 1, 0.1f);

            var expected = 10f * curve.GetStrength(2f);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(inBand.Comp2.Particles[0].Velocity.Y, Is.EqualTo(expected).Within(1e-3f), "Not pushed away from the blast.");
                Assert.That(inBand.Comp2.Particles[0].Velocity.X, Is.Zero.Within(1e-3f));
                Assert.That(beyond.Comp2.Particles[0].Velocity, Is.EqualTo(Vector3.Zero), "Pushed before the wave got there.");
                Assert.That(behindWall.Comp2.Particles[0].Velocity, Is.EqualTo(Vector3.Zero), "Pushed through a wall.");
                Assert.That(unpushed.Comp2.Particles[0].Velocity, Is.EqualTo(Vector3.Zero), "Pushed an effect that is not to be.");
                Assert.That(young.Comp2.Particles[0].Velocity, Is.EqualTo(Vector3.Zero), "The blast pushed its own cloud.");
            }

            ClientSystem.Push(mapId, front, 1, 0.1f);
            Assert.That(inBand.Comp2.Particles[0].Velocity.Y, Is.EqualTo(expected).Within(1e-3f), "One wave pushed it twice.");
        });
    }

    /// <summary>
    ///     An explosion next to a cloud that was already there clears it away.
    /// </summary>
    [Test]
    public async Task ExplosionPushesAnOlderCloud()
    {
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        Entity<KsParticlesComponent, KsParticleEmitterComponent> cloud = default;
        await Client.WaitPost(() =>
        {
            cloud = SpawnOne(testMap.MapId, _pushed, new Vector2(2f, 0f));
            Age(cloud, 1f);
        });

        await Client.WaitPost(() =>
        {
            var visuals = CProtoMan.Index<KsExplosionVisualsPrototype>(CProtoMan.Index(_explosion).KsVisuals!.Value);
            var epicenter = new MapCoordinates(Vector2.Zero, testMap.MapId);
            var source = CEntMan.Spawn(null, epicenter);
            var component = CEntMan.AddComponent<ExplosionVisualsComponent>(source);
            component.Epicenter = epicenter;
            component.ExplosionType = _explosion;
            for (var i = 0; i < visuals.TierRings[KsExplosionTier.Small]; i++)
                component.Intensity.Add(1f);

            Assert.That(CEntMan.System<KsExplosionEffectSystem>().TryStart((source, component)), Is.True);
        });

        await Client.WaitRunTicks(15);
        await Client.WaitAssertion(() =>
            Assert.That(cloud.Comp2!.Particles[0].Position.X, Is.GreaterThan(2.5f), "The cloud stayed where it was."));
    }
}
