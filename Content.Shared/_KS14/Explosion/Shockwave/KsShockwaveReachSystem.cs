using System.Numerics;
using Content.Shared._KS14.WallShapes;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._KS14.Explosion.Shockwave;

/// <summary>
///     Measures how far a shockwave gets before walls stop it.
/// </summary>
public sealed partial class KsShockwaveReachSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private KsWallShapeSystem _wallShapeSystem = default!;

    /// <param name="rotation">Of the axes that the result is in.</param>
    /// <param name="openDistance">How far the wave gets where nothing is in the way.</param>
    public KsShockwaveReach Measure(MapCoordinates epicenter, Angle rotation, float openDistance)
    {
        var reach = new KsShockwaveReach(openDistance);
        if (!Matrix3x2.Invert(Matrix3Helpers.CreateTransform(epicenter.Position, rotation), out var mapToReach))
            return reach;

        var region = Box2.CenteredAround(epicenter.Position, new Vector2(openDistance * 2f));
        var grids = new List<Entity<MapGridComponent>>();
        _mapSystem.FindGridsIntersecting(epicenter.MapId, region, ref grids, approx: true);

        var wallShapes = new List<KsWallShape>();
        var corners = new Vector2[8];
        foreach (var grid in grids)
        {
            wallShapes.Clear();
            _wallShapeSystem.AddWallShapes(grid, _transformSystem.GetInvWorldMatrix(grid.Owner).TransformBox(region), wallShapes);

            var gridToReach = _transformSystem.GetWorldMatrix(grid.Owner) * mapToReach;
            foreach (var wallShape in wallShapes)
            {
                var count = wallShape.GetCorners(ref corners);
                for (var i = 0; i < count; i++)
                    corners[i] = Vector2.Transform(corners[i], gridToReach);

                reach.Block(new ReadOnlySpan<Vector2>(corners, 0, count));
            }
        }

        return reach;
    }
}
