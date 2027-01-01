using System.Numerics;
using Robust.Shared.Physics.Collision.Shapes;
using Transform = Robust.Shared.Physics.Transform;

namespace Content.Shared._KS14.WallShapes;

/// <summary>
///     A fixture of something that stands in the way like a wall, as <see cref="KsWallShapeSystem"/> finds it.
/// </summary>
/// <param name="GridTransform">From the fixture's own frame to its grid's.</param>
public readonly record struct KsWallShape(IPhysShape Shape, Transform GridTransform)
{
    /// <summary>
    ///     How many corners a circle is given.
    /// </summary>
    private const int CircleCorners = 8;

    /// <summary>
    ///     Writes its corners, in the grid's frame and in either winding, to the start of <paramref name="corners"/>, which
    ///         is replaced if it is too small. Its own, not its bounding box's: a diagonal wall is its triangle, and the
    ///         physics polygon skin is left out. A shape that is neither a polygon nor a circle (an edge or chain, not used
    ///         for walls) has its bounding box's.
    /// </summary>
    /// <returns>How many there are.</returns>
    public int GetCorners(ref Vector2[] corners)
    {
        switch (Shape)
        {
            case PolygonShape { VertexCount: >= 3 } polygonShape:
                EnsureLength(ref corners, polygonShape.VertexCount);
                for (var i = 0; i < polygonShape.VertexCount; i++)
                    corners[i] = Transform.Mul(GridTransform, polygonShape.Vertices[i]);

                return polygonShape.VertexCount;

            case PhysShapeCircle circleShape:
                EnsureLength(ref corners, CircleCorners);
                var center = Transform.Mul(GridTransform, circleShape.Position);
                for (var i = 0; i < CircleCorners; i++)
                    corners[i] = center + new Angle(MathF.Tau * i / CircleCorners).ToVec() * circleShape.Radius;

                return CircleCorners;

            case PhysShapeAabb aabbShape:
                EnsureLength(ref corners, 4);
                SetBox(corners, aabbShape.LocalBounds);
                for (var i = 0; i < 4; i++)
                    corners[i] = Transform.Mul(GridTransform, corners[i]);

                return 4;

            default:
                EnsureLength(ref corners, 4);
                SetBox(corners, Shape.ComputeAABB(GridTransform, 0));
                return 4;
        }
    }

    private static void EnsureLength(ref Vector2[] corners, int length)
    {
        if (corners.Length < length)
            corners = new Vector2[Math.Max(length, corners.Length * 2)];
    }

    private static void SetBox(Vector2[] corners, Box2 box)
    {
        corners[0] = box.BottomLeft;
        corners[1] = box.BottomRight;
        corners[2] = box.TopRight;
        corners[3] = box.TopLeft;
    }
}
