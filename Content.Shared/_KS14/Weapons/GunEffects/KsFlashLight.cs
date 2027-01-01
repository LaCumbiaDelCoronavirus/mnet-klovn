namespace Content.Shared._KS14.Weapons.GunEffects;

/// <summary>
///     A light that is at its brightest the moment it appears and is gone a fraction of a second later: a muzzle flash, a
///         laser beam, a beam's impact. Shown by the client's <c>KsFlashLightSystem</c>.
/// </summary>
[DataDefinition]
public sealed partial class KsFlashLight
{
    [DataField(required: true)]
    public Color Color = Color.White;

    /// <summary>
    ///     How far it reaches, in tiles.
    /// </summary>
    [DataField]
    public float Radius = 3f;

    /// <summary>
    ///     How bright it starts.
    /// </summary>
    [DataField]
    public float Energy = 5f;

    /// <summary>
    ///     How long until it has faded to nothing.
    /// </summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(0.15);
}
