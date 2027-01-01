#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared._KS14.Particles;
using Content.Shared.Explosion;
using Content.Shared.FixedPoint;
using NUnit.Framework;
using Robust.Shared.ContentPack;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     Which looks each explosion type gets, and how looks that vary on others are put together.
/// </summary>
[TestFixture]
public sealed class KsExplosionVisualsPrototypeTest : GameTest
{
    private static readonly ResPath UpstreamExplosions = new("/Prototypes/explosion.yml");

    /// <summary>
    ///     The upstream types that <c>_KS14/Explosion/Partials/visuals.yml</c> gives looks of their own.
    /// </summary>
    private static readonly Dictionary<ProtoId<ExplosionPrototype>, ProtoId<KsExplosionVisualsPrototype>> PartialVisuals = new()
    {
        ["DemolitionCharge"] = "KsExplosionBreaching",
        ["FireBomb"] = "KsExplosionIncendiary",
        ["PowerSink"] = "KsExplosionElectric",
        ["Radioactive"] = "KsExplosionRadioactive",
        ["Cryo"] = "KsExplosionCryo",
    };

    private readonly ProtoId<KsExplosionVisualsPrototype> _changedVisuals = "KsTestChangedVisuals";
    private readonly ProtoId<KsParticlesPrototype> _kept = "KsTestVisualsKept";
    private readonly ProtoId<KsParticlesPrototype> _replacement = "KsTestVisualsReplacement";

    [TestPrototypes]
    private const string Prototypes = @"
- type: ksParticles
  id: KsTestVisualsKept

- type: ksParticles
  id: KsTestVisualsDropped

- type: ksParticles
  id: KsTestVisualsReplaced

- type: ksParticles
  id: KsTestVisualsReplacement

- type: ksExplosionVisuals
  id: KsTestBaseVisuals
  tiers:
    Small:
    - particles: KsTestVisualsKept
      amount: 3
      material: Debris
    - particles: KsTestVisualsDropped
    - particles: KsTestVisualsReplaced
      amount: 2
      delay: 1
      material: Debris

- type: ksExplosionVisuals
  parent: KsTestBaseVisuals
  id: KsTestChangedVisuals
  stageChanges:
    KsTestVisualsDropped:
      amount: 0
    KsTestVisualsReplaced:
      particles: KsTestVisualsReplacement
      amount: 1.5
      material: None
";

    /// <summary>
    ///     Every upstream type has the looks meant for it, and still does what upstream's file says. The numbers are read
    ///         from that file: a partial that replaced some would otherwise look right here.
    /// </summary>
    [Test]
    public void PartialsChangeOnlyTheLooks()
    {
        var upstream = ReadUpstreamExplosions();
        Assert.That(upstream.Keys, Is.SupersetOf(PartialVisuals.Keys.Select(id => id.Id)), "Upstream no longer has a type a partial is for.");

        foreach (var prototypeManager in new[] { SProtoMan, CProtoMan })
        {
            foreach (var (id, mapping) in upstream)
            {
                var explosion = prototypeManager.Index<ExplosionPrototype>(id);
                using (Assert.EnterMultipleScope())
                {
                    if (PartialVisuals.TryGetValue(id, out var visuals))
                        Assert.That(explosion.KsVisuals, Is.EqualTo(visuals), $"{id} does not have its own looks.");

                    AssertDamageIsUpstreams(explosion, mapping);
                }
            }
        }
    }

    private static void AssertDamageIsUpstreams(ExplosionPrototype explosion, YamlMappingNode upstream)
    {
        var damage = ((YamlMappingNode)upstream["damagePerIntensity"]["types"]).Children
            .ToDictionary(pair => pair.Key.ToString(), pair => FixedPoint2.New(ToFloat(pair.Value)));
        Assert.That(explosion.DamagePerIntensity.DamageDict.ToDictionary(pair => pair.Key.ToString(), pair => pair.Value),
            Is.EquivalentTo(damage), $"{explosion.ID} deals other damage than upstream's.");

        AssertFloats(upstream, "tileBreakChance", explosion._tileBreakChance, explosion.ID);
        AssertFloats(upstream, "tileBreakIntensity", explosion._tileBreakIntensity, explosion.ID);
        AssertFloats(upstream, "tileBreakRerollReduction", [explosion.TileBreakRerollReduction], explosion.ID);
        AssertFloats(upstream, "temperature", [explosion.Temperature ?? float.NaN], explosion.ID);
        AssertFloats(upstream, "fireStacks", [explosion.FireStacks ?? float.NaN], explosion.ID);
    }

    private static void AssertFloats(YamlMappingNode upstream, string field, float[] actual, string id)
    {
        if (!upstream.Children.TryGetValue(new YamlScalarNode(field), out var node))
            return;

        var expected = node is YamlSequenceNode sequence ? sequence.Select(ToFloat).ToArray() : [ToFloat(node)];
        Assert.That(actual, Is.EqualTo(expected), $"{id} has another {field} than upstream's.");
    }

    private static float ToFloat(YamlNode node) => float.Parse(node.ToString(), CultureInfo.InvariantCulture);

    private Dictionary<string, YamlMappingNode> ReadUpstreamExplosions()
    {
        var stream = Server.Resolve<IResourceManager>().ContentFileReadYaml(UpstreamExplosions);
        return ((YamlSequenceNode)stream.Documents[0].RootNode)
            .Cast<YamlMappingNode>()
            .ToDictionary(mapping => mapping["id"].ToString());
    }

    [Test]
    public void StageChangesAreMade()
    {
        var visuals = CProtoMan.Index(_changedVisuals);
        var stages = visuals.GetStages(KsExplosionTier.Small).ToList();

        Assert.That(stages.Select(stage => stage.Particles), Is.EqualTo(new[] { _kept, _replacement }));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(stages[0].Amount, Is.EqualTo(3f));
            Assert.That(stages[0].Material, Is.EqualTo(KsExplosionMaterial.Debris));
            Assert.That(stages[1].Amount, Is.EqualTo(3f), "A change multiplies the stage's own amount.");
            Assert.That(stages[1].Delay.TotalSeconds, Is.EqualTo(1), "What a change doesn't name stays.");
            Assert.That(stages[1].Material, Is.EqualTo(KsExplosionMaterial.None));
            Assert.That(visuals.Tiers[KsExplosionTier.Small][2].Amount, Is.EqualTo(2f), "The prototype itself was changed.");
            Assert.That(visuals.GetStages(KsExplosionTier.Large), Is.EqualTo(stages), "A tier that isn't listed takes the next smaller one's.");
            Assert.That(visuals.GetStages(KsExplosionTier.Tiny), Is.Empty, "There is no smaller tier to take stages from.");
        }
    }

    /// <summary>
    ///     A change for particles that no stage has does nothing, as happens when a parent's are renamed.
    /// </summary>
    [Test]
    public void EveryStageChangeHasAStage()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var visuals in CProtoMan.EnumeratePrototypes<KsExplosionVisualsPrototype>())
            {
                var particles = visuals.Tiers.Values.SelectMany(stages => stages).Select(stage => stage.Particles).ToHashSet();
                Assert.That(visuals.StageChanges.Keys, Is.SubsetOf(particles), $"{visuals.ID} changes stages that it does not have.");
            }
        }
    }
}
