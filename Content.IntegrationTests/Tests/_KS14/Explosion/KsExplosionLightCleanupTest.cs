#nullable enable
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.Client.Explosion;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Explosion.EntitySystems;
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
///     The client-side light at an explosion's epicenter goes away, whether it is ours
///         (<see cref="KsExplosionLightSystem"/>) or, for a type with no visuals of ours, the one that
///         <see cref="ExplosionOverlaySystem"/> spawns. Upstream's used to be deleted on <c>ComponentRemove</c>, when the client-only textures
///         component that holds it could already be gone, so the light stayed lit forever.
/// </summary>
[TestFixture]
[TestOf(typeof(ExplosionOverlaySystem))]
[TestOf(typeof(KsExplosionLightSystem))]
public sealed class KsExplosionLightCleanupTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string UpstreamLight = "ExplosionLight";
    private const string UpstreamLookExplosion = "KsTestHarmlessLightExplosion";
    private const string OurLight = "KsExplosionLight";
    private const string OurLookExplosion = "KsTestHarmlessKsLightExplosion";

    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestHarmlessLightExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  texturePath: /Textures/Effects/fire.rsi
  fireStates: 3
  ksVisuals: null

- type: explosion
  id: KsTestHarmlessKsLightExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestHarmlessLightVisuals

- type: ksExplosionVisuals
  id: KsTestHarmlessLightVisuals
";

    [TestCase(UpstreamLookExplosion, UpstreamLight, OurLight)]
    [TestCase(OurLookExplosion, OurLight, UpstreamLight)]
    public async Task TestLightIsDeletedWithTheExplosion(string explosionId, string lightId, string otherLightId)
    {
        ProtoId<ExplosionPrototype> explosion = explosionId;

        // Keep the visuals around briefly, so the test doesn't wait out the default.
        await OverrideCVar(Side.Server, CCVars.ExplosionPersistence, 0.5f);

        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        await Server.WaitPost(() =>
        {
            var epicenter = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(testMap.GridCoords);
            SEntMan.System<ExplosionSystem>().QueueExplosion(epicenter, explosion, totalIntensity: 10f, slope: 5f,
                maxTileIntensity: 10f, cause: null, canCreateVacuum: false);
        });

        var ticksPerSecond = (int)Server.ResolveDependency<IGameTiming>().TickRate;
        var sawLight = false;
        var sawOtherLight = false;
        var serverVisualsGone = false;
        for (var tick = 0; tick < ticksPerSecond * 10 && !serverVisualsGone; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                sawLight |= CountLights(lightId) > 0;
                sawOtherLight |= CountLights(otherLightId) > 0;
            });
            await Server.WaitPost(() =>
                serverVisualsGone = sawLight && !SEntMan.EntityQueryEnumerator<ExplosionVisualsComponent>().MoveNext(out _));
        }

        // Let the deletion reach the client, and its queued deletions run. Our light also burns on for a while by design.
        var lightsLeft = int.MaxValue;
        for (var tick = 0; tick < ticksPerSecond * 5 && lightsLeft > 0; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() => lightsLeft = CountLights(lightId));
        }

        using (Assert.EnterMultipleScope())
        {
            Assert.That(sawLight, Is.True, "The client never spawned the explosion's light.");
            Assert.That(sawOtherLight, Is.False, $"{otherLightId} was spawned too: both looks played at once.");
            Assert.That(serverVisualsGone, Is.True, "The explosion's visuals entity was never deleted on the server.");
            Assert.That(lightsLeft, Is.Zero, "The explosion's light outlived the explosion.");
        }
    }

    private int CountLights(string lightId)
    {
        var count = 0;
        var query = CEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var metaData))
        {
            if (metaData.EntityPrototype?.ID == lightId)
                count++;
        }

        return count;
    }
}
