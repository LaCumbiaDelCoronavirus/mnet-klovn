#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Damage.Prototypes;
using Content.Shared.Projectiles;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Impacts;

/// <summary>
///     Which ammunition looks as if it goes through people: <c>Weapons/Guns/Partials/exiting_rounds.yml</c>, merged into
///         upstream's rounds, where a partial that stopped applying looks exactly like a round that stays in.
/// </summary>
[TestOf(typeof(KsExitsBodiesComponent))]
public sealed class KsExitingRoundsTest : GameTest
{
    private static readonly EntProtoId[] Exiting =
    [
        "BulletRifle",
        "BulletLightRifle",
        "BulletCaselessRifle",
        "BulletHeavyRifle",
        "BulletMinigun", // by inheritance
        "BulletAntiMateriel",
        "BulletMagnum",
        "BulletMagnumUranium",
        "KsBullet50AE",
        "PelletShotgunSlug",
    ];

    private static readonly EntProtoId[] Embedding = ["BulletPistol", "PelletShotgun", "PelletClusterLethal"];

    private static readonly ProtoId<DamageTypePrototype> Piercing = "Piercing";

    [Test]
    public async Task AmmunitionIsSplit()
    {
        await Pair.Server.WaitAssertion(() =>
        {
            bool Exits(EntityPrototype prototype) => prototype.TryComp<KsExitsBodiesComponent>(out _, SEntMan.ComponentFactory);

            Assert.Multiple(() =>
            {
                Assert.That(Exiting.Where(id => !Exits(SProtoMan.Index(id))), Is.Empty, "rounds that should look like they go through people do not");
                Assert.That(Embedding.Where(id => Exits(SProtoMan.Index(id))), Is.Empty, "rounds that should look like they stay in people do not");

                // Practice, rubber and the like; and one a partial left with nothing of upstream's.
                var harmless = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                    .Where(Exits)
                    .Where(prototype => !prototype.TryComp<ProjectileComponent>(out var projectileComponent, SEntMan.ComponentFactory) ||
                                        !projectileComponent.Damage.DamageDict.TryGetValue(Piercing, out var piercing) || piercing <= 0)
                    .Select(prototype => prototype.ID);
                Assert.That(harmless, Is.Empty, "rounds that pierce nothing look like they go through people");
            });
        });
    }
}
