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
using Content.Shared.Explosion.Components;
using NUnit.Framework;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     Which style an explosion is drawn in: the one the exploding entity names, then its type's, then the default
///         (<see cref="KsExplosionLookPrototype.Default"/>).
/// </summary>
[TestFixture]
[TestOf(typeof(KsExplosionLookSystem))]
public sealed class KsExplosionLookTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private const string Look = "KsTestLook";

    private readonly ProtoId<ExplosionPrototype> _explosionWithLook = "KsTestLookExplosionWithLook";
    private readonly ProtoId<KsExplosionVisualsPrototype> _third = "KsTestLookThird";
    private readonly ProtoId<KsExplosionLookPrototype> _lookId = Look;
    private readonly EntProtoId _bomb = "KsTestLookBomb";

    private readonly ProtoId<ExplosionPrototype> _explosion = "KsTestLookExplosion";
    private readonly ProtoId<KsExplosionVisualsPrototype> _usual = "KsTestLookUsual";
    private readonly ProtoId<KsExplosionVisualsPrototype> _other = "KsTestLookOther";
    private readonly ProtoId<KsExplosionVisualsPrototype> _unnamed = "KsTestLookUnnamed";

    private static readonly ProtoId<ExplosionPrototype> DemolitionCharge = "DemolitionCharge";
    private static readonly EntProtoId ProjectileFireball = "ProjectileFireball";
    private static readonly ProtoId<KsExplosionLookPrototype> FireballLook = "Fireball";
    private static readonly ProtoId<KsExplosionVisualsPrototype> FireVisuals = "KsExplosionFire";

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

- type: explosion
  id: KsTestLookExplosionWithLook
  damagePerIntensity:
    types:
      Blunt: 0
  tileBreakChance: [ 0 ]
  tileBreakIntensity: [ 0 ]
  ksVisuals: KsTestLookUsual
  ksLook: KsTestLookThirdLook

- type: entity
  id: KsTestLookBomb
  components:
  - type: KsExplosionLook
    look: KsTestLook

- type: ksExplosionVisuals
  parent: KsTestLookUsual
  id: KsTestLookThird

- type: ksExplosionLook
  id: KsTestLookThirdLook
  visuals:
    KsTestLookUsual: KsTestLookThird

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
    public async Task ContentNamesLook()
    {
        await OverrideCVar(Side.Client, KsCCVars.ExplosionParticleCull, false);
        var testMap = await Pair.CreateTestMap();
        await Pair.RunTicksSync(5);

        var (usualVisuals, usualRing) = await ExplodeAsync(testMap.MapUid, 100.5f);
        var (typeVisuals, _) = await ExplodeAsync(testMap.MapUid, 200.5f, _explosionWithLook);
        var (entityVisuals, _) = await ExplodeAsync(testMap.MapUid, 300.5f, _explosionWithLook, _bomb);
        var (entityOnlyVisuals, entityOnlyRing) = await ExplodeAsync(testMap.MapUid, 400.5f, _explosion, _bomb);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(usualVisuals, Is.EqualTo(_usual), "The default look does not name these visuals.");
            Assert.That(typeVisuals, Is.EqualTo(_third), "The explosion type's look was not used.");
            Assert.That(entityVisuals, Is.EqualTo(_other), "The exploding entity's look should go over its type's.");
            Assert.That(entityOnlyVisuals, Is.EqualTo(_other), "The exploding entity's look was not used.");
            Assert.That(usualRing, Is.GreaterThan(0), "Fire should reach past the centre.");
            Assert.That(entityOnlyRing, Is.Zero, "Fire went further than the visuals' reach.");
        }
    }

    [Test]
    public async Task NamedLookIsForAnySizeAndLeavesTheRestAlone()
    {
        await Client.WaitAssertion(() =>
        {
            var lookSystem = CEntMan.System<KsExplosionLookSystem>();
            var usual = CProtoMan.Index(_usual);
            var unnamed = CProtoMan.Index(_unnamed);
            var fire = CProtoMan.Index(FireVisuals);
            var largeRings = usual.TierRings[KsExplosionTier.Large];

            using (Assert.EnterMultipleScope())
            {
                Assert.That(lookSystem.Apply(usual, largeRings, _lookId).ID, Is.EqualTo(_other.Id),
                    "A look that content names is for any size.");
                Assert.That(lookSystem.Apply(unnamed, 1, _lookId), Is.SameAs(unnamed),
                    "The look does not name these visuals.");
                Assert.That(lookSystem.Apply(fire, 1, FireballLook), Is.SameAs(fire),
                    "Naming the fireball should keep the default look off.");
            }
        });
    }

    [Test]
    public async Task UnnamedExplosionGetsTheDefaultLook()
    {
        await Client.WaitAssertion(() =>
        {
            var lookSystem = CEntMan.System<KsExplosionLookSystem>();
            var defaultLook = CProtoMan.EnumeratePrototypes<KsExplosionLookPrototype>().Single(look => look.Default);

            using (Assert.EnterMultipleScope())
            {
                foreach (var (from, to) in defaultLook.Visuals)
                {
                    var visuals = CProtoMan.Index(from);
                    Assert.That(lookSystem.Apply(visuals, 1).ID, Is.EqualTo(to.Id), $"{from} did not get the default look.");

                    if (defaultLook.MaxTier >= KsExplosionTier.Large)
                        continue;

                    Assert.That(lookSystem.Apply(visuals, visuals.TierRings[KsExplosionTier.Large]), Is.SameAs(visuals),
                        $"{from} is bigger than the default look is for.");
                }
            }
        });
    }

    [Test]
    public void ExactlyOneLookIsDefault()
    {
        var defaults = CProtoMan.EnumeratePrototypes<KsExplosionLookPrototype>()
            .Where(look => look.Default)
            .Select(look => look.ID);

        Assert.That(defaults.ToList(), Has.Count.EqualTo(1));
    }

    /// <summary>
    ///     The partials in _KS14/Explosion/Partials add to upstream's prototypes without replacing what they had.
    /// </summary>
    [Test]
    public async Task ContentLooksAreMergedIn()
    {
        await Server.WaitAssertion(() =>
        {
            var demolition = SProtoMan.Index(DemolitionCharge);
            var fireball = SProtoMan.Index(ProjectileFireball);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(demolition.KsLook, Is.Not.Null);
                Assert.That(demolition.DamagePerIntensity.GetTotal().Float(), Is.GreaterThan(0f));
                Assert.That(fireball.TryGetComponent<KsExplosionLookComponent>(out var lookComponent, SEntMan.ComponentFactory), Is.True);
                Assert.That(lookComponent?.Look.Id, Is.EqualTo("Fireball"), "It should go over the rocket it is made from.");
                Assert.That(fireball.TryGetComponent<ExplosiveComponent>(out _, SEntMan.ComponentFactory), Is.True);
            }
        });
    }

    /// <summary>
    ///     Sets off an explosion in open space and waits for its fire.
    /// </summary>
    /// <returns>The visuals it got, and the outermost ring with a fireball.</returns>
    /// <param name="bombPrototype">What sets it off, if anything does.</param>
    private async Task<(ProtoId<KsExplosionVisualsPrototype> Visuals, int OuterRing)> ExplodeAsync(
        EntityUid mapUid,
        float x,
        ProtoId<ExplosionPrototype>? explosion = null,
        EntProtoId? bombPrototype = null)
    {
        await Server.WaitPost(() =>
        {
            var coordinates = new EntityCoordinates(mapUid, x, 0.5f);
            var explosionId = explosion ?? _explosion;
            var explosionSystem = SEntMan.System<ExplosionSystem>();
            if (bombPrototype is { } bomb)
            {
                var bombUid = SEntMan.SpawnEntity(bomb, coordinates);
                explosionSystem.QueueExplosion(bombUid, explosionId, totalIntensity: 60f, slope: 5f,
                    maxTileIntensity: 10f, canCreateVacuum: false, addLog: false);
                // It is usually gone before the explosion happens.
                SEntMan.DeleteEntity(bombUid);
                return;
            }

            var epicenter = SEntMan.System<SharedTransformSystem>().ToMapCoordinates(coordinates);
            explosionSystem.QueueExplosion(epicenter, explosionId, totalIntensity: 60f, slope: 5f,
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
