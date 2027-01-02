using Content.Shared.Decals;
using Robust.Shared.Map;

namespace Content.Server._KS14.BloodSpray;

/// <summary>
///     On something that lies dead or in crit and is bleeding: its blood pools under it.
/// </summary>
[RegisterComponent, UnsavedComponent, AutoGenerateComponentPause, Access(typeof(KsBloodPoolSystem))]
public sealed partial class KsBloodPoolComponent : Component
{
    /// <summary>
    ///     When the pool next spreads.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly), AutoPausedField]
    public TimeSpan NextGrowth;

    /// <summary>
    ///     Where it lies, relative to its grid. Null if it has not come to rest on one.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public EntityCoordinates? RestingPlace;

    /// <summary>
    ///     The pool there, as it was left when it last spread. Null if it has none yet.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public (DecalIndex Index, Decal Decal)? Pool;

    /// <summary>
    ///     Whether the pool there spreads no more: it is as big as they get, or something was done to it.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public bool Finished;
}
