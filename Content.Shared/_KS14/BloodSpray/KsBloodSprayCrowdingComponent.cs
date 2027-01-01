using Robust.Shared.Timing;

namespace Content.Shared._KS14.BloodSpray;

/// <summary>
///     On something that bled, how many sprays it has just given off at once: every pellet of a shotgun's shot sprays, and
///         each after the first is smaller. Kept by each side for itself.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(BloodSpraySystem))]
public sealed partial class KsBloodSprayCrowdingComponent : Component
{
    [ViewVariables(VVAccess.ReadOnly)]
    public GameTick LastTick;

    [ViewVariables(VVAccess.ReadOnly)]
    public int Count;
}
