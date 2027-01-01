using Content.Shared.Physics;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics;
using Robust.Shared.Physics.Components;

namespace Content.Shared._KS14.WallShapes;

/// <summary>
///     Finds what stops things in the air, for effects that work out for themselves where that leaves them.
/// </summary>
public sealed partial class KsWallShapeSystem : EntitySystem
{
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private EntityQuery<PhysicsComponent> _physicsQuery = default!;
    [Dependency] private EntityQuery<FixturesComponent> _fixturesQuery = default!;

    /// <summary>
    ///     The fixture layers of walls: what a flying thing cannot pass (<see cref="CollisionGroup.FlyingMobMask"/>).
    ///         Walls and windows are <see cref="CollisionGroup.Impassable"/>, closed airlocks, windoors and firelocks
    ///         <see cref="CollisionGroup.HighImpassable"/>. Tables, machines, crates and mobs are low or have neither.
    /// </summary>
    public const int WallMask = (int)(CollisionGroup.Impassable | CollisionGroup.HighImpassable);

    /// <summary>
    ///     Adds to <paramref name="shapes"/> the hard fixtures on <see cref="WallMask"/> of the static bodies anchored in
    ///         <paramref name="region"/>, which is in the grid's frame.
    /// </summary>
    public void AddWallShapes(Entity<MapGridComponent> grid, Box2 region, List<KsWallShape> shapes)
    {
        var anchored = _mapSystem.GetLocalAnchoredEntities(grid.Owner, grid.Comp, region);
        while (anchored.MoveNext())
        {
            var anchoredUid = anchored.Current;

            // Cheapest first: most anchored things are pipes, cables and floor clutter with no body that counts.
            if (!_physicsQuery.TryComp(anchoredUid, out var physicsComponent) ||
                !physicsComponent.CanCollide ||
                physicsComponent.BodyType != BodyType.Static ||
                !_fixturesQuery.TryComp(anchoredUid, out var fixturesComponent))
                continue;

            // Anchored, so its parent is the grid: its local transform is its place in the grid's frame.
            var transformComponent = Transform(anchoredUid);
            var gridTransform = new Transform(transformComponent.LocalPosition, transformComponent.LocalRotation);
            foreach (var fixture in fixturesComponent.Fixtures.Values)
            {
                if (fixture.Hard && (fixture.CollisionLayer & WallMask) != 0)
                    shapes.Add(new KsWallShape(fixture.Shape, gridTransform));
            }
        }
    }
}
