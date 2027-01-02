using System.Numerics;
using Content.Shared.Explosion.Components;

namespace Content.Shared._KS14.Explosion.Shockwave;

/// <summary>
///     The tiles an explosion damages, to tell what is on them from what is not.
/// </summary>
public sealed class KsBlastArea
{
    /// <summary>
    ///     By grid, with <see cref="EntityUid.Invalid"/> for open space.
    /// </summary>
    private readonly HashSet<(EntityUid GridUid, Vector2i Tile)> _tiles = new();

    private readonly Matrix3x2 _mapToSpace;
    private readonly float _spaceTileSize;

    public KsBlastArea(ExplosionVisualsComponent explosion)
    {
        foreach (var (gridUid, rings) in explosion.Tiles)
            Add(gridUid, rings);

        if (explosion.SpaceTiles == null || !Matrix3x2.Invert(explosion.SpaceMatrix, out _mapToSpace))
            return;

        _spaceTileSize = explosion.SpaceTileSize;
        Add(EntityUid.Invalid, explosion.SpaceTiles);
    }

    private void Add(EntityUid gridUid, Dictionary<int, List<Vector2i>> rings)
    {
        foreach (var tiles in rings.Values)
        {
            foreach (var tile in tiles)
                _tiles.Add((gridUid, tile));
        }
    }

    /// <summary>
    ///     Whether any of <paramref name="bounds"/>, in the grid's own frame, is on a damaged tile of that grid.
    /// </summary>
    public bool CoversOnGrid(EntityUid gridUid, float tileSize, Box2 bounds) => Covers(gridUid, tileSize, bounds);

    /// <summary>
    ///     Whether any of <paramref name="bounds"/>, on the map, is on a damaged tile of open space.
    /// </summary>
    public bool CoversInSpace(Box2 bounds)
    {
        return _spaceTileSize > 0f && Covers(EntityUid.Invalid, _spaceTileSize, _mapToSpace.TransformBox(bounds));
    }

    private bool Covers(EntityUid gridUid, float tileSize, Box2 bounds)
    {
        var first = (bounds.BottomLeft / tileSize).Floored();
        var last = (bounds.TopRight / tileSize).Floored();
        for (var x = first.X; x <= last.X; x++)
        {
            for (var y = first.Y; y <= last.Y; y++)
            {
                if (_tiles.Contains((gridUid, new Vector2i(x, y))))
                    return true;
            }
        }

        return false;
    }
}
