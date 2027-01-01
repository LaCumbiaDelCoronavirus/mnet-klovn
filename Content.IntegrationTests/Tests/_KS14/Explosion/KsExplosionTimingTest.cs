#nullable enable
using Content.Client._KS14.Explosion.Effects;
using Content.Shared._KS14.Explosion.Visuals;
using NUnit.Framework;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     The timing of an explosion's effects, without a client: how fire spreads, how the light falls, and how far away
///         the camera shakes.
/// </summary>
[TestFixture]
public sealed class KsExplosionTimingTest
{
    private const float FrameTime = 1f / 60f;

    /// <summary>
    ///     However big, a blast is fully alight this soon.
    /// </summary>
    private const float SpreadCap = 0.28f;

    [TestCase(1)]
    [TestCase(8)]
    [TestCase(60)]
    public void FireSpreadsOutwardsWithinTheCap(int rings)
    {
        var reveal = new KsExplosionFireReveal(rings, durationScale: 1f);
        reveal.Advance(0f, int.MaxValue);
        Assert.That(reveal.Revealed, rings == 1 ? Is.EqualTo(1) : Is.InRange(1, rings - 1), "It starts at the centre.");

        reveal.Advance(SpreadCap, int.MaxValue);
        Assert.That(reveal.Finished, Is.True);
        for (var ring = 1; ring < rings; ring++)
        {
            Assert.That(reveal.GetStart(ring), Is.GreaterThan(reveal.GetStart(ring - 1)));
            Assert.That(reveal.GetLife(ring), Is.LessThan(reveal.GetLife(ring - 1)));
        }
    }

    [Test]
    public void FireNeverRunsAheadOfTheDamage()
    {
        const int rings = 10;
        var reveal = new KsExplosionFireReveal(rings, durationScale: 1f);

        reveal.Advance(1f, limit: 3);
        Assert.That(reveal.Revealed, Is.EqualTo(4), "Rings 0 to 3 have taken damage.");

        // Ring 4 is long overdue, but must start burning only now, not part-way through its life.
        reveal.Advance(2f, limit: 4);
        Assert.That(reveal.Revealed, Is.EqualTo(5));
        Assert.That(reveal.GetStart(4), Is.EqualTo(2f));

        reveal.Advance(3f, int.MaxValue);
        Assert.That(reveal.Finished, Is.True);
    }

    [TestCase(2, false, true)]
    [TestCase(8, true, true)]
    [TestCase(40, true, true)]
    [TestCase(8, true, false)]
    public void LightPeaksThenOnlyFalls(int rings, bool hasEmber, bool flash)
    {
        var curve = new KsExplosionLightCurve(rings, hasEmber, flash, Color.White, Color.Orange, Color.Red);
        var limit = flash ? KsExplosionLightCurve.MaxEnergy : KsExplosionLightCurve.MaxEnergyWithoutFlash;

        // The ember flickers, so it is left out of the comparison: it is always far below the fire.
        var emberEnergy = 1.2f;
        var peaked = false;
        var previous = 0f;
        for (var age = 0f; age < curve.Duration; age += FrameTime)
        {
            var energy = curve.Evaluate(age).Energy;
            Assert.That(energy, Is.InRange(0f, limit));

            if (peaked && previous > emberEnergy)
                Assert.That(energy, Is.LessThanOrEqualTo(previous), $"It brightened again at {age} s.");

            peaked |= MathHelper.CloseTo(energy, curve.PeakEnergy) || energy < previous;
            previous = energy;
        }

        Assert.That(peaked, Is.True);
        Assert.That(curve.Evaluate(curve.Duration).Energy, Is.Zero.Within(1e-3f), "It should be out at the end.");
    }

    [Test]
    public void ShakingFadesWithDistance()
    {
        const int rings = 12;
        var atCentre = KsExplosionShakeSystem.GetTrauma(0f, rings, KsExplosionTier.Large);
        var near = KsExplosionShakeSystem.GetTrauma(rings, rings, KsExplosionTier.Large);
        var far = KsExplosionShakeSystem.GetTrauma(rings * 4f, rings, KsExplosionTier.Large);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(atCentre, Is.GreaterThan(near).And.LessThanOrEqualTo(1f));
            Assert.That(near, Is.GreaterThan(far));
            Assert.That(far, Is.GreaterThan(0f), "A big blast rumbles from far off.");
            Assert.That(KsExplosionShakeSystem.GetTrauma(rings * 6f, rings, KsExplosionTier.Large), Is.Zero);
            Assert.That(KsExplosionShakeSystem.GetTrauma(rings * 4f, rings, KsExplosionTier.Small), Is.Zero, "A small one doesn't.");
        }
    }
}
