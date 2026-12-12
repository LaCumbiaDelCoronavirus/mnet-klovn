using System.Threading.Tasks;
using Content.Client._KS14.Atmos.ThresholdGate;
using Content.IntegrationTests.Fixtures;
using Content.Shared._KS14.Atmos.ThresholdGate;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._KS14.Atmos;

/// <summary>
///     What the gate's window does with the state it's given.
/// </summary>
[TestOf(typeof(KsThresholdGateWindow))]
public sealed class KsThresholdGateWindowTests : GameTest
{
    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task AChangeToOneFieldLeavesWhatIsBeingTypedInTheOther()
    {
        var client = Pair.Client;
        await client.WaitAssertion(() =>
        {
            var gateUid = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var gate = client.EntMan.AddComponent<KsThresholdGateComponent>(gateUid);
            var gateSystem = client.System<KsThresholdGateSystem>();

            var window = new KsThresholdGateWindow();
            window.UpdateState(gate);

            const float typed = 123f;
            window.SecondInput.Value = typed;

            gateSystem.SetTarget((gateUid, gate), 500f);
            window.UpdateState(gate);

            Assert.Multiple(() =>
            {
                Assert.That(window.FirstInput.Value, Is.EqualTo(500f), "The field that changed wasn't updated.");
                Assert.That(window.SecondInput.Value, Is.EqualTo(typed), "A change to the other field threw away what was typed.");
            });

            window.Dispose();
            client.EntMan.DeleteEntity(gateUid);
        });
    }

    /// <summary>
    ///     The window offers the criteria the gate allows and no others, and shows only their sections.
    /// </summary>
    [TestCase(KsThresholdGateCriterion.Temperature, 1)]
    [TestCase(KsThresholdGateCriterion.Pressure, 1)]
    public async Task ARestrictedGateOffersOnlyItsOwnCriterion(KsThresholdGateCriterion allowed, int options)
    {
        var client = Pair.Client;
        await client.WaitAssertion(() =>
        {
            var gateUid = client.EntMan.SpawnEntity(
                allowed == KsThresholdGateCriterion.Pressure ? "KsThresholdGatePressure" : "KsThresholdGateTemperature",
                MapCoordinates.Nullspace);
            var gate = client.EntMan.GetComponent<KsThresholdGateComponent>(gateUid);

            var window = new KsThresholdGateWindow();
            window.UpdateState(gate);

            var criteria = window.FindControl<OptionButton>("CriteriaOption");
            Assert.Multiple(() =>
            {
                Assert.That(criteria.ItemCount, Is.EqualTo(options));
                Assert.That(window.FindControl<Control>("CriteriaRow").Visible, Is.False, "There is nothing to choose.");
                Assert.That(window.FindControl<Control>("TemperatureSection").Visible, Is.EqualTo(allowed == KsThresholdGateCriterion.Temperature));
                Assert.That(window.FindControl<Control>("PressureSection").Visible, Is.EqualTo(allowed == KsThresholdGateCriterion.Pressure));
            });

            window.Dispose();
            client.EntMan.DeleteEntity(gateUid);
        });
    }

    [Test]
    public async Task AFullGateOffersTemperaturePressureAndBoth()
    {
        var client = Pair.Client;
        await client.WaitAssertion(() =>
        {
            var gateUid = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var gate = client.EntMan.AddComponent<KsThresholdGateComponent>(gateUid);

            var window = new KsThresholdGateWindow();
            window.UpdateState(gate);
            Assert.That(window.FindControl<OptionButton>("CriteriaOption").ItemCount, Is.EqualTo(3));

            client.System<KsThresholdGateSystem>().SetCriteria((gateUid, gate), KsThresholdGateCriteria.Both);
            window.UpdateState(gate);
            Assert.Multiple(() =>
            {
                Assert.That(window.FindControl<Control>("TemperatureSection").Visible);
                Assert.That(window.FindControl<Control>("PressureSection").Visible);
            });

            window.Dispose();
            client.EntMan.DeleteEntity(gateUid);
        });
    }

    [Test]
    public async Task MaximumIsOnlyOfferedForARange()
    {
        var client = Pair.Client;
        await client.WaitAssertion(() =>
        {
            var gateUid = client.EntMan.SpawnEntity(null, MapCoordinates.Nullspace);
            var gate = client.EntMan.AddComponent<KsThresholdGateComponent>(gateUid);
            var gateSystem = client.System<KsThresholdGateSystem>();

            var window = new KsThresholdGateWindow();
            window.UpdateState(gate);
            var maximumButton = window.FindControl<Button>("SetMaxButton");
            var inTolerance = maximumButton.Visible;

            gateSystem.SetTemperatureMode((gateUid, gate), KsThresholdGateTemperatureMode.Range);
            window.UpdateState(gate);

            Assert.Multiple(() =>
            {
                Assert.That(inTolerance, Is.False, "A target at the top of the scale would never open, so it shouldn't be one press away.");
                Assert.That(maximumButton.Visible, "A range's top can't be set to the maximum.");
            });

            window.Dispose();
            client.EntMan.DeleteEntity(gateUid);
        });
    }
}
