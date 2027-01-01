using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Where on a surface a mark goes. Everything is in the surface's own frame, in metres.
/// </summary>
public static class KsSurfaceMarkPlacement
{
    /// <summary>
    ///     The place <paramref name="depth"/> past <paramref name="entry"/> along the hit and
    ///         <paramref name="sideways"/> to its left, kept <paramref name="margin"/> inside <paramref name="bounds"/>
    ///         and on the pixel grid.
    /// </summary>
    /// <param name="direction">Which way the hit was going. Needn't be normalised.</param>
    public static Vector2 GetPosition(Box2 bounds, Vector2 entry, Vector2 direction, float depth, float sideways, float margin)
    {
        var position = entry;
        if (direction.LengthSquared() > 0.0001f)
        {
            var forward = direction.Normalized();
            position += forward * depth + new Vector2(-forward.Y, forward.X) * sideways;
        }

        position = new Vector2(
            ClampInside(position.X, bounds.Left, bounds.Right, margin),
            ClampInside(position.Y, bounds.Bottom, bounds.Top, margin));

        return Vector2.Round(position * EyeManager.PixelsPerMeter) / EyeManager.PixelsPerMeter;
    }

    /// <summary>
    ///     Something too thin for the margin, such as a directional window, gets its marks along its middle.
    /// </summary>
    private static float ClampInside(float value, float min, float max, float margin)
    {
        margin = MathF.Min(margin, (max - min) / 2f);
        return MathF.Min(MathF.Max(value, min + margin), max - margin);
    }
}
