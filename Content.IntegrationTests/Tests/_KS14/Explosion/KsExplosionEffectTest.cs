#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Particles;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared._KS14.Particles;
using Content.Shared.CCVar;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using NUnit.Framework;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     The client's own explosion effect (<see cref="KsExplosionEffectSystem"/>): that it starts, plays the right parts for
///         the explosion's size and surroundings, outlives the server's visuals entity, and then cleans up after itself.
/// </summary>
[TestFixture]
[TestOf(typeof(KsExplosionEffectSystem))]
public sealed class KsExplosionEffectTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestEffectExplosion";
    private readonly ProtoId<KsParticlesPrototype> _tinyParticles = "KsTestExplosionTiny";
    private readonly ProtoId<KsParticlesPrototype> _sparks = "KsTestExplosionSparks";
    private readonly ProtoId<KsParticlesPrototype> _plume = "KsTestExplosionPlume";
    private readonly ProtoId<KsParticlesPrototype> _flash = "KsTestExplosionFlash";
    private readonly ProtoId<KsParticlesPrototype> _large = "KsTestExplosionLarge";

    // The second tier starts at two rings, so that a small blast is enough to reach it. The large one is out of reach.
    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestEffectExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestExplosionVisuals

- type: ksExplosionVisuals
  id: KsTestExplosionVisuals
  lightColor: '#00FF00'
  groundThrow: 0
  fireSprite:
    sprite: /Textures/Effects/explosion.rsi
    state: explosionfast
  tierRings:
    Tiny: 1
    Small: 2
    Large: 1000
  tiers:
    Tiny:
    - particles: KsTestExplosionTiny
    Small:
    - particles: KsTestExplosionSparks
      maxCrowd: null
    - particles: KsTestExplosionPlume
      delay: 0.3
      onGroundOnly: true
      maxCrowd: 1
    - particles: KsTestExplosionFlash
      flash: true
    Large:
    - particles: KsTestExplosionLarge

- type: ksParticles
  id: KsTestExplosionTiny
  count: 4
  burst: 4
  spawning: 0
  oneShot: true
  lifespan: 1

- type: ksParticles
  parent: KsTestExplosionTiny
  id: KsTestExplosionSparks

- type: ksParticles
  parent: KsTestExplosionTiny
  id: KsTestExplosionPlume

- type: ksParticles
  parent: KsTestExplosionTiny
  id: KsTestExplosionFlash

- type: ksParticles
  parent: KsTestExplosionTiny
  id: KsTestExplosionLarge
";

    /// <summary>
    ///     Everything seen of the effects while a blast played out.
    /// </summary>
    private sealed class Observations
    {
        public readonly Dictionary<ProtoId<KsParticlesPrototype>, float> Amounts = new();
        public readonly List<float> LightEnergies = [];
        public readonly List<Color> LightFireColors = [];
        public int Effects;
        public int TicksWithoutSource;
        public bool FireWithFrames;
        public int Left;
    }

    private async Task PrepareAsync()
    {
        // A headless client draws nothing, so it has no views to cull by.
        await OverrideCVar(Side.Client, KsCCVars.ExplosionParticleCull, false);
        await OverrideCVar(Side.Server, CCVars.ExplosionPersistence, 0.12f);
    }

    private async Task ExplodeAsync(EntityCoordinates coordinates, int count = 1)
    {
        await Server.WaitPost(() =>
        {
            var epicenter = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(coordinates);
            for (var i = 0; i < count; i++)
            {
                // Spread out, so that they aren't merged into one.
                SEntMan.System<ExplosionSystem>().QueueExplosion(epicenter.Offset(i * 3f, 0f), _explosion, totalIntensity: 60f,
                    slope: 5f, maxTileIntensity: 10f, cause: null, canCreateVacuum: false);
            }
        });
    }

    /// <summary>
    ///     Watches the client until the effects have come and gone.
    /// </summary>
    private async Task<Observations> WatchAsync()
    {
        var observations = new Observations();
        var seen = new HashSet<EntityUid>();
        var maxTicks = (int)Server.ResolveDependency<IGameTiming>().TickRate * 15;

        for (var tick = 0; tick < maxTicks; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() => Observe(observations, seen));
            if (observations.Effects > 0 && observations.Left == 0)
                break;
        }

        return observations;
    }

    private void Observe(Observations observations, HashSet<EntityUid> seen)
    {
        observations.Left = 0;
        var sourceLeft = CEntMan.AllEntityQueryEnumerator<ExplosionVisualsComponent>().MoveNext(out _, out _);

        var effects = CEntMan.AllEntityQueryEnumerator<KsExplosionEffectComponent>();
        while (effects.MoveNext(out var uid, out _))
        {
            observations.Left++;
            observations.Effects += seen.Add(uid) ? 1 : 0;
            observations.TicksWithoutSource += sourceLeft ? 0 : 1;
            observations.FireWithFrames |= CEntMan.TryGetComponent<KsExplosionFireComponent>(uid, out var fireComponent) &&
                                           fireComponent.Frames.Length > 1 &&
                                           fireComponent.Groups.Any(group => group.Fireballs.Length > 0);
        }

        var lights = CEntMan.AllEntityQueryEnumerator<KsExplosionLightComponent, PointLightComponent>();
        while (lights.MoveNext(out _, out var explosionLightComponent, out var pointLightComponent))
        {
            observations.Left++;
            observations.LightEnergies.Add(pointLightComponent.Energy);
            observations.LightFireColors.Add(explosionLightComponent.Curve.FireColor);
        }

        var emitters = CEntMan.AllEntityQueryEnumerator<KsParticleEmitterComponent, KsParticlesComponent>();
        while (emitters.MoveNext(out _, out _, out var particlesComponent))
        {
            if (particlesComponent.Prototype is not { } prototype)
                continue;

            observations.Left++;
            observations.Amounts[prototype] = particlesComponent.Amount;
        }
    }

    [Test]
    public async Task EffectOutlivesItsSourceThenCleansUp()
    {
        await PrepareAsync();
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        await ExplodeAsync(testMap.GridCoords);
        var observations = await WatchAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(observations.Effects, Is.EqualTo(1), "One explosion, one effect.");
            // Its particles live a second, far longer than the visuals entity does. A tick or two may pass while it
            // waits to be deleted, so one tick without a source proves nothing.
            Assert.That(observations.TicksWithoutSource, Is.GreaterThan(Server.ResolveDependency<IGameTiming>().TickRate / 2),
                "The effect ended with the server's visuals entity.");
            Assert.That(observations.FireWithFrames, Is.True, "No fire was laid out on the tiles.");
            Assert.That(observations.LightEnergies, Is.Not.Empty, "There was no light.");
            Assert.That(observations.LightFireColors, Is.All.EqualTo(Color.Lime), "The visuals' light colour was not used.");
            Assert.That(observations.Left, Is.Zero, "The effect, its light or its particles never went away.");
        }
    }

    [Test]
    public async Task EffectSurvivesItsGridBeingDeleted()
    {
        await PrepareAsync();
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);
        await ExplodeAsync(testMap.GridCoords);

        var maxTicks = (int)Server.ResolveDependency<IGameTiming>().TickRate * 5;
        var effects = 0;
        for (var tick = 0; tick < maxTicks && effects == 0; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() => effects = CEntMan.Count<KsExplosionEffectComponent>());
        }

        await Server.WaitPost(() => SEntMan.DeleteEntity(testMap.Grid.Owner));
        await Pair.RunTicksSync(3);

        var onMap = 0;
        await Client.WaitPost(() =>
        {
            var query = CEntMan.AllEntityQueryEnumerator<KsExplosionEffectComponent, TransformComponent>();
            while (query.MoveNext(out _, out var transformComponent))
            {
                if (transformComponent.MapID == testMap.MapId)
                    onMap++;
            }
        });

        Assert.That(onMap, Is.EqualTo(1), "The effect went with its grid.");
        await WatchAsync();
    }

    [Test]
    public async Task StagesFollowTierAndGround()
    {
        await PrepareAsync();
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        await ExplodeAsync(testMap.GridCoords);
        var onGround = await WatchAsync();

        // Well off the grid, in open space.
        await ExplodeAsync(new EntityCoordinates(testMap.MapUid, 100.5f, 100.5f));
        var inSpace = await WatchAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(onGround.Amounts.Keys, Is.EquivalentTo(new[] { _sparks, _plume, _flash }),
                "An explosion should play the stages of the highest tier it reaches, and only those.");
            Assert.That(inSpace.Amounts.Keys, Is.EquivalentTo(new[] { _sparks, _flash }),
                "A stage that needs a floor played without one.");
        }
    }

    [Test]
    public async Task CrowdedExplosionsThrowFewerParticles()
    {
        await PrepareAsync();
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        const int explosions = 3;
        await ExplodeAsync(new EntityCoordinates(testMap.MapUid, 100.5f, 100.5f), explosions);

        var amounts = new Dictionary<EntityUid, float>();
        var maxTicks = (int)Server.ResolveDependency<IGameTiming>().TickRate * 5;
        for (var tick = 0; tick < maxTicks && amounts.Count < explosions; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                var emitters = CEntMan.AllEntityQueryEnumerator<KsParticlesComponent>();
                while (emitters.MoveNext(out var uid, out var particlesComponent))
                {
                    if (particlesComponent.Prototype == _sparks)
                        amounts[uid] = particlesComponent.Amount;
                }
            });
        }

        // The first has nobody around it, the next one other, and the last two.
        var expected = Enumerable.Range(0, explosions).Select(KsExplosionStageSystem.GetCrowdScale).ToList();
        Assert.That(amounts.Values.OrderDescending(), Is.EqualTo(expected).Within(1e-4f));
        Assert.That(expected, Is.Ordered.Descending.And.Unique, "More explosions around should mean fewer particles from each.");
    }

    [Test]
    public async Task WithoutFlashesTheLightStaysDim()
    {
        await PrepareAsync();
        await OverrideCVar(Side.Client, KsCCVars.ExplosionFlash, false);
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        await ExplodeAsync(testMap.GridCoords);
        var dimmed = await WatchAsync();

        await OverrideCVar(Side.Client, KsCCVars.ExplosionFlash, true);
        await ExplodeAsync(testMap.GridCoords);
        var flashing = await WatchAsync();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(dimmed.LightEnergies, Is.Not.Empty);
            Assert.That(dimmed.LightEnergies, Is.All.LessThanOrEqualTo(KsExplosionLightCurve.MaxEnergyWithoutFlash));
            Assert.That(dimmed.Amounts.Keys, Does.Not.Contain(_flash), "The flash's own particles played.");
            Assert.That(flashing.LightEnergies, Has.Some.GreaterThan(KsExplosionLightCurve.MaxEnergyWithoutFlash));
            Assert.That(flashing.Amounts.Keys, Does.Contain(_flash));
        }
    }
}
