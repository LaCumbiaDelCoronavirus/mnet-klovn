#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.Shared.Doors.Components;
using Content.Shared.Doors.Systems;
using Content.Shared.Power;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Doors;

/// <summary>
///     A large door shuts over vermin and gibs them; an ordinary airlock waits for them, and for people, as ever.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedDoorSystem))]
public sealed class KsDoorVerminTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly EntProtoId Mouse = "MobMouse";
    private static readonly EntProtoId Human = "MobHuman";

    [TestCase("BlastDoorOpen", "MobMouse", true)]
    [TestCase("ShuttersNormalOpen", "MobMouse", true)]
    [TestCase("HighSecDoor", "MobMouse", true)]
    [TestCase("Airlock", "MobMouse", false)]
    [TestCase("BlastDoorOpen", "MobHuman", false)]
    public async Task LargeDoorsCloseOnVermin(string doorId, string occupantId, bool closes)
    {
        var server = Pair.Server;
        var testMap = await Pair.CreateTestMap();
        var entMan = server.EntMan;
        var doorSystem = entMan.System<SharedDoorSystem>();

        EntityUid doorUid = default;
        EntityUid occupantUid = default;

        await server.WaitPost(() =>
        {
            doorUid = entMan.SpawnAtPosition(doorId, testMap.GridCoords);
            // An unpowered airlock does not shut at all, which would make the control pass for the wrong reason.
            if (entMan.HasComponent<AirlockComponent>(doorUid))
            {
                var powered = new PowerChangedEvent(true, 0f);
                entMan.EventBus.RaiseLocalEvent(doorUid, ref powered);
            }

            if (entMan.GetComponent<DoorComponent>(doorUid).State != DoorState.Open)
                doorSystem.StartOpening(doorUid);
        });
        await Pair.RunTicksSync(120);

        await server.WaitPost(() =>
            occupantUid = entMan.SpawnAtPosition(occupantId, entMan.GetComponent<TransformComponent>(doorUid).Coordinates));
        await Pair.RunTicksSync(5);

        await server.WaitPost(() =>
        {
            Assert.That(entMan.GetComponent<DoorComponent>(doorUid).State, Is.EqualTo(DoorState.Open), "The test door did not start open.");
            doorSystem.TryClose(doorUid);
        });
        await Pair.RunTicksSync(120);

        await server.WaitAssertion(() =>
        {
            var door = entMan.GetComponent<DoorComponent>(doorUid);
            if (closes)
            {
                Assert.That(entMan.EntityExists(occupantUid), Is.False, $"{doorId} did not gib the {occupantId} in its way (door {door.State}).");
                Assert.That(door.State, Is.Not.EqualTo(DoorState.Open), $"{doorId} stayed open on the {occupantId}.");
            }
            else
            {
                Assert.That(entMan.EntityExists(occupantUid), Is.True, $"{doorId} gibbed the {occupantId} in its way.");
                Assert.That(door.State, Is.EqualTo(DoorState.Open), $"{doorId} shut on the {occupantId} in its way.");
            }
        });
    }
}
