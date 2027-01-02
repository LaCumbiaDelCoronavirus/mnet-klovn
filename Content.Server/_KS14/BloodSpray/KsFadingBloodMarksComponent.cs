namespace Content.Server._KS14.BloodSpray;

/// <summary>
///     On a chunk of decals with marks of blood that are fading away, until the last of those is gone.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(KsBloodMarksSystem))]
public sealed partial class KsFadingBloodMarksComponent : Component
{
    /// <summary>
    ///     When the next of them is gone.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public TimeSpan NextGoneAt;
}
