using System.Numerics;
using Robust.Shared.Containers;
using Robust.Shared.Map;

namespace Content.Server._KS14.BloodSpray;

/// <summary>
///     What those who bleed onto the floor (<see cref="KsBloodDripsSystem"/>) ask of it.
/// </summary>
public sealed partial class KsBloodMarksSystem
{
    [Dependency] private SharedContainerSystem _containerSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;

    /// <summary>
    ///     Where blood that falls from <paramref name="uid"/> lands, relative to its grid. Nowhere in space, or from
    ///         inside something.
    /// </summary>
    public bool TryGetFloorUnder(EntityUid uid, out EntityCoordinates coordinates)
    {
        coordinates = default;
        var transformComponent = Transform(uid);
        if (transformComponent.GridUid is not { } gridUid || _containerSystem.IsEntityOrParentInContainer(uid))
            return false;

        coordinates = transformComponent.ParentUid == gridUid
            ? transformComponent.Coordinates
            : _transformSystem.WithEntityId(transformComponent.Coordinates, gridUid);
        return true;
    }

    /// <summary>
    ///     Whether there is a mark of blood with its middle within <paramref name="range"/> of
    ///         <paramref name="coordinates"/>, which are relative to a grid.
    /// </summary>
    public bool HasMarkWithin(EntityCoordinates coordinates, float range)
    {
        var bounds = Box2.CenteredAround(coordinates.Position - DecalOffset, new Vector2(range * 2f));
        foreach (var (_, decal) in _decalSystem.GetDecalsIntersecting(coordinates.EntityId, bounds))
        {
            if (decal.KsDrying is { IsFading: false })
                return true;
        }

        return false;
    }
}
