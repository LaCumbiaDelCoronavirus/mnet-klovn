namespace Content.Shared._KS14.Projectiles;

/// <summary>
///     What became of a round that hit something. It follows from whether the round penetrated
///         (<c>PredictedProjectileSystem</c>) and changes nothing about that: it is for what the hit looks like.
/// </summary>
public enum KsRoundOutcome : byte
{
    /// <summary>
    ///     Not a round: a hitscan, a laser or plasma bolt, or an arrow, which is seen sticking out of what it hit.
    /// </summary>
    None,

    /// <summary>
    ///     It stayed in what it hit.
    /// </summary>
    Embedded,

    /// <summary>
    ///     It went through what it hit, and flies on from the far side.
    /// </summary>
    Exited,
}
