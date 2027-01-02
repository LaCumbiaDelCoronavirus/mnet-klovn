using Content.IntegrationTests.Fixtures;
using Content.Shared._KS14.Weapons.Melee;
using Content.Shared.Weapons.Melee;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.HitReaction;

/// <summary>
///     Upstream's special weapons get <see cref="KsMeleeHitEffectsComponent"/> from a partial prototype.
/// </summary>
[TestOf(typeof(KsMeleeHitEffectsComponent))]
public sealed class KsMeleeHitEffectsPartialTest : GameTest
{
    private static readonly EntProtoId Mjollnir = "Mjollnir";
    private static readonly EntProtoId SingularityHammer = "SingularityHammer";

    [Test]
    public async Task SpecialWeaponsKeepUpstreamDataAndGainHitEffects()
    {
        await Pair.Server.WaitAssertion(() =>
        {
            var prototypeManager = Pair.Server.ResolveDependency<IPrototypeManager>();
            var componentFactory = Pair.Server.ResolveDependency<IComponentFactory>();

            Assert.Multiple(() =>
            {
                foreach (var id in new[] { Mjollnir, SingularityHammer })
                {
                    var prototype = prototypeManager.Index(id);
                    Assert.That(prototype.TryGetComponent<KsMeleeHitEffectsComponent>(out _, componentFactory), Is.True, $"{id} should have the hit effects");
                    Assert.That(prototype.TryGetComponent<MeleeWeaponComponent>(out _, componentFactory), Is.True, $"{id} should keep upstream's components");
                }
            });
        });
    }
}
