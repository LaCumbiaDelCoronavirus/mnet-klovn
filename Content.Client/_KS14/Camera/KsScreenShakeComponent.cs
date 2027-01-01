namespace Content.Client._KS14.Camera;

/// <summary>
///     The shaking of the local player's own camera (<see cref="KsScreenShakeSystem"/>). There only while it shakes.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(KsScreenShakeSystem))]
public sealed partial class KsScreenShakeComponent : Component
{
    /// <summary>
    ///     How badly shaken the camera is, 0 to 1. The shake grows with its square.
    /// </summary>
    [ViewVariables]
    public float Trauma;

    /// <summary>
    ///     Seconds it has been shaking: where in the noise it is.
    /// </summary>
    [ViewVariables]
    public float Age;
}
