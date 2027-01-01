#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.Client._KS14.Explosion.Effects;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Explosion.EntitySystems;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Explosion;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     Choosing another style for explosions (<see cref="KsCCVars.ExplosionLook"/>) while in game.
/// </summary>
[TestFixture]
[TestOf(typeof(KsExplosionLookSystem))]
public sealed class KsExplosionLookTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string Look = "KsTestLook";

    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestLookExplosion";
    private readonly ProtoId<KsExplosionVisualsPrototype> _usual = "KsTestLookUsual";
    private readonly ProtoId<KsExplosionVisualsPrototype> _other = "KsTestLookOther";
    private readonly ProtoId<KsExplosionVisualsPrototype> _unnamed = "KsTestLookUnnamed";

    [TestPrototypes]
    private const string Prototypes = @"
- type: explosion
  id: KsTestLookExplosion
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestLookUsual

- type: ksExplosionVisuals
  id: KsTestLookUsual
  fireSprite:
    sprite: /Textures/Effects/explosion.rsi
    state: explosionfast
  tierRings:
    Tiny: 1
    Large: 1000

- type: ksExplosionVisuals
  parent: KsTestLookUsual
  id: KsTestLookOther
  fireReach: 0.01

- type: ksExplosionVisuals
  parent: KsTestLookUsual
  id: KsTestLookUnnamed

- type: ksExplosionLook
  id: KsTestLook
  maxTier: Normal
  visuals:
    KsTestLookUsual: KsTestLookOther
";

    [Test]
    public async Task ChosenLookChangesTheNextExplosion()
    {
        await OverrideCVar(Side.Client, KsCCVars.ExplosionParticleCull, false);
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        var (usualVisuals, usualRing) = await ExplodeAsync(testMap.MapUid, 100.5f);
        await OverrideCVar(Side.Client, KsCCVars.ExplosionLook, Look);
        var (otherVisuals, otherRing) = await ExplodeAsync(testMap.MapUid, 200.5f);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(usualVisuals, Is.EqualTo(_usual), "An explosion should look as usual until another look is chosen.");
            Assert.That(otherVisuals, Is.EqualTo(_other), "The chosen look was not used.");
            Assert.That(usualRing, Is.GreaterThan(0), "Fire should reach past the centre.");
            Assert.That(otherRing, Is.Zero, "Fire went further than the visuals' reach.");
        }
    }

    [Test]
    public async Task LookLeavesTheRestAlone()
    {
        await OverrideCVar(Side.Client, KsCCVars.ExplosionLook, Look);
        await Client.WaitAssertion(() =>
        {
            var lookSystem = CEntMan.System<KsExplosionLookSystem>();
            var usual = CProtoMan.Index(_usual);
            var unnamed = CProtoMan.Index(_unnamed);
            var largeRings = usual.TierRings[KsExplosionTier.Large];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(lookSystem.Apply(usual, largeRings - 1).ID, Is.EqualTo(_other.Id));
                Assert.That(lookSystem.Apply(usual, largeRings), Is.SameAs(usual), "It is bigger than the look is for.");
                Assert.That(lookSystem.Apply(unnamed, 1), Is.SameAs(unnamed), "The look does not name these visuals.");
            }
        });
    }

    [Test]
    public void DefaultLookExists()
    {
        Assert.That(CProtoMan.HasIndex<KsExplosionLookPrototype>(KsCCVars.ExplosionLook.DefaultValue));
    }

    /// <summary>
    ///     Sets off an explosion in open space and waits for its fire.
    /// </summary>
    /// <returns>The visuals it got, and the outermost ring with a fireball.</returns>
    private async Task<(ProtoId<KsExplosionVisualsPrototype> Visuals, int OuterRing)> ExplodeAsync(EntityUid mapUid, float x)
    {
        await Server.WaitPost(() =>
        {
            var epicenter = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(new EntityCoordinates(mapUid, x, 0.5f));
            SEntMan.System<ExplosionSystem>().QueueExplosion(epicenter, _explosion, totalIntensity: 60f, slope: 5f,
                maxTileIntensity: 10f, cause: null, canCreateVacuum: false);
        });

        (ProtoId<KsExplosionVisualsPrototype>, int)? found = null;
        for (var tick = 0; tick < 300 && found == null; tick++)
        {
            await Pair.RunTicksSync(1);
            await Client.WaitPost(() =>
            {
                var effects = CEntMan.AllEntityQueryEnumerator<KsExplosionEffectComponent, KsExplosionFireComponent, TransformComponent>();
                while (effects.MoveNext(out _, out var effectComponent, out var fireComponent, out var transformComponent))
                {
                    var fireballs = fireComponent.Groups.SelectMany(group => group.Fireballs).ToList();
                    // The one before may still be there.
                    if (fireballs.Count > 0 && System.MathF.Abs(transformComponent.LocalPosition.X - x) < 1f)
                        found = (effectComponent.Visuals.ID, fireballs.Max(fireball => fireball.Ring));
                }
            });
        }

        Assert.That(found, Is.Not.Null, "The explosion never showed any fire.");
        return found!.Value;
    }
}
