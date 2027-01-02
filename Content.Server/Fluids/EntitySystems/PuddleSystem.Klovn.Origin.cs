using System.Numerics;
using Content.Shared._KS14.Fluids.Pools;
using Content.Shared.Fluids.Components;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.Fluids.EntitySystems;

public sealed partial class PuddleSystem
{
    [Dependency] private EntityQuery<KsPuddleOriginComponent> _ksPuddleOriginQuery = default!;

    /// <summary>
    ///     How far inside a tile's edges, as a fraction of the tile, a puddle on it can have started. Keeps a position on
    ///         an edge from being taken for the next tile's.
    /// </summary>
    private const float KsOriginInset = 1f / 16f;

    /// <summary>
    ///     Remembers that <paramref name="puddleUid"/> started at <paramref name="coordinates"/>, if it was made this tick
    ///         and nothing was spilled into it before.
    /// </summary>
    private void KsRecordOrigin(EntityUid puddleUid, Entity<MapGridComponent> grid, EntityCoordinates coordinates)
    {
        if (MetaData(puddleUid).CreationTick != _gameTiming.CurTick || _ksPuddleOriginQuery.HasComp(puddleUid))
            return;

        var position = _transform.WithEntityId(coordinates, grid).Position;
        var reach = new Vector2((0.5f - KsOriginInset) * grid.Comp.TileSize);
        var originComponent = AddComp<KsPuddleOriginComponent>(puddleUid);
        originComponent.Offset = Vector2.Clamp(position - Transform(puddleUid).LocalPosition, -reach, reach);
        Dirty(puddleUid, originComponent);
    }

    /// <summary>
    ///     Where on a tile that <paramref name="puddle"/> overflows onto its liquid arrives: as near as the tile gets to
    ///         where the puddle itself started.
    /// </summary>
    private EntityCoordinates KsGetOverflowCoordinates(Entity<PuddleComponent> puddle, Entity<MapGridComponent> grid, Vector2i tile)
    {
        var middle = _map.GridTileToLocal(grid, grid, tile);
        var transformComponent = Transform(puddle);
        // Spreading can cross onto another grid, whose frame is another one.
        if (transformComponent.ParentUid != grid.Owner)
            return middle;

        var origin = transformComponent.LocalPosition + (_ksPuddleOriginQuery.CompOrNull(puddle)?.Offset ?? Vector2.Zero);
        var reach = new Vector2((0.5f - KsOriginInset) * grid.Comp.TileSize);
        return middle.WithPosition(Vector2.Clamp(origin, middle.Position - reach, middle.Position + reach));
    }
}
