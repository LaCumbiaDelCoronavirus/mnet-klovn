namespace Content.Shared._KS14.Weapons.GunEffects;

/// <summary>
///     The lights a hitscan shot casts on the room, read from the hitscan entity's prototype by the client's
///         <c>KsHitscanLightSystem</c>.
/// </summary>
[RegisterComponent]
public sealed partial class KsHitscanLightsComponent : Component
{
    /// <summary>
    ///     Where the beam starts.
    /// </summary>
    [DataField]
    public KsFlashLight? Muzzle;

    /// <summary>
    ///     Each of the lights along the beam.
    /// </summary>
    [DataField]
    public KsFlashLight? Beam;

    /// <summary>
    ///     Where the beam ends.
    /// </summary>
    [DataField]
    public KsFlashLight? Impact;

    /// <summary>
    ///     Tiles between the lights along the beam. A beam too long for <see cref="MaxBeamLights"/> spreads them further.
    /// </summary>
    [DataField]
    public float BeamLightSpacing = 2f;

    /// <summary>
    ///     The most lights along one beam, besides those at its ends.
    /// </summary>
    [DataField]
    public int MaxBeamLights = 8;
}
