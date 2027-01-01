using Content.Shared._KS14.HitReaction;

namespace Content.Client._KS14.Weapons.Melee;

/// <summary>
///     On someone whose melee attack just hit, until the swing that goes with it is drawn. Client-only.
/// </summary>
/// <remarks>
///     The hit is always shown first and its swing in the same tick, but not every attack draws one.
/// </remarks>
[RegisterComponent, Access(typeof(KsMeleeContactSystem))]
public sealed partial class KsMeleeContactComponent : Component
{
    [ViewVariables]
    public KsMeleeHit Hit;

    /// <summary>
    ///     When it hit, in real time.
    /// </summary>
    [ViewVariables]
    public TimeSpan Time;
}
