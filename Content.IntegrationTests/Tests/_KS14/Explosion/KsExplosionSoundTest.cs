#nullable enable
using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Explosion;
using Content.Shared.Station.Components;
using NUnit.Framework;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     What an explosion of each size sounds like, and what is heard after it.
/// </summary>
[TestFixture]
[TestOf(typeof(KsExplosionSoundSystem))]
public sealed class KsExplosionSoundTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string DebrisFile = "/Audio/Effects/saw.ogg";
    private const string CreakFile = "/Audio/Effects/sparks1.ogg";

    private readonly ProtoId<ExplosionPrototype> _sized = "KsTestSizedSoundExplosion";
    private readonly ProtoId<ExplosionPrototype> _withoutLarge = "KsTestWithoutLargeSoundExplosion";
    private readonly ProtoId<ExplosionPrototype> _normal = "KsTestNormalSoundExplosion";
    private readonly ProtoId<ExplosionPrototype> _large = "KsTestLargeSoundExplosion";
    private readonly ProtoId<ExplosionPrototype> _quiet = "KsTestQuietExplosion";

    // Every blast here is of the one tier its visuals name, however few rings it has.
    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestSizedSoundExplosion
  damagePerIntensity: { types: { Blunt: 0 } }
  smallSoundIterationThreshold: 3
  ksLargeSoundIterationThreshold: 5

- type: explosion
  id: KsTestWithoutLargeSoundExplosion
  damagePerIntensity: { types: { Blunt: 0 } }
  smallSoundIterationThreshold: 3
  ksLargeSoundIterationThreshold: 5
  ksLargeSound: null
  ksLargeSoundFar: null

- type: explosion
  id: KsTestNormalSoundExplosion
  damagePerIntensity: { types: { Blunt: 0 } }
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestNormalSoundVisuals

- type: explosion
  id: KsTestLargeSoundExplosion
  damagePerIntensity: { types: { Blunt: 0 } }
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestLargeSoundVisuals

- type: explosion
  id: KsTestQuietExplosion
  damagePerIntensity: { types: { Blunt: 0 } }
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestQuietVisuals

- type: ksExplosionVisuals
  id: KsTestNormalSoundVisuals
  tierRings: { Normal: 1 }
  debrisSound:
    path: /Audio/Effects/saw.ogg
  creakSound:
    path: /Audio/Effects/sparks1.ogg

- type: ksExplosionVisuals
  parent: KsTestNormalSoundVisuals
  id: KsTestLargeSoundVisuals
  tierRings: { Large: 1 }

- type: ksExplosionVisuals
  parent: KsTestLargeSoundVisuals
  id: KsTestQuietVisuals
  debrisSound: null
";

    [Test]
    public void SoundFollowsSize()
    {
        var sized = SProtoMan.Index(_sized);
        var withoutLarge = SProtoMan.Index(_withoutLarge);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sized.KsGetSound(2), Is.SameAs(sized.SmallSound));
            Assert.That(sized.KsGetSoundFar(2), Is.SameAs(sized.SmallSoundFar));
            Assert.That(sized.KsGetSound(4), Is.SameAs(sized.Sound));
            Assert.That(sized.KsGetSoundFar(4), Is.SameAs(sized.SoundFar));
            Assert.That(sized.KsGetSound(5), Is.SameAs(sized.KsLargeSound));
            Assert.That(sized.KsGetSoundFar(5), Is.SameAs(sized.KsLargeSoundFar));
            Assert.That(withoutLarge.KsGetSound(5), Is.SameAs(withoutLarge.Sound));
            Assert.That(withoutLarge.KsGetSoundFar(5), Is.SameAs(withoutLarge.SoundFar));
        }
    }

    /// <summary>
    ///     The server sends the near sound out to twice the rings in metres, and there is no far sound for those who get it.
    /// </summary>
    [Test]
    public void EveryoneSentTheNearSoundCanHearIt()
    {
        var usual = SProtoMan.Index(_normal); // Names no sounds or thresholds itself.
        using (Assert.EnterMultipleScope())
        {
            for (var rings = 1; rings <= ExplosionSystem.MaxExplosionAudioRange; rings++)
            {
                Assert.That(usual.KsGetSound(rings).Params.MaxDistance,
                    Is.GreaterThanOrEqualTo(Math.Min(rings * 2, ExplosionSystem.MaxExplosionAudioRange)),
                    $"{rings} rings.");
            }
        }
    }

    /// <summary>
    ///     The large sound is a default, so a type given a sound of its own has to turn it off.
    /// </summary>
    [Test]
    public void CustomSoundsStayAtAnySize()
    {
        var usual = SProtoMan.Index(_sized); // Names no sounds itself.
        using (Assert.EnterMultipleScope())
        {
            foreach (var explosion in SProtoMan.EnumeratePrototypes<ExplosionPrototype>())
            {
                if (GetSource(explosion.Sound) != GetSource(usual.Sound))
                    Assert.That(explosion.KsGetSound(int.MaxValue), Is.SameAs(explosion.Sound), $"{explosion.ID} loses its own sound when large.");
                if (GetSource(explosion.SoundFar) != GetSource(usual.SoundFar))
                    Assert.That(explosion.KsGetSoundFar(int.MaxValue), Is.SameAs(explosion.SoundFar), $"{explosion.ID} loses its own far sound when large.");
            }
        }
    }

    private static string? GetSource(SoundSpecifier sound) => sound switch
    {
        SoundCollectionSpecifier collection => collection.Collection?.ToString(),
        SoundPathSpecifier path => path.Path.ToString(),
        _ => null,
    };

    /// <summary>
    ///     Sets off blasts one after another in the same place, and returns how often each later sound played.
    /// </summary>
    private async Task<Dictionary<string, int>> ListenAsync(ProtoId<ExplosionPrototype> explosion, EntityCoordinates coordinates, int count = 1)
    {
        var heard = new HashSet<EntityUid>();
        var counts = new Dictionary<string, int> { [DebrisFile] = 0, [CreakFile] = 0 };
        var started = false;

        // The last blast's can still be playing.
        await Client.WaitPost(() =>
        {
            var query = CEntMan.AllEntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out var uid, out _))
                heard.Add(uid);
        });

        var maxTicks = (int)Server.ResolveDependency<IGameTiming>().TickRate * 15;

        for (var tick = 0; tick < maxTicks; tick++)
        {
            if (tick < count)
                await Server.WaitPost(() => Explode(explosion, coordinates));

            await Pair.RunTicksSync(1);

            var effects = 0;
            await Client.WaitPost(() =>
            {
                effects = CEntMan.Count<KsExplosionEffectComponent>();
                var query = CEntMan.AllEntityQueryEnumerator<AudioComponent>();
                while (query.MoveNext(out var uid, out var audioComponent))
                {
                    if (counts.ContainsKey(audioComponent.FileName) && heard.Add(uid))
                        counts[audioComponent.FileName]++;
                }
            });

            started |= effects > 0;
            if (started && effects == 0)
                return counts;
        }

        Assert.Fail("The explosion never came and went.");
        return counts;
    }

    private void Explode(ProtoId<ExplosionPrototype> explosion, EntityCoordinates coordinates)
    {
        SEntMan.System<ExplosionSystem>().QueueExplosion(SEntMan.System<SharedTransformSystem>().ToMapCoordinates(coordinates), explosion,
            totalIntensity: 5f, slope: 5f, maxTileIntensity: 10f, cause: null, canCreateVacuum: false);
    }

    [Test]
    public async Task LaterSoundsFollowSizeAndGround()
    {
        await OverrideCVar(Side.Client, KsCCVars.ExplosionParticleCull, false);
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        var normalOffStation = await ListenAsync(_normal, testMap.GridCoords);
        var largeOffStation = await ListenAsync(_large, testMap.GridCoords);
        var inSpace = await ListenAsync(_large, new EntityCoordinates(testMap.MapUid, 100.5f, 100.5f));

        await Server.WaitPost(() => SEntMan.EnsureComponent<StationMemberComponent>(testMap.Grid));
        await Pair.RunTicksSync(5);
        var normal = await ListenAsync(_normal, testMap.GridCoords);
        var large = await ListenAsync(_large, testMap.GridCoords);
        var quiet = await ListenAsync(_quiet, testMap.GridCoords);

        using (Assert.EnterMultipleScope())
        {
            Assert.That((normalOffStation[DebrisFile], normalOffStation[CreakFile]), Is.EqualTo((1, 0)));
            Assert.That((largeOffStation[DebrisFile], largeOffStation[CreakFile]), Is.EqualTo((1, 0)), "Only a station's hull creaks.");
            Assert.That((inSpace[DebrisFile], inSpace[CreakFile]), Is.EqualTo((0, 0)), "There was nothing to fall or creak.");
            Assert.That((normal[DebrisFile], normal[CreakFile]), Is.EqualTo((1, 0)), "Only a large explosion makes the hull creak.");
            Assert.That((large[DebrisFile], large[CreakFile]), Is.EqualTo((1, 1)));
            Assert.That((quiet[DebrisFile], quiet[CreakFile]), Is.EqualTo((0, 1)), "Looks can leave out a sound they inherited.");
        }
    }

    [Test]
    public async Task ExplosionsTogetherAreHeardOnceAfterwards()
    {
        await OverrideCVar(Side.Client, KsCCVars.ExplosionParticleCull, false);
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        var counts = await ListenAsync(_normal, testMap.GridCoords, count: 3);
        Assert.That(counts[DebrisFile], Is.EqualTo(1));
    }
}
