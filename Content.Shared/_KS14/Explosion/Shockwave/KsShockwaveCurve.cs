namespace Content.Shared._KS14.Explosion.Shockwave;

/// <summary>
///     How far out a shockwave is and how hard it bends the view over time, in metres: it runs out at a steady speed and
///         is at nothing when it gets to where it ends.
/// </summary>
/// <param name="Rings">How many rings of tiles the explosion spreads over.</param>
public readonly record struct KsShockwaveCurve(int Rings)
{
    /// <summary>
    ///     Metres a second.
    /// </summary>
    private const float Speed = 35f;

    /// <summary>
    ///     How far out it ends.
    /// </summary>
    public float Reach => Math.Clamp(1.5f * Rings, 3f, 18f);

    /// <summary>
    ///     How wide the ring of bent air is, inner edge to outer.
    /// </summary>
    public float Thickness => Math.Clamp(0.6f + 0.06f * Rings, 0.8f, 1.5f);

    /// <summary>
    ///     How far out the ring's outer edge is when it ends.
    /// </summary>
    public float OuterReach => Reach + Thickness / 2f;

    /// <summary>
    ///     How far the view is shifted at the start, in the middle of the ring. Much more than a third of the thickness
    ///         would show things twice.
    /// </summary>
    private float PeakShift => MathF.Min(0.04f * Rings, 0.45f);

    /// <summary>
    ///     When it is over, in seconds.
    /// </summary>
    public float Duration => Reach / Speed;

    /// <summary>
    ///     How hard the wave hits at a distance: 1 near a blast of five rings, up to 1.5 for a bigger one, and nothing
    ///         where it ends.
    /// </summary>
    public float GetStrength(float distance) => GetStrength(distance, Reach);

    /// <summary>
    ///     How hard it hits something that it only moves as far out as <paramref name="reach"/>.
    /// </summary>
    public float GetStrength(float distance, float reach)
    {
        var travelled = Math.Clamp(distance / reach, 0f, 1f);
        return Math.Clamp(Rings / 5f, 0.5f, 1.5f) * (1f - travelled * travelled);
    }

    public Sample Evaluate(float age)
    {
        var progress = Math.Clamp(age / Duration, 0f, 1f);
        return new Sample(Reach * progress, PeakShift * (1f - progress) * (1f - progress));
    }

    /// <param name="Radius">From the centre to the middle of the ring.</param>
    /// <param name="Shift">How far the view is shifted in the middle of the ring.</param>
    public readonly record struct Sample(float Radius, float Shift);
}
