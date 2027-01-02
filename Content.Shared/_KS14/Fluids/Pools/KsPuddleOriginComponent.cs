using System.Numerics;
using Robust.Shared.GameStates;

namespace Content.Shared._KS14.Fluids.Pools;

/// <summary>
///     Where on its tile a puddle started, such as under the body that bled it. Set as it is made and never changed. Only
///         for looks: a puddle without it started in the middle.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(raiseAfterAutoHandleState: true)]
public sealed partial class KsPuddleOriginComponent : Component
{
    /// <summary>
    ///     From the middle of the tile, in the grid's frame.
    /// </summary>
    [DataField, AutoNetworkedField]
    public Vector2 Offset;
}
