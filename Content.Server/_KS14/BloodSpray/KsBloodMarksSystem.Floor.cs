using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._KS14.BloodSpray;
using Content.Shared.Decals;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._KS14.BloodSpray;

/// <summary>
///     What those who bleed onto the floor (<see cref="KsBloodDripsSystem"/>, <see cref="KsBloodPoolSystem"/>) ask of it.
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

    public bool TryGetMark(EntityUid gridUid, DecalIndex decalIndex, [NotNullWhen(true)] out Decal? mark)
    {
        mark = null;
        return _chunkEntitySystem.TryGetChunk(gridUid, decalIndex.Chunk, out var chunkEntity) &&
               _decalChunkQuery.TryComp(chunkEntity.Value.Owner, out var decalChunkComponent) &&
               decalChunkComponent.Decals.TryGetValue(decalIndex.Id, out mark);
    }

    /// <summary>
    ///     Turns <paramref name="mark"/> into <paramref name="decalId"/>, all of it just spilled. Does nothing if it was
    ///         cleaned up, began to fade away or was changed in any other way since it was looked up.
    /// </summary>
    /// <param name="mark">The mark as it was last seen, and then as it has become.</param>
    public bool TryGrowMark(EntityUid gridUid, DecalIndex decalIndex, ref Decal mark, ProtoId<DecalPrototype> decalId)
    {
        // The id of a mark that is gone is soon given to another, so that it is there is not enough. Any change to a
        //      decal makes a new object of it.
        if (!TryGetMark(gridUid, decalIndex, out var currentMark) ||
            !ReferenceEquals(currentMark, mark) ||
            mark.KsDrying is not { IsFading: false })
            return false;

        return _decalSystem.KsGrowMark(gridUid, decalIndex, decalId, new KsBloodDrying(GameTiming.CurTime)) &&
               TryGetMark(gridUid, decalIndex, out mark!);
    }
}
