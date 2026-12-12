#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands.Components;
using Content.Shared.Sound;
using Content.Shared.Storage.EntitySystems;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.Sound;

/// <summary>
///     An item's pickup sound plays only when it is taken off the floor, and its drop sound only when it is dropped onto
///         the floor: not for taking it out of a bag, moving it between hands, or putting it in a bag.
/// </summary>
[TestOf(typeof(SharedEmitSoundSystem))]
public sealed class KsEmitSoundPickupDropTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const string PickupPath = "/Audio/Effects/pop.ogg";
    private const string DropPath = "/Audio/Effects/pop_high.ogg";

    private static readonly EntProtoId Backpack = "ClothingBackpack";

    [TestPrototypes]
    private const string Prototypes = @"
- type: entity
  parent: BaseItem
  id: KsTestEmitSoundItem
  components:
  - type: EmitSoundOnPickup
    sound:
      path: /Audio/Effects/pop.ogg
  - type: EmitSoundOnDrop
    sound:
      path: /Audio/Effects/pop_high.ogg
";

    private int Playing(string path)
    {
        var count = 0;
        var query = SEntMan.AllEntityQueryEnumerator<AudioComponent>();
        while (query.MoveNext(out _, out var audio))
        {
            if (audio.FileName == path)
                count++;
        }

        return count;
    }

    /// <summary>
    ///     Runs <paramref name="act"/> and returns how many (pickup, drop) sounds it started.
    /// </summary>
    private async Task<(int Pickup, int Drop)> Count(System.Action act)
    {
        var before = (Pickup: 0, Drop: 0);
        await Server.WaitPost(() => before = (Playing(PickupPath), Playing(DropPath)));
        await Server.WaitPost(act);
        var after = (Pickup: 0, Drop: 0);
        await Server.WaitPost(() => after = (Playing(PickupPath), Playing(DropPath)));
        return (after.Pickup - before.Pickup, after.Drop - before.Drop);
    }

    [Test]
    public async Task TestSoundsOnlyForTheFloor()
    {
        var player = SPlayer;
        var coordinates = SEntMan.GetCoordinates(PlayerCoords);
        EntityUid item = default;
        EntityUid bag = default;
        await Server.WaitPost(() =>
        {
            item = SEntMan.SpawnAtPosition("KsTestEmitSoundItem", coordinates);
            bag = SEntMan.SpawnAtPosition(Backpack, coordinates);
        });
        await RunTicks(2);

        var hands = SEntMan.GetComponent<HandsComponent>(player);
        var storage = SEntMan.System<SharedStorageSystem>();
        string? otherHand = null;
        foreach (var handId in hands.Hands.Keys)
        {
            if (handId != hands.ActiveHandId)
                otherHand = handId;
        }

        Assert.That(otherHand, Is.Not.Null, "The player has no second hand.");

        var floorPickup = await Count(() => Assert.That(HandSys.TryPickup(player, item, hands.ActiveHandId, false, false, false, hands)));
        Assert.That(floorPickup, Is.EqualTo((1, 0)), "Taking an item off the floor did not play its pickup sound once.");

        var handToHand = await Count(() => Assert.That(HandSys.TryPickup(player, item, otherHand, false, false, false, hands)));
        Assert.That(handToHand, Is.EqualTo((0, 0)), "Moving an item between hands played a sound.");

        var intoBag = await Count(() => Assert.That(storage.Insert(bag, item, out _, user: player, playSound: false)));
        Assert.That(intoBag, Is.EqualTo((0, 0)), "Putting an item in a bag played a sound.");

        var outOfBag = await Count(() => Assert.That(HandSys.TryPickup(player, item, hands.ActiveHandId, false, false, false, hands)));
        Assert.That(outOfBag, Is.EqualTo((0, 0)), "Taking an item out of a bag played a sound.");

        var handIntoBag = await Count(() => Assert.That(storage.Insert(bag, item, out _, user: player, playSound: false)));
        Assert.That(handIntoBag, Is.EqualTo((0, 0)), "Putting an item from a hand into a bag played a sound.");

        await Server.WaitPost(() => HandSys.TryPickup(player, item, hands.ActiveHandId, false, false, false, hands));
        var drop = await Count(() => Assert.That(HandSys.TryDrop(player, item)));
        Assert.That(drop, Is.EqualTo((0, 1)), "Dropping an item on the floor did not play its drop sound once.");
    }
}
