using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Where on a surface a mark goes, and how much of it, so that none of it is drawn past the surface's own sprite.
///         Everything is in the surface's own frame.
/// </summary>
public static class KsSurfaceMarkPlacement
{
    /// <summary>
    ///     How far, in pixels, a mark is moved to where all of it fits. Further would put it well away from the hit.
    /// </summary>
    private const int MaxShift = 14;

    /// <summary>
    ///     Every whole pixel step up to <see cref="MaxShift"/>, the shortest first.
    /// </summary>
    private static readonly Vector2i[] Shifts = GetShifts();

    /// <summary>
    ///     One pixel a mark draws on.
    /// </summary>
    /// <param name="Source">Where it is in the mark's sprite, from the top left.</param>
    /// <param name="Offset">Where its middle is drawn, in metres from the mark's.</param>
    public readonly record struct MarkPixel(Vector2i Source, Vector2 Offset);

    /// <summary>
    ///     The place <paramref name="depth"/> metres past <paramref name="entry"/> along the hit and
    ///         <paramref name="sideways"/> to its left, kept inside <paramref name="bounds"/> and on the pixel grid.
    /// </summary>
    /// <param name="direction">Which way the hit was going. Needn't be normalised.</param>
    public static Vector2 GetPosition(Box2 bounds, Vector2 entry, Vector2 direction, float depth, float sideways)
    {
        var position = entry;
        if (direction.LengthSquared() > 0.0001f)
        {
            var forward = direction.Normalized();
            position += forward * depth + new Vector2(-forward.Y, forward.X) * sideways;
        }

        return Vector2.Round(bounds.ClosestPoint(position) * EyeManager.PixelsPerMeter) / EyeManager.PixelsPerMeter;
    }

    /// <summary>
    ///     Which way the face of <paramref name="bounds"/> nearest to <paramref name="entry"/> looks. Zero is south.
    /// </summary>
    public static Angle GetFace(Box2 bounds, Vector2 entry)
    {
        var face = Direction.South;
        var farthestOut = bounds.Bottom - entry.Y;
        Consider(Direction.East, entry.X - bounds.Right);
        Consider(Direction.North, entry.Y - bounds.Top);
        Consider(Direction.West, bounds.Left - entry.X);
        return face.ToAngle();

        void Consider(Direction other, float distanceOut)
        {
            if (distanceOut <= farthestOut)
                return;

            face = other;
            farthestOut = distanceOut;
        }
    }

    /// <summary>
    ///     The place nearest to <paramref name="wanted"/> where all of the mark is on what is drawn of the surface, or, on
    ///         something too small for it, where the most of it is.
    /// </summary>
    /// <param name="isDrawn">Whether the surface is drawn on a pixel, counted from its middle, right and up.</param>
    public static Vector2 Fit(IReadOnlyList<MarkPixel> mark, Vector2 wanted, Func<Vector2i, bool> isDrawn)
    {
        var best = wanted;
        var bestCount = 0;
        foreach (var shift in Shifts)
        {
            var position = wanted + (Vector2)shift / EyeManager.PixelsPerMeter;
            var count = CountDrawn(mark, position, isDrawn, bestCount);
            if (count <= bestCount)
                continue;

            best = position;
            bestCount = count;
            if (count == mark.Count)
                break;
        }

        return best;
    }

    /// <summary>
    ///     The part of the mark's sprite to draw at <paramref name="position"/>: the whole of it, with strips cut off its
    ///         sides until nothing is left that would be drawn past the surface.
    /// </summary>
    /// <returns>From the sprite's top left; null if that leaves nothing of the mark.</returns>
    public static Box2i? Crop(IReadOnlyList<MarkPixel> mark, Vector2 position, Vector2i spriteSize, Func<Vector2i, bool> isDrawn)
    {
        var kept = new List<MarkPixel>(mark);
        var crop = new Box2i(Vector2i.Zero, spriteSize);
        while (kept.FindIndex(pixel => !isDrawn(GetSurfacePixel(pixel, position))) is var index and >= 0)
        {
            crop = CutOff(kept, crop, kept[index].Source);
            kept.RemoveAll(pixel => !Contains(crop, pixel.Source));
        }

        return kept.Count > 0 ? crop : null;
    }

    /// <summary>
    ///     Cuts one side off <paramref name="crop"/>, up to and with <paramref name="unwanted"/>: the one that keeps the most
    ///         of the mark.
    /// </summary>
    private static Box2i CutOff(List<MarkPixel> mark, Box2i crop, Vector2i unwanted)
    {
        Box2i[] options =
        [
            new(unwanted.X + 1, crop.Bottom, crop.Right, crop.Top),
            new(crop.Left, crop.Bottom, unwanted.X, crop.Top),
            new(crop.Left, unwanted.Y + 1, crop.Right, crop.Top),
            new(crop.Left, crop.Bottom, crop.Right, unwanted.Y),
        ];

        var best = options[0];
        var bestCount = -1;
        foreach (var option in options)
        {
            var count = 0;
            foreach (var pixel in mark)
            {
                if (Contains(option, pixel.Source))
                    count++;
            }

            if (count <= bestCount)
                continue;

            best = option;
            bestCount = count;
        }

        return best;
    }

    private static bool Contains(Box2i box, Vector2i pixel)
    {
        return pixel.X >= box.Left && pixel.X < box.Right && pixel.Y >= box.Bottom && pixel.Y < box.Top;
    }

    /// <returns>How many of the mark's pixels are drawn on, or 0 as soon as they can't be more than <paramref name="atLeast"/>.</returns>
    private static int CountDrawn(IReadOnlyList<MarkPixel> mark, Vector2 position, Func<Vector2i, bool> isDrawn, int atLeast)
    {
        var mayMiss = mark.Count - atLeast - 1;
        var missed = 0;
        foreach (var pixel in mark)
        {
            if (!isDrawn(GetSurfacePixel(pixel, position)) && ++missed > mayMiss)
                return 0;
        }

        return mark.Count - missed;
    }

    private static Vector2i GetSurfacePixel(MarkPixel pixel, Vector2 position)
    {
        var surfacePosition = (position + pixel.Offset) * EyeManager.PixelsPerMeter;
        return new Vector2i((int)MathF.Floor(surfacePosition.X), (int)MathF.Floor(surfacePosition.Y));
    }

    private static Vector2i[] GetShifts()
    {
        var shifts = new List<Vector2i>();
        for (var x = -MaxShift; x <= MaxShift; x++)
        {
            for (var y = -MaxShift; y <= MaxShift; y++)
            {
                shifts.Add(new Vector2i(x, y));
            }
        }

        shifts.Sort((first, second) => first.LengthSquared.CompareTo(second.LengthSquared));
        return shifts.ToArray();
    }
}
