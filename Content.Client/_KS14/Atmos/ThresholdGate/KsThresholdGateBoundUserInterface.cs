using Content.Shared._KS14.Atmos.ThresholdGate;
using Content.Shared.IdentityManagement;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client._KS14.Atmos.ThresholdGate;

[UsedImplicitly]
public sealed partial class KsThresholdGateBoundUserInterface(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private KsThresholdGateWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<KsThresholdGateWindow>();
        _window.ToggleStatusButtonPressed += enabled => SendPredictedMessage(new KsThresholdGateToggleStatusMessage(enabled));
        _window.CriteriaChanged += criteria => SendPredictedMessage(new KsThresholdGateChangeCriteriaMessage(criteria));
        _window.TemperatureModeChanged += mode => SendPredictedMessage(new KsThresholdGateChangeTemperatureModeMessage(mode));
        _window.TemperatureInvertedChanged += inverted => SendPredictedMessage(new KsThresholdGateSetTemperatureInvertedMessage(inverted));
        _window.PressureInvertedChanged += inverted => SendPredictedMessage(new KsThresholdGateSetPressureInvertedMessage(inverted));
        _window.PressureSet += pressure => SendPredictedMessage(new KsThresholdGateChangePressureMessage(pressure));
        _window.RangeSet += (minimum, maximum) => SendPredictedMessage(new KsThresholdGateChangeRangeMessage(minimum, maximum));
        _window.TargetAndToleranceSet += (target, tolerance) =>
        {
            SendPredictedMessage(new KsThresholdGateChangeTargetMessage(target));
            SendPredictedMessage(new KsThresholdGateChangeToleranceMessage(tolerance));
        };
        Update();
    }

    public override void Update()
    {
        if (_window == null || !EntMan.TryGetComponent(Owner, out KsThresholdGateComponent? gate))
            return;

        _window.Title = Identity.Name(Owner, EntMan);
        _window.UpdateState(gate);
    }
}
