using Robust.Shared.Map;

namespace Content.Server._KS14.BloodSpray;

/// <summary>
///     On something that is bleeding: drops of its blood mark where it goes.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(KsBloodDripsSystem))]
public sealed partial class KsBloodDripsComponent : Component
{
    /// <summary>
    ///     Where it was when it last let one fall, relative to its grid. Null if it has been on none since.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public EntityCoordinates? LastDrip;

    /// <summary>
    ///     How far from there it lets the next one fall, in metres.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public float NextDistance;
}
