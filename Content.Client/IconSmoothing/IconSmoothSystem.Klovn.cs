using Robust.Shared.Map.Components;

namespace Content.Client.IconSmoothing;

public sealed partial class IconSmoothSystem
{
    private static readonly Direction[] KsCardinals = [Direction.North, Direction.South, Direction.East, Direction.West];

    /// <summary>
    ///     Whether <paramref name="entity"/> is smoothed together with one of its own key next to it, rather than only with
    ///         those of its <see cref="IconSmoothComponent.AdditionalKeys"/>.
    /// </summary>
    public bool KsJoinsItsKind(Entity<IconSmoothComponent> entity)
    {
        var transformComponent = Transform(entity);
        if (!entity.Comp.Enabled ||
            !transformComponent.Anchored ||
            transformComponent.GridUid is not { } gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var gridComponent))
            return false;

        var tile = _mapSystem.TileIndicesFor(gridUid, gridComponent, transformComponent.Coordinates);
        foreach (var direction in KsCardinals)
        {
            var candidates = KsAnchoredAt(gridUid, gridComponent, tile.Offset(direction));
            while (candidates.MoveNext(out var otherUid))
            {
                if (_iconSmoothQuery.TryComp(otherUid, out var otherComponent) &&
                    otherComponent.Enabled &&
                    otherComponent.SmoothKey == entity.Comp.SmoothKey)
                    return true;
            }
        }

        return false;
    }
}
