#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.Fluids.EntitySystems;
using Content.Server._KS14.Chemistry.TileReactions;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Tag;
using Content.Shared.Weapons.Ranged.Components;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Chemistry;

/// <summary>
///     Space cleaner dissolves the loose trash on the tile it lands on (<see cref="KsDissolveTrashTileReaction"/>,
///         added to the reagent by <c>Partials/cleaning.yml</c>), and a fired cartridge counts as trash.
/// </summary>
public sealed class KsDissolveTrashTest : GameTest
{
    private static readonly ProtoId<ReagentPrototype> SpaceCleaner = "SpaceCleaner";
    private static readonly ProtoId<ReagentPrototype> Water = "Water";
    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";
    private static readonly EntProtoId Pistol = "WeaponPistolMk58";
    private static readonly EntProtoId Cartridge = "CartridgePistol";

    private readonly ProtoId<ReactiveGroupPrototype> _stainGroup = "KsStainCleaning";
    private readonly EntProtoId _trash = "KsDissolveTrashTestTrash";
    private readonly EntProtoId _item = "KsDissolveTrashTestItem";
    private readonly EntProtoId _anchoredTrash = "KsDissolveTrashTestAnchoredTrash";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  id: KsDissolveTrashTestTrash
  components:
  - type: Item
  - type: Tag
    tags: [ Trash ]

- type: entity
  id: KsDissolveTrashTestItem
  components:
  - type: Item

- type: entity
  id: KsDissolveTrashTestAnchoredTrash
  parent: KsDissolveTrashTestTrash
  components:
  - type: Physics
    bodyType: Static
";

    private FixedPoint2 Cost(IPrototypeManager protoMan)
    {
        foreach (var reaction in protoMan.Index(SpaceCleaner).TileReactions)
        {
            if (reaction is KsDissolveTrashTileReaction dissolve)
                return dissolve.DissolveCost;
        }

        Assert.Fail("space cleaner has no trash dissolving tile reaction");
        return FixedPoint2.Zero;
    }

    [Test]
    public async Task SpaceCleanerDissolvesLooseTrashOnlyAndStopsWhenItRunsOut()
    {
        var testMap = await Pair.CreateTestMap();
        var trash = new List<EntityUid>();
        var item = EntityUid.Invalid;
        var anchored = EntityUid.Invalid;
        var cost = FixedPoint2.Zero;
        var used = FixedPoint2.Zero;

        await Server.WaitPost(() =>
        {
            cost = Cost(SProtoMan);
            for (var i = 0; i < 3; i++)
                trash.Add(SEntMan.SpawnEntity(_trash, testMap.GridCoords));
            item = SEntMan.SpawnEntity(_item, testMap.GridCoords);
            anchored = SEntMan.SpawnEntity(_anchoredTrash, testMap.GridCoords);
            SEntMan.System<SharedTransformSystem>().AnchorEntity(anchored);

            // enough for two of the three
            used = SProtoMan.Index(SpaceCleaner).ReactionTile(testMap.Tile, cost * 2 + cost / 2, SEntMan, null);
            Assert.That(SEntMan.System<SharedTransformSystem>().GetMapCoordinates(item).MapId, Is.EqualTo(testMap.MapId));
        });
        await Pair.RunTicksSync(2); // queued deletion

        await Server.WaitAssertion(() =>
        {
            var gone = trash.Count(uid => !SEntMan.EntityExists(uid));
            Assert.That(gone, Is.EqualTo(2), "the cleaner did not dissolve exactly what it could pay for");
            Assert.That(used, Is.EqualTo(cost * 2), "the reaction did not spend what it dissolved");
            Assert.That(SEntMan.EntityExists(item), "a non-trash item was dissolved");
            Assert.That(SEntMan.EntityExists(anchored), "anchored trash was dissolved");
        });
    }

    [Test]
    public async Task OtherReagentsLeaveTrashAlone()
    {
        var testMap = await Pair.CreateTestMap();
        var uid = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            uid = SEntMan.SpawnEntity(_trash, testMap.GridCoords);
            SProtoMan.Index(Water).ReactionTile(testMap.Tile, FixedPoint2.New(50), SEntMan, null);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(uid), "water dissolved trash"));
    }

    [Test]
    public async Task PouredSpaceCleanerDissolvesTrash()
    {
        var testMap = await Pair.CreateTestMap();
        var uid = EntityUid.Invalid;
        await Server.WaitPost(() =>
        {
            uid = SEntMan.SpawnEntity(_trash, testMap.GridCoords);
            SEntMan.System<PuddleSystem>().TrySpillAt(testMap.Tile,
                new Solution(SpaceCleaner.Id, FixedPoint2.New(20)), out _, sound: false);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(uid), Is.False, "poured space cleaner left the trash"));
    }

    [Test]
    public async Task FiredCasingsAreTrash()
    {
        var testMap = await Pair.CreateTestMap();
        var spent = 0;
        await Server.WaitPost(() =>
        {
            var gun = SEntMan.SpawnEntity(Pistol, testMap.GridCoords);
            var cartridge = SEntMan.SpawnEntity(Cartridge, testMap.GridCoords);
            var coordinates = new EntityCoordinates(testMap.Grid.Owner, 0.5f, 0.5f);
            SEntMan.System<SharedGunSystem>().Shoot((gun, SEntMan.GetComponent<GunComponent>(gun)), cartridge, coordinates,
                new EntityCoordinates(testMap.Grid.Owner, 5.5f, 0.5f), out _);
        });
        await Pair.RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            var tags = SEntMan.System<TagSystem>();
            var query = SEntMan.AllEntityQueryEnumerator<CartridgeAmmoComponent>();
            while (query.MoveNext(out var uid, out var cartridge))
            {
                if (!cartridge.Spent)
                    continue;

                spent++;
                Assert.That(tags.HasTag(uid, TrashTag), "a fired casing is not trash");
            }

            Assert.That(spent, Is.GreaterThan(0), "no spent casing to check");
        });
    }

    [Test]
    public async Task SpaceCleanerPartialKeepsUpstreamAndForkData()
    {
        await Server.WaitAssertion(() =>
        {
            var reagent = SProtoMan.Index(SpaceCleaner);
            Cost(SProtoMan);
            Assert.That(reagent.TileReactions.Count, Is.GreaterThan(1), "upstream's tile reactions were lost");
            Assert.That(reagent.ReactiveEffects, Does.ContainKey(_stainGroup), "the other fork partial was lost");
        });
    }
}
