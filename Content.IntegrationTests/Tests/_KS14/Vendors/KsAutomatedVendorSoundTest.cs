#nullable enable
using System.Collections.Generic;
using Content.IntegrationTests.Fixtures;
using Content.Shared._RMC14.Vendors;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._KS14.Vendors;

/// <summary>
///     Buying from a scenario vendor makes a sound, and so does stowing what it vended in the buyer's bag.
/// </summary>
[TestFixture]
[TestOf(typeof(SharedCMAutomatedVendorSystem))]
public sealed class KsAutomatedVendorSoundTest : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = false, Dirty = true };

    private static readonly EntProtoId Human = "MobHuman";
    private static readonly EntProtoId ScenarioVendor = "ColMarTechScenarioNanoplantNt";
    private static readonly EntProtoId ScenarioBase = "ColMarTechScenarioBase";

    /// <summary>
    ///     Every scenario vendor has a vend sound.
    /// </summary>
    [Test]
    public async Task EveryScenarioVendorHasASound()
    {
        var protoMan = Pair.Server.ProtoMan;
        var checkedCount = 0;
        foreach (var proto in protoMan.EnumeratePrototypes<EntityPrototype>())
        {
            if (proto.Abstract || !IsDescendantOf(protoMan, proto, ScenarioBase) ||
                !proto.TryGetComponent<CMAutomatedVendorComponent>(out var vendor, Pair.Server.EntMan.ComponentFactory))
                continue;

            checkedCount++;
            Assert.That(vendor.Sound, Is.Not.Null, $"{proto.ID} has no vend sound.");
        }

        Assert.That(checkedCount, Is.GreaterThan(0), "No scenario vendor was found, so this proves nothing.");
    }

    private static bool IsDescendantOf(IPrototypeManager protoMan, EntityPrototype proto, EntProtoId ancestor)
    {
        if (proto.ID == ancestor.Id)
            return true;

        if (proto.Parents == null)
            return false;

        foreach (var parent in proto.Parents)
        {
            if (protoMan.TryIndex<EntityPrototype>(parent, out var parentProto) && IsDescendantOf(protoMan, parentProto, ancestor))
                return true;
        }

        return false;
    }

    /// <summary>
    ///     A purchase starts a vend sound, and a kit stowed into the bag it comes with starts a rustle.
    /// </summary>
    [Test]
    public async Task PurchasePlaysVendAndStowSounds()
    {
        var server = Pair.Server;
        var testMap = await Pair.CreateTestMap();
        var entMan = server.EntMan;

        EntityUid humanUid = default;
        EntityUid vendorUid = default;

        await server.WaitPost(() =>
        {
            humanUid = entMan.SpawnAtPosition(Human, testMap.GridCoords);
            vendorUid = entMan.SpawnAtPosition(ScenarioVendor, testMap.GridCoords);
        });
        await Pair.RunTicksSync(2);

        var files = new HashSet<string>();
        void Note()
        {
            var query = entMan.AllEntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out _, out var audio))
                files.Add(audio.FileName);
        }

        await server.WaitPost(() =>
        {
            entMan.EventBus.RaiseLocalEvent(vendorUid, new CMVendorVendBuiMsg(0, 0, new List<int>())
            {
                Actor = humanUid,
                UiKey = CMAutomatedVendorUI.Key,
            });
            Note();
        });

        for (var i = 0; i < 6; i++)
        {
            await Pair.RunTicksSync(1);
            await server.WaitPost(Note);
        }

        Assert.That(files, Does.Contain("/Audio/Machines/machine_vend.ogg"), "The purchase made no vend sound.");
        Assert.That(files, Has.Some.Matches<string>(file => file.StartsWith("/Audio/Effects/rustle")), "Stowing the kit in the bag made no sound.");
    }
}
