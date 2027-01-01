#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Explosion.Shockwave;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.CCVar;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     The shockwave an explosion sends out: how it runs its course, and how many there can be.
/// </summary>
[TestFixture]
[TestOf(typeof(KsShockwaveSystem))]
public sealed class KsShockwaveTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestShockwaveExplosion";

    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestShockwaveExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  lightColor: '#00000000'
  ksVisuals: KsTestShockwaveVisuals

- type: ksExplosionVisuals
  id: KsTestShockwaveVisuals
";

    [TestCase(4)]
    [TestCase(10)]
    [TestCase(60)]
    public void WaveRunsOutAndFades(int rings)
    {
        var curve = new KsShockwaveCurve(rings);
        var previous = curve.Evaluate(0f);
        Assert.That(previous.Radius, Is.Zero);

        const int steps = 20;
        for (var i = 1; i <= steps; i++)
        {
            var sample = curve.Evaluate(curve.Duration * i / steps);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(sample.Radius, Is.GreaterThan(previous.Radius), "It only ever runs outwards.");
                Assert.That(sample.Shift, Is.LessThan(previous.Shift), "It only ever gets weaker.");
            }

            previous = sample;
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(previous.Radius, Is.EqualTo(curve.Reach).Within(1e-3f));
            Assert.That(previous.Shift, Is.Zero.Within(1e-3f), "It vanished while it could still be seen.");
        }
    }

    /// <summary>
    ///     Sets off an explosion on the client alone, far from any other, and returns the epicentre.
    /// </summary>
    private MapCoordinates Explode(MapId mapId, int index)
    {
        var visuals = CProtoMan.Index<KsExplosionVisualsPrototype>(CProtoMan.Index(_explosion).KsVisuals!.Value);
        var epicenter = new MapCoordinates(new Vector2(index * KsExplosionEffectSystem.CrowdRange * 2f, 0f), mapId);

        var source = CEntMan.Spawn(null, epicenter);
        var component = CEntMan.AddComponent<ExplosionVisualsComponent>(source);
        component.Epicenter = epicenter;
        component.ExplosionType = _explosion;
        for (var i = 0; i < visuals.TierRings[KsExplosionTier.Small]; i++)
            component.Intensity.Add(1f);

        Assert.That(CEntMan.System<KsExplosionEffectSystem>().TryStart((source, component)), Is.True);
        return epicenter;
    }

    private List<float> GetWavePositions()
    {
        var positions = new List<float>();
        var transformSystem = CEntMan.System<SharedTransformSystem>();
        var query = CEntMan.AllEntityQueryEnumerator<KsShockwaveComponent, TransformComponent>();
        while (query.MoveNext(out _, out var transformComponent))
            positions.Add(transformSystem.GetWorldPosition(transformComponent).X);

        return positions;
    }

    [Test]
    public async Task NewestWavesWinThenEnd()
    {
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        var expected = new List<float>();
        for (var i = 0; i < KsShockwaveSystem.MaxShockwaves + 2; i++)
        {
            await Client.WaitPost(() => expected.Add(Explode(testMap.MapId, i).X));
            // A tick apart, so that one is older than the next.
            await Client.WaitRunTicks(1);
        }

        await Client.WaitAssertion(() =>
            Assert.That(GetWavePositions().Select(x => MathF.Round(x)), Is.EquivalentTo(expected.GetRange(2, KsShockwaveSystem.MaxShockwaves))));

        // Until the newest wave is over, but not the rest of its explosion.
        var maxTicks = (int)Client.ResolveDependency<IGameTiming>().TickRate * 5;
        for (var tick = 0; tick < maxTicks && GetWavePositions().Count > 0; tick++)
            await Client.WaitRunTicks(1);

        await Client.WaitAssertion(() =>
        {
            Assert.That(GetWavePositions(), Is.Empty, "A wave never ended.");
            Assert.That(CEntMan.Count<KsExplosionEffectComponent>(), Is.GreaterThan(0), "The waves only ended with their explosions.");
        });
    }

    /// <summary>
    ///     Less motion leaves out the bent view, and nothing else.
    /// </summary>
    [TestCase(true)]
    [TestCase(false)]
    public async Task OnlyTheDistortionGoesUnderReducedMotion(bool reducedMotion)
    {
        await OverrideCVar(Side.Client, CCVars.ReducedMotion, reducedMotion);
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            Explode(testMap.MapId, 0);
            CEntMan.System<KsExplosionEffectSystem>().FrameUpdate(0.01f);

            var query = CEntMan.AllEntityQueryEnumerator<KsShockwaveComponent>();
            Assert.That(query.MoveNext(out var component), Is.True);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(component!.Distorts, Is.EqualTo(!reducedMotion));
                Assert.That(component.Reach?.OpenDistance, Is.GreaterThanOrEqualTo(component.Curve.Reach), "It never measured where walls stop it.");
            }
        });
    }
}
