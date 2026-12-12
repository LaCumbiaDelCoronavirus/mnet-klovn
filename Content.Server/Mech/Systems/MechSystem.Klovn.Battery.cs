using Content.Shared.Alert;
using Content.Shared.FixedPoint;
using Content.Shared.Mech.Components;
using Content.Shared.Power;
using Content.Shared.Power.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Mech.Systems;

// A mech keeps a copy of its battery's charge (MechComponent.Energy) and shows its pilot an alert for it.
public sealed partial class MechSystem
{
    [Dependency] private AlertsSystem _alertsSystem = default!;

    private static readonly ProtoId<AlertPrototype> KsBatteryAlert = "KsMechBattery";
    private static readonly ProtoId<AlertPrototype> KsBatteryEmptyAlert = "KsMechBatteryEmpty";
    private static readonly ProtoId<AlertPrototype> KsBatteryNoneAlert = "KsMechBatteryNone";

    /// <summary>
    ///     The mech's battery was charged or drained by something other than the mech: a charger, an EMP, a
    ///         rejuvenate. The mech's copy follows it.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnKsBatteryChargeChanged(Entity<BatteryComponent> battery, ref ChargeChangedEvent args)
    {
        // Cheapest rejection first: most batteries are not in a container, let alone a mech's.
        if (!_container.TryGetContainingContainer(battery.Owner, out var container) ||
            !TryComp<MechComponent>(container.Owner, out var mechComponent) ||
            container != mechComponent.BatterySlot)
            return;

        var energy = FixedPoint2.New(args.CurrentCharge);
        var maxEnergy = FixedPoint2.New(args.MaxCharge);
        if (mechComponent.Energy != energy || mechComponent.MaxEnergy != maxEnergy)
        {
            mechComponent.Energy = energy;
            mechComponent.MaxEnergy = maxEnergy;
            Dirty(container.Owner, mechComponent);
            Vehicle.RefreshCanRun(container.Owner);
            UpdateUserInterface(container.Owner, mechComponent);
        }

        KsRefreshBatteryAlert((container.Owner, mechComponent));
    }

    protected override void KsOnOperatorChanged(Entity<MechComponent> mech, EntityUid? oldOperator, EntityUid? newOperator)
    {
        if (oldOperator is { } oldPilot)
            _alertsSystem.ClearAlertCategory(oldPilot, KsBatteryCategory);

        KsRefreshBatteryAlert(mech, newOperator);
    }

    private static readonly ProtoId<AlertCategoryPrototype> KsBatteryCategory = "Battery";

    private void KsRefreshBatteryAlert(Entity<MechComponent> mech, EntityUid? pilot = null)
    {
        pilot ??= Vehicle.GetOperatorOrNull(mech.Owner);
        if (pilot is not { } pilotUid)
            return;

        if (mech.Comp.BatterySlot.ContainedEntity == null)
        {
            _alertsSystem.ShowAlert(pilotUid, KsBatteryNoneAlert);
            return;
        }

        if (mech.Comp.Energy <= 0)
        {
            _alertsSystem.ShowAlert(pilotUid, KsBatteryEmptyAlert);
            return;
        }

        var fraction = (float)mech.Comp.Energy / (float)mech.Comp.MaxEnergy;
        short severity = fraction switch
        {
            >= 0.75f => 0,
            >= 0.5f => 1,
            >= 0.25f => 2,
            _ => 3,
        };

        if (severity == 0)
            _alertsSystem.ClearAlertCategory(pilotUid, KsBatteryCategory);
        else
            _alertsSystem.ShowAlert(pilotUid, KsBatteryAlert, severity);
    }
}
