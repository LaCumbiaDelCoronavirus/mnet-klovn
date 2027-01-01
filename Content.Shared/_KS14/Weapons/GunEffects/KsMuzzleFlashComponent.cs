namespace Content.Shared._KS14.Weapons.GunEffects;

/// <summary>
///     How a muzzle flash looks beyond its sprite. Goes on the effect that an ammo's <c>muzzleFlash</c> names, and is
///         applied by the client's <c>KsMuzzleFlashSystem</c> as the flash appears.
/// </summary>
[RegisterComponent]
public sealed partial class KsMuzzleFlashComponent : Component
{
    /// <summary>
    ///     The light the flash casts. Its duration should be no longer than the effect lives. Null casts none.
    /// </summary>
    [DataField]
    public KsFlashLight? Light;

    /// <summary>
    ///     How much larger or smaller than its sprite's own scale one flash may be: 0.2 is anything from 80% to 120%.
    /// </summary>
    [DataField]
    public float SizeVariation = 0.15f;

    /// <summary>
    ///     How far to either side of the shot one flash may point.
    /// </summary>
    [DataField]
    public Angle AngleVariation = Angle.FromDegrees(6);
}
