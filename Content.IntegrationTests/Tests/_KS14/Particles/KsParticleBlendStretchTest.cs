#nullable enable
using System.Numerics;
using Content.Client._KS14.Particles;
using Content.IntegrationTests.Fixtures;
using Content.Shared._KS14.Particles;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Particles;

/// <summary>
///     <see cref="KsParticlesPrototype.Blend"/> and <see cref="KsParticlesPrototype.Stretch"/>: what can be checked of
///         them on a client that draws nothing.
/// </summary>
[TestFixture]
[TestOf(typeof(KsParticleStretch))]
public sealed class KsParticleBlendStretchTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    private readonly ProtoId<KsParticlesPrototype> _plain = "KsParticlesStretchTestPlain";
    private readonly ProtoId<KsParticlesPrototype> _child = "KsParticlesStretchTestChild";
    private readonly ProtoId<KsParticlesPrototype> _override = "KsParticlesStretchTestOverride";
    private readonly ProtoId<KsParticlesPrototype> _streak = "KsParticlesStretchTestStreak";

    [TestPrototypes]
    private const string Prototypes = @"
- type: ksParticles
  id: KsParticlesStretchTestPlain

- type: ksParticles
  abstract: true
  id: KsParticlesStretchTestParent
  blend: Additive
  stretch: 0.25

- type: ksParticles
  parent: KsParticlesStretchTestParent
  id: KsParticlesStretchTestChild

- type: ksParticles
  parent: KsParticlesStretchTestParent
  id: KsParticlesStretchTestOverride
  blend: Mix
  stretch: 0

- type: ksParticles
  id: KsParticlesStretchTestStreak
  size: 0.5, 0.5
  burst: 1
  spawning: 0
  lifespan: 10
  velocity: [ 20, 0 ]
  stretch: 2
";

    [Test]
    public async Task DefaultsAndInheritance()
    {
        await Client.WaitAssertion(() =>
        {
            var plain = Client.ProtoMan.Index(_plain);
            var child = Client.ProtoMan.Index(_child);
            var overridden = Client.ProtoMan.Index(_override);

            Assert.Multiple(() =>
            {
                Assert.That(plain.Blend, Is.EqualTo(KsParticleBlend.Mix), "existing prototypes blend as before");
                Assert.That(plain.Stretch, Is.Zero, "existing prototypes are not stretched");
                Assert.That(child.Blend, Is.EqualTo(KsParticleBlend.Additive), "blend is inherited");
                Assert.That(child.Stretch, Is.EqualTo(0.25f), "stretch is inherited");
                Assert.That(overridden.Blend, Is.EqualTo(KsParticleBlend.Mix), "a child can take blend back");
                Assert.That(overridden.Stretch, Is.Zero, "a child can take stretch back");
            });
        });
    }

    [Test]
    public void StretchLengthensAlongTheMotion()
    {
        var size = new Vector2(0.5f, 0.25f);
        var rotation = 1f;
        KsParticleStretch.Apply(new Vector2(0f, 4f), 0.5f, ref size, ref rotation);

        Assert.Multiple(() =>
        {
            Assert.That(size.X, Is.EqualTo(2.5f).Within(0.001f), "longer by speed times stretch");
            Assert.That(size.Y, Is.EqualTo(0.25f), "no wider");
            Assert.That(rotation, Is.EqualTo(MathF.PI / 2f).Within(0.001f), "turned along the velocity");
        });

        size = new Vector2(0.5f, 0.25f);
        rotation = 1f;
        KsParticleStretch.Apply(Vector2.Zero, 0.5f, ref size, ref rotation);

        Assert.Multiple(() =>
        {
            Assert.That(size, Is.EqualTo(new Vector2(0.5f, 0.25f)), "a still particle keeps its shape");
            Assert.That(rotation, Is.EqualTo(1f), "and its rotation");
        });
    }

    [Test]
    public async Task CullingBoxCoversTheStreak()
    {
        var testMap = await Pair.CreateTestMap();
        EntityUid emitterUid = default;

        await Client.WaitPost(() =>
        {
            emitterUid = CEntMan.System<KsParticlesSystem>().SpawnLocal(_streak, new EntityCoordinates(testMap.CMapUid, Vector2.Zero))!.Value;
        });
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var emitter = CEntMan.GetComponent<KsParticleEmitterComponent>(emitterUid);
            Assert.That(emitter.Alive, Is.EqualTo(1));

            // 20 m/s over 2 s of stretch is 40 m of streak, half of it ahead of the particle.
            var ahead = emitter.Particles[0].Position.X + 20f;
            Assert.That(emitter.WorldBounds.Right, Is.GreaterThanOrEqualTo(ahead - 0.001f), "the far end of the streak is inside");
        });
    }
}
