using Content.Shared._KS14.Weapons.GunEffects;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     A flash light that is shining now. Lives only as long as it does.
/// </summary>
[RegisterComponent, Access(typeof(KsFlashLightSystem))]
public sealed partial class KsFlashLightComponent : Component
{
    [ViewVariables]
    public KsFlashLight Light = default!;

    /// <summary>
    ///     Seconds it has been shown for, counted in drawn frames so that the first of them has it at full brightness.
    /// </summary>
    [ViewVariables]
    public float Age;

    /// <summary>
    ///     Whether the entity exists only to hold the light, and goes when it does.
    /// </summary>
    [ViewVariables]
    public bool DeleteEntity;
}
