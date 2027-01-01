#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._KS14.Weapons.GunEffects;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._KS14.Weapons;

/// <summary>
///     The gun kicking back in the hand of whoever fires it.
/// </summary>
[TestOf(typeof(KsHeldGunKickSystem))]
public sealed class KsHeldGunKickTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman"; // hands that show what they hold

    private const string TestGun = "KsHeldGunKickTestGun";
    private static readonly Vector2 RestingOffset = new(0.25f, 0f);

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {TestGun}
  components:
  - type: Sprite
    sprite: Objects/Weapons/Guns/Pistols/viper.rsi
    state: icon
  - type: Item
    inhandVisuals:
      left:
      - state: inhand-left
        offset: 0.25, 0
      right:
      - state: inhand-right
        offset: 0.25, 0
  - type: Gun
";

    [Test]
    public async Task AGunGoesBackAlongTheShotAndReturns()
    {
        var gunUid = await HoldGun();

        await Client.WaitPost(() => CEntMan.System<KsHeldGunKickSystem>().Kick(gunUid, Angle.Zero));
        await RunTicks(1);

        await Client.WaitAssertion(() =>
        {
            var offset = GetLayer().Offset - RestingOffset;
            Assert.That(offset.X, Is.LessThan(-0.01f), "a shot to the right should throw the gun left");
            Assert.That(offset.Y, Is.Zero.Within(0.001f));
        });

        // Fired again before it is back: where it rests must not be taken from where it is
        await Client.WaitPost(() => CEntMan.System<KsHeldGunKickSystem>().Kick(gunUid, Angle.Zero));
        await RunTicks(CTiming.TickRate);

        await Client.WaitAssertion(() =>
        {
            Assert.That(CEntMan.HasComponent<KsHeldGunKickComponent>(gunUid), Is.False, "the kick should be over");
            Assert.That(GetLayer().Offset, Is.EqualTo(RestingOffset));
        });
    }

    /// <summary>
    ///     A gun's layers are made anew when its look changes, as when it runs dry, and the new ones start at rest.
    /// </summary>
    [Test]
    public async Task AGunThatChangesItsLookMidKickComesToRestInPlace()
    {
        var gunUid = await HoldGun();

        await Client.WaitPost(() => CEntMan.System<KsHeldGunKickSystem>().Kick(gunUid, Angle.Zero));
        await RunTicks(1);

        var moved = new Vector2(0f, 0.5f);
        await Client.WaitPost(() =>
        {
            CEntMan.System<SpriteSystem>().LayerSetOffset(GetLayer(), moved);
            CEntMan.EventBus.RaiseLocalEvent(gunUid, new HeldVisualsUpdatedEvent(CPlayer, GetLayerKeys()));
        });
        await RunTicks(CTiming.TickRate);

        await Client.WaitAssertion(() => Assert.That(GetLayer().Offset, Is.EqualTo(moved)));
    }

    /// <summary>
    ///     Puts the gun in the player's hand, and gives the client's copy of it.
    /// </summary>
    private async Task<EntityUid> HoldGun()
    {
        var gunNetEntity = await PlaceInHands(TestGun);
        await RunTicks(5); // for the client to hear of it
        return ToClient(gunNetEntity);
    }

    /// <summary>
    ///     The layer that shows the gun on the player.
    /// </summary>
    private SpriteComponent.Layer GetLayer()
    {
        Assert.That(CEntMan.System<SpriteSystem>().TryGetLayer(CPlayer, GetLayerKeys().First(), out var layer, true), "the gun should show in the hand");
        return layer!;
    }

    private HashSet<string> GetLayerKeys()
    {
        var revealedLayers = CEntMan.GetComponent<HandsComponent>(CPlayer).RevealedLayers;
        return revealedLayers.Values.Single(layers => layers.Count > 0);
    }
}
