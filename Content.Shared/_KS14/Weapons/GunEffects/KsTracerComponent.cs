namespace Content.Shared._KS14.Weapons.GunEffects;

/// <summary>
///     Gives a projectile a short streak of light behind it, drawn by the client's <c>KsTracerSystem</c>.
/// </summary>
[RegisterComponent]
public sealed partial class KsTracerComponent : Component
{
    /// <summary>
    ///     Of the streak where it meets the projectile; the alpha is how bright it is, and at 0 there is none.
    /// </summary>
    [DataField]
    public Color Color = Color.FromHex("#ffcb8599");

    /// <summary>
    ///     In tiles, where it meets the projectile. It narrows to nothing behind.
    /// </summary>
    [DataField]
    public float Width = 0.06f;

    /// <summary>
    ///     How long the streak takes to fade at any one spot. With the projectile's speed, this is what makes its length.
    /// </summary>
    [DataField]
    public TimeSpan Duration = TimeSpan.FromSeconds(0.1);
}
