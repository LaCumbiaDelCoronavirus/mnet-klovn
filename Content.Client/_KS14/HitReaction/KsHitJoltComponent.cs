using System.Numerics;

namespace Content.Client._KS14.HitReaction;

/// <summary>
///     On a sprite being knocked aside by a hit, until it is back in place. Client-only. Displacements are in world
///         directions, in metres.
/// </summary>
[RegisterComponent, Access(typeof(KsHitJoltSystem))]
public sealed partial class KsHitJoltComponent : Component
{
    /// <summary>
    ///     How displaced it already was when hit.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public Vector2 Start;

    /// <summary>
    ///     How far the hit knocks it.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public Vector2 Peak;

    /// <summary>
    ///     How displaced it was as of the last frame.
    /// </summary>
    [ViewVariables(VVAccess.ReadOnly)]
    public Vector2 Current;

    [ViewVariables(VVAccess.ReadOnly)]
    public TimeSpan Elapsed;
}
