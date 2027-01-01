namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     On a casing that is shown flying out of a gun. Lives only as long as it does.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(KsCasingFlightSystem))]
public sealed partial class KsCasingFlightComponent : Component
{
    /// <summary>
    ///     How the sprite is turned when it is not flying.
    /// </summary>
    [ViewVariables]
    public Angle RestingRotation;
}
