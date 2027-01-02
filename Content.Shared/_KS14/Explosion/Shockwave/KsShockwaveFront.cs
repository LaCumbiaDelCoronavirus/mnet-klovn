using System.Numerics;

namespace Content.Shared._KS14.Explosion.Shockwave;

/// <summary>
///     The stretch of ground a shockwave ran over in one step, so that each thing in its way is met once, by the step that
///         passes it.
/// </summary>
/// <param name="Center">Where the blast was, on the map.</param>
/// <param name="Rotation">Of the axes that <paramref name="Reach"/> is in.</param>
/// <param name="InnerRadius">Where the wave was before this step.</param>
/// <param name="OuterRadius">Where it is now.</param>
public readonly record struct KsShockwaveFront(
    Vector2 Center,
    Angle Rotation,
    KsShockwaveReach Reach,
    KsShockwaveCurve Curve,
    float InnerRadius,
    float OuterRadius)
{
    /// <summary>
    ///     Whether the wave ran over <paramref name="position"/> in this step, no wall having stopped it first.
    /// </summary>
    /// <param name="direction">Away from the blast.</param>
    /// <param name="strength">How hard it hits there (<see cref="KsShockwaveCurve.GetStrength"/>).</param>
    public bool TryCross(Vector2 position, out Vector2 direction, out float strength)
    {
        direction = Vector2.Zero;
        strength = 0f;

        var offset = position - Center;
        var distanceSquared = offset.LengthSquared();
        if (distanceSquared <= InnerRadius * InnerRadius || distanceSquared > OuterRadius * OuterRadius)
            return false;

        var distance = MathF.Sqrt(distanceSquared);
        if (distance > Reach.GetDistance(offset.ToAngle() - Rotation))
            return false;

        direction = offset / distance;
        strength = Curve.GetStrength(distance);
        return true;
    }
}
