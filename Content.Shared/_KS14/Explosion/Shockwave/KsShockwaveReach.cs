using System.Numerics;

namespace Content.Shared._KS14.Explosion.Shockwave;

/// <summary>
///     How far a shockwave gets in every direction before a wall stops it. Everything the wave does goes by this, so that
///         what is seen and what is pushed agree. Around the blast, in the axes of the grid it went off on.
/// </summary>
public sealed class KsShockwaveReach
{
    /// <summary>
    ///     How many directions are measured, evenly spread. In between, a wall's face is taken to be straight.
    /// </summary>
    public const int RayCount = 180;

    private const float RayStep = MathF.Tau / RayCount;

    /// <summary>
    ///     How much wider than it is a wall is taken to be, in rays, so that nothing gets through where two meet.
    /// </summary>
    private const float SeamOverlap = 0.001f;

    /// <summary>
    ///     The nearest a wall can be.
    /// </summary>
    private const float MinDistance = 0.01f;

    private readonly KsShockwaveRay[] _rays = new KsShockwaveRay[RayCount];

    /// <summary>
    ///     How far it gets where nothing is in the way.
    /// </summary>
    public readonly float OpenDistance;

    public KsShockwaveReach(float openDistance)
    {
        OpenDistance = openDistance;
        Array.Fill(_rays, new KsShockwaveRay(openDistance, null));
    }

    public KsShockwaveRay this[int index] => _rays[index];

    public static Angle GetRayAngle(int index) => new(index * RayStep);

    /// <summary>
    ///     How far the wave gets towards <paramref name="angle"/>.
    /// </summary>
    public float GetDistance(Angle angle)
    {
        var position = (float)angle.Theta / RayStep;
        var floor = MathF.Floor(position);
        var index = WrapIndex((int)floor);

        // Along a straight wall it is the inverse of the distance that changes evenly, or very nearly.
        var inverse = MathHelper.Lerp(1f / _rays[index].Distance, 1f / _rays[WrapIndex(index + 1)].Distance, position - floor);
        return 1f / inverse;
    }

    private static int WrapIndex(int index)
    {
        index %= RayCount;
        return index < 0 ? index + RayCount : index;
    }

    /// <summary>
    ///     Stops the wave at a convex wall, unless the blast is inside that.
    /// </summary>
    /// <param name="corners">In order, either way round.</param>
    public void Block(ReadOnlySpan<Vector2> corners)
    {
        if (corners.Length < 3 || !TryGetOutline(corners, out var winding, out var middle))
            return;

        var middleAngle = middle.ToAngle();
        var first = 0f;
        var last = 0f;
        foreach (var corner in corners)
        {
            var position = (float)Angle.ShortestDistance(middleAngle, corner.ToAngle()).Theta / RayStep;
            first = MathF.Min(first, position);
            last = MathF.Max(last, position);
        }

        var middlePosition = (float)middleAngle.Theta / RayStep;
        var lastIndex = (int)MathF.Floor(middlePosition + last + SeamOverlap);
        for (var i = (int)MathF.Ceiling(middlePosition + first - SeamOverlap); i <= lastIndex; i++)
        {
            ref var ray = ref _rays[WrapIndex(i)];
            var hit = Hit(corners, winding, GetRayAngle(i).ToVec());
            if (hit.Distance < ray.Distance)
                ray = hit;
        }
    }

    /// <summary>
    ///     Which way round <paramref name="corners"/> go and the middle of them. False if the blast is inside, where no side
    ///         of it faces the blast.
    /// </summary>
    private static bool TryGetOutline(ReadOnlySpan<Vector2> corners, out float winding, out Vector2 middle)
    {
        var area = 0f;
        middle = Vector2.Zero;
        for (var i = 0; i < corners.Length; i++)
        {
            area += Vector2Helpers.Cross(corners[i], corners[(i + 1) % corners.Length]);
            middle += corners[i] / corners.Length;
        }

        winding = area >= 0f ? 1f : -1f;
        for (var i = 0; i < corners.Length; i++)
        {
            if (Vector2.Dot(GetNormal(corners, i, winding), corners[i]) < 0f)
                return true;
        }

        return false;
    }

    private static Vector2 GetNormal(ReadOnlySpan<Vector2> corners, int side, float winding)
    {
        var edge = corners[(side + 1) % corners.Length] - corners[side];
        return new Vector2(edge.Y, -edge.X) * winding;
    }

    /// <summary>
    ///     Where a ray that is known to hit a convex wall enters it: the last of the sides facing the blast to be passed.
    /// </summary>
    private static KsShockwaveRay Hit(ReadOnlySpan<Vector2> corners, float winding, Vector2 direction)
    {
        var entry = new KsShockwaveRay(float.NegativeInfinity, null);
        for (var i = 0; i < corners.Length; i++)
        {
            var normal = GetNormal(corners, i, winding);
            var approach = Vector2.Dot(normal, direction);
            if (approach >= 0f)
                continue;

            var distance = Vector2.Dot(normal, corners[i]) / approach;
            if (distance > entry.Distance)
                entry = new KsShockwaveRay(distance, normal);
        }

        return entry.WallNormal is { } wallNormal
            ? new KsShockwaveRay(MathF.Max(entry.Distance, MinDistance), Vector2.Normalize(wallNormal))
            : new KsShockwaveRay(float.PositiveInfinity, null);
    }
}

/// <param name="Distance">How far the wave gets this way.</param>
/// <param name="WallNormal">Which way the wall that stops it there faces. Null if it just ends.</param>
public readonly record struct KsShockwaveRay(float Distance, Vector2? WallNormal);
