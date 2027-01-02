#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._KS14.BloodSpray;
using Content.Shared._KS14.BloodSpray;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.OverlayStains;
using Content.Shared._KS14.Particles;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Body.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Decals;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._KS14.BloodSpray;

/// <summary>
///     The marks of blood hits leave on the floor: their shape by what dealt the hit, one pattern to a blast, drying on
///         each client by itself, and only so many of them, the oldest fading away.
/// </summary>
[TestFixture]
[TestOf(typeof(KsSharedBloodMarksSystem))]
public sealed class KsBloodMarksTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    private static readonly ProtoId<DamageTypePrototype> Piercing = "Piercing";
    private static readonly ProtoId<DamageTypePrototype> Slash = "Slash";
    private static readonly ProtoId<DamageTypePrototype> Blunt = "Blunt";
    private static readonly ProtoId<DecalPrototype> MarkDecal = "KsBloodDrop0";

    private readonly EntProtoId _mob = "KsBloodMarksTestMob";
    private readonly EntProtoId _wall = "KsBloodMarksTestWall";
    private readonly EntProtoId _solidWall = "KsBloodMarksTestSolidWall";

    private static readonly Vector2 Middle = new(8f, 8f);
    private const int Rounds = 200;

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: KsBloodMarksTestMob
  components:
  - type: SolutionContainerManager
  - type: Bloodstream
    bloodlossDamage:
      types:
        Bloodloss: 1
    bloodlossHealDamage:
      types:
        Bloodloss: -1

- type: entity
  id: KsBloodMarksTestWall
  components:
  - type: Stainable

- type: entity
  parent: KsBloodMarksTestWall
  id: KsBloodMarksTestSolidWall
  components:
  - type: Physics
    bodyType: Static
  - type: Fixtures
    fixtures:
      fix1:
        shape:
          !type:PhysShapeAabb
          bounds: ""-0.5,-0.5,0.5,0.5""
        layer:
        - WallLayer
        mask:
        - FullTileMask
";

    private DamageSpecifier Damage(ProtoId<DamageTypePrototype> type, float amount) => new(SProtoMan.Index(type), amount);

    private async Task<(EntityUid GridUid, EntityUid MobUid)> SpawnMobOnFloor()
    {
        var testMap = await Pair.CreateTestMap();
        var mobUid = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            for (var x = 0; x < 16; x++)
            {
                for (var y = 0; y < 16; y++)
                    SEntMan.System<SharedMapSystem>().SetTile(testMap.Grid, new Vector2i(x, y), testMap.Tile.Tile);
            }

            mobUid = SEntMan.SpawnEntity(_mob, new EntityCoordinates(testMap.Grid, Middle));
        });
        await RunTicksSync(5);
        return (testMap.Grid, mobUid);
    }

    private static List<Decal> Marks(IEntityManager entityManager)
    {
        var marks = new List<Decal>();
        var query = entityManager.AllEntityQueryEnumerator<DecalChunkComponent>();
        while (query.MoveNext(out var chunkComponent))
            marks.AddRange(chunkComponent.Decals.Values.Where(decal => decal.KsDrying != null));

        return marks;
    }

    private static Vector2 FromMob(Decal mark) => mark.Coordinates + Vector2.One / 2 - Middle;

    private static List<List<KsBloodDrop>> LayoutMany(KsBloodPatternShape shape, float strength)
    {
        var patterns = new List<List<KsBloodDrop>>();
        for (var seed = 0; seed < Rounds; seed++)
        {
            var drops = new List<KsBloodDrop>();
            KsBloodPatterns.Layout(drops, shape, new System.Random(seed), strength, reach: 1.5f, share: 1f);
            patterns.Add(drops);
        }

        return patterns;
    }

    [Test]
    public async Task ShapeFollowsWhatDealtTheHit()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                Assert.That(KsBloodPatterns.GetShape(Damage(Piercing, 10f) + Damage(Blunt, 3f)), Is.EqualTo(KsBloodPatternShape.Fan));
                Assert.That(KsBloodPatterns.GetShape(Damage(Slash, 10f) + Damage(Blunt, 3f)), Is.EqualTo(KsBloodPatternShape.Arc));
                Assert.That(KsBloodPatterns.GetShape(Damage(Blunt, 10f) + Damage(Piercing, 3f)), Is.EqualTo(KsBloodPatternShape.Blot));
            });
        });

        var fans = LayoutMany(KsBloodPatternShape.Fan, strength: 0.8f);
        var arcs = LayoutMany(KsBloodPatternShape.Arc, strength: 0.8f);
        var blots = LayoutMany(KsBloodPatternShape.Blot, strength: 1f);
        var lightFans = LayoutMany(KsBloodPatternShape.Fan, strength: 0.1f);

        double Spread(List<List<KsBloodDrop>> patterns) => patterns.SelectMany(drops => drops).Average(drop => Math.Abs(drop.Position.ToAngle().Degrees));

        Assert.Multiple(() =>
        {
            Assert.That(fans.SelectMany(drops => drops).All(drop => drop.Position.X > 0.2f), "a fan's drops are all behind the victim");
            Assert.That(Spread(fans), Is.LessThan(Spread(arcs) / 2), "a fan is narrow beside an arc");
            Assert.That(blots.SelectMany(drops => drops).All(drop => drop.Position.Length() < 0.7f), "a blot is under the victim");
            Assert.That(blots.All(drops => drops.Count > 0), "the hardest blunt hit always leaves one");
            Assert.That(fans.Select(drops => drops.Count).Distinct().Count(), Is.GreaterThan(3), "hits alike leave different numbers of drops");
            Assert.That(lightFans.Count(drops => drops.Count <= 2), Is.GreaterThan(Rounds / 2), "a light hit mostly leaves a drop or two");
            Assert.That(lightFans.All(drops => drops.Count > 0), "but never none");
        });
    }

    /// <summary>
    ///     The pellets of one blast leave about one pattern between them, not one each on top of each other.
    /// </summary>
    [Test]
    public async Task ABlastSharesOnePattern()
    {
        const int pellets = 8;
        const int blasts = 20;
        var (_, mobUid) = await SpawnMobOnFloor();

        await Server.WaitAssertion(() =>
        {
            var bloodSpraySystem = SEntMan.System<BloodSpraySystem>();
            var mobEntity = (mobUid, SEntMan.GetComponent<BloodstreamComponent>(mobUid));
            int CountAdded(Func<int, int> getOrdinal)
            {
                var before = Marks(SEntMan).Count;
                for (var shot = 0; shot < blasts * pellets; shot++)
                {
                    using (bloodSpraySystem.BeginHit(seed: shot, kept: false, shotOrdinal: getOrdinal(shot)))
                        bloodSpraySystem.HandleBleedEffects(mobEntity, 10f, Vector2.UnitX);
                }

                return Marks(SEntMan).Count - before;
            }

            var alone = CountAdded(_ => 0);
            var together = CountAdded(shot => shot % pellets);
            Assert.That(alone, Is.GreaterThanOrEqualTo(blasts * pellets), "precondition: a shot of its own always leaves blood");
            Assert.That(together, Is.InRange(blasts, alone / 2));
        });
    }

    /// <summary>
    ///     A blunt hit too light to spray blood can still leave a blot, and nothing else does.
    /// </summary>
    [Test]
    public async Task BluntHitLeavesABlotWithoutASpray()
    {
        var (gridUid, mobUid) = await SpawnMobOnFloor();
        await Server.WaitAssertion(() =>
        {
            var bloodSpraySystem = SEntMan.System<BloodSpraySystem>();
            var attackerUid = SEntMan.SpawnEntity(null, new EntityCoordinates(gridUid, Middle - Vector2.UnitX));

            bloodSpraySystem.HandleHit(mobUid, Damage(Piercing, 1000f), bloodloss: 1f, attackerUid);
            Assert.That(Marks(SEntMan), Is.Empty, "a hit that bled next to nothing left blood");

            bloodSpraySystem.HandleHit(mobUid, Damage(Blunt, 1000f), bloodloss: 1f, attackerUid);
            var marks = Marks(SEntMan);
            Assert.That(marks, Is.Not.Empty, "a heavy blunt hit left no blot");
            Assert.That(marks.All(mark => FromMob(mark).Length() < 0.7f), "the blot is not under the victim");
            Assert.That(SEntMan.EntityQuery<KsParticlesComponent>(includePaused: true), Is.Empty, "a blot sprayed");
        });
    }

    /// <summary>
    ///     A round that stays in its victim leaves a little blood on the shooter's side and nothing past the victim. One that
    ///         goes through leaves it all past the victim, as a hit that isn't a round's does.
    /// </summary>
    [Test]
    public async Task OnlyARoundThatGoesThroughMarksBeyondTheVictim([Values] KsRoundOutcome outcome, [Values] bool blunt)
    {
        var (gridUid, mobUid) = await SpawnMobOnFloor();
        await Server.WaitAssertion(() =>
        {
            var bloodSpraySystem = SEntMan.System<BloodSpraySystem>();
            var attackerUid = SEntMan.SpawnEntity(null, new EntityCoordinates(gridUid, Middle - Vector2.UnitX * 3f));
            for (var shot = 0; shot < 30; shot++)
            {
                using (bloodSpraySystem.BeginHit(seed: shot, kept: false, shotOrdinal: 0, outcome))
                    bloodSpraySystem.HandleHit(mobUid, Damage(blunt ? Blunt : Piercing, 30f), bloodloss: 30f, attackerUid);
            }

            var marks = Marks(SEntMan).Select(FromMob).ToList();
            Assert.That(marks, Is.Not.Empty);
            if (blunt)
                Assert.That(marks.All(mark => mark.Length() < 0.7f), "a blunt round's blot is not under the victim");
            else if (outcome == KsRoundOutcome.Embedded)
                Assert.That(marks.All(mark => mark.X < 0f && mark.Length() < 1f), "a round that stayed in left more than a little blood on the shooter's side");
            else
                Assert.That(marks.All(mark => mark.X > 0f), "the spray out of the far side left blood on the shooter's side");
        });
    }

    /// <summary>
    ///     A wall close behind the victim is stained by a round that goes through, and by none that stays in, nor is one
    ///         close behind the shooter.
    /// </summary>
    [Test]
    public async Task OnlyARoundThatGoesThroughStainsTheWall([Values] KsRoundOutcome outcome)
    {
        var (gridUid, mobUid) = await SpawnMobOnFloor();
        await Server.WaitAssertion(() =>
        {
            foreach (var side in new[] { -1f, 1f })
                SEntMan.SpawnEntity(_solidWall, new EntityCoordinates(gridUid, Middle + new Vector2(side, 0f)));
        });
        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            var bloodSpraySystem = SEntMan.System<BloodSpraySystem>();
            var mobEntity = (mobUid, SEntMan.GetComponent<BloodstreamComponent>(mobUid));
            for (var shot = 0; shot < 5; shot++)
            {
                using (bloodSpraySystem.BeginHit(seed: shot, kept: false, shotOrdinal: 0, outcome))
                    bloodSpraySystem.HandleBleedEffects(mobEntity, 30f, Vector2.UnitX);
            }

            Assert.That(SEntMan.EntityQuery<StainedComponent>(includePaused: true).Any(stained => stained.Stains.Count > 0), Is.EqualTo(outcome != KsRoundOutcome.Embedded));
        });
    }

    /// <summary>
    ///     The server sends when blood was spilled, once. The client works out how it looks from that, whenever it is told.
    /// </summary>
    [Test]
    public async Task BloodDriesWithoutBeingSentAgain()
    {
        var (gridUid, _) = await SpawnMobOnFloor();
        var bloodColor = new Color(0.1f, 0.5f, 0.2f, 0.7f);
        var spilledAt = TimeSpan.Zero;
        await Server.WaitPost(() =>
        {
            spilledAt = Server.ResolveDependency<IGameTiming>().CurTime;
            SEntMan.System<KsSharedBloodMarksSystem>().AddMark(MarkDecal, new EntityCoordinates(gridUid, Middle), bloodColor, Angle.Zero);
        });
        await RunTicksSync(5);

        GameTick ModifiedTick() => SEntMan.EntityQuery<DecalChunkComponent>(includePaused: true).Single().LastModifiedTick;
        var sentTick = ModifiedTick();
        await RunTicksSync(60);

        await Client.WaitAssertion(() =>
        {
            var mark = Marks(CEntMan).Single();
            var decalSystem = CEntMan.System<Content.Client.Decals.DecalSystem>();
            Assert.Multiple(() =>
            {
                Assert.That(mark.KsDrying!.Value.SpilledAt, Is.EqualTo(spilledAt), "the client knows when it was spilled");
                Assert.That(mark.Cleanable, "blood can be cleaned up");
                Assert.That(ModifiedTick(), Is.EqualTo(sentTick), "the server sent the mark again as it dried");
            });

            var drying = mark.KsDrying!.Value;
            var fresh = drying.GetColor(bloodColor, spilledAt);
            var halfDry = drying.GetColor(bloodColor, spilledAt + KsBloodDrying.DryTime / 2);
            var dry = drying.GetColor(bloodColor, spilledAt + KsBloodDrying.DryTime);
            Assert.Multiple(() =>
            {
                Assert.That(halfDry.G, Is.InRange(dry.G, fresh.G).And.Not.EqualTo(fresh.G));
                Assert.That(fresh.G, Is.LessThan(bloodColor.G), "blood starts as dark as a puddle of it looks");
                Assert.That(dry.G, Is.LessThan(fresh.G * 0.7f));
                Assert.That(dry.G, Is.GreaterThan(dry.R).And.GreaterThan(dry.B), "green blood dries green");
                Assert.That(new[] { fresh.A, halfDry.A, dry.A }, Is.All.EqualTo(bloodColor.A));
                Assert.That(decalSystem.KsGetDrawnColor(mark, dries: true)!.Value.G, Is.LessThan(fresh.G), "what is drawn has begun to dry");
                Assert.That(decalSystem.KsGetDrawnColor(new Decal(default, MarkDecal, bloodColor, default, 0, true), dries: true), Is.EqualTo(dry), "blood off a saved map is dry");
                Assert.That(decalSystem.KsGetDrawnColor(mark, dries: false), Is.EqualTo(bloodColor));
            });
        });
    }

    /// <summary>
    ///     Past the most marks a chunk keeps the oldest fade away, and are then gone.
    /// </summary>
    [Test]
    public async Task OldestMarksFadePastTheCap()
    {
        const int max = 4;
        const int extra = 2;
        await OverrideCVar(Side.Server, KsCCVars.BloodMarksMax, max);
        var (gridUid, _) = await SpawnMobOnFloor();

        var spillTimes = new List<TimeSpan>();
        for (var i = 0; i < max + extra; i++)
        {
            await Server.WaitPost(() =>
            {
                spillTimes.Add(Server.ResolveDependency<IGameTiming>().CurTime);
                SEntMan.System<KsSharedBloodMarksSystem>().AddMark(MarkDecal, new EntityCoordinates(gridUid, Middle), Color.Red, Angle.Zero);
            });
            await RunTicksSync(2);
        }

        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var marks = Marks(CEntMan);
            Assert.That(marks, Has.Count.EqualTo(max + extra), "a mark past the cap went at once");
            Assert.That(marks.Where(mark => mark.KsDrying!.Value.IsFading).Select(mark => mark.KsDrying!.Value.SpilledAt), Is.EquivalentTo(spillTimes.Take(extra)), "it is the oldest that fade");

            var fading = marks.First(mark => mark.KsDrying!.Value.IsFading).KsDrying!.Value;
            Assert.That(fading.GetColor(Color.Red, fading.GoneAt!.Value - KsBloodDrying.FadeTime / 2).A, Is.EqualTo(0.5f).Within(0.01f));
        });

        await RunTicksSync((int)((KsBloodDrying.FadeTime.TotalSeconds + 1) * Server.ResolveDependency<IGameTiming>().TickRate));
        await Server.WaitAssertion(() =>
        {
            Assert.That(Marks(SEntMan).Select(mark => mark.KsDrying!.Value.SpilledAt), Is.EquivalentTo(spillTimes.Skip(extra)), "the faded marks are gone, and only those");
            Assert.That(SEntMan.EntityQuery<KsFadingBloodMarksComponent>(includePaused: true), Is.Empty, "nothing is waited for any more");
        });
    }

    /// <summary>
    ///     A wall's oldest blood fades away to make room too, rather than vanishing. What isn't blood just goes.
    /// </summary>
    [Test]
    public async Task OldestWallStainFades()
    {
        var testMap = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var stainSystem = SEntMan.System<StainSystem>();
            var now = Server.ResolveDependency<IGameTiming>().CurTime;
            var bloodyUid = SEntMan.SpawnEntity(_wall, testMap.GridCoords);
            var paintedUid = SEntMan.SpawnEntity(_wall, testMap.GridCoords);
            for (var i = 0; i <= StainSystem.MaxStains; i++)
            {
                stainSystem.ApplyOffsetStain(bloodyUid, Vector2.UnitX, Color.Red, rotationScale: i, drying: new KsBloodDrying(now));
                stainSystem.ApplyOffsetStain(paintedUid, Vector2.UnitX, Color.Red, rotationScale: i);
            }

            var bloodStains = SEntMan.GetComponent<StainedComponent>(bloodyUid).Stains;
            Assert.That(bloodStains, Has.Count.EqualTo(StainSystem.MaxStains + 1));
            Assert.That(bloodStains.Where(stain => stain.Drying!.Value.IsFading).Select(stain => stain.Rotation), Is.EqualTo(new[] { 0f }));
            Assert.That(SEntMan.GetComponent<StainedComponent>(paintedUid).Stains.Select(stain => stain.Rotation), Is.EqualTo(Enumerable.Range(1, StainSystem.MaxStains).Select(i => (float)i)));

            // Once it has faded away, the next stain clears it out.
            bloodStains[0].Drying = bloodStains[0].Drying!.Value with { GoneAt = now };
            stainSystem.ApplyOffsetStain(bloodyUid, Vector2.UnitX, Color.Red, rotationScale: 100f, drying: new KsBloodDrying(now));
            Assert.That(bloodStains.Any(stain => stain.Rotation == 0f), Is.False, "the faded stain is still there");
        });
    }
}
