using System.Numerics;
using Content.Shared.Decals;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Shared._KS14.BloodSpray;

/// <summary>
///     Puts marks of blood on the floor: decals that dry (<see cref="KsBloodDrying"/>), and of which the server only keeps
///         so many, the oldest fading away to make room.
/// </summary>
public abstract partial class KsSharedBloodMarksSystem : EntitySystem
{
    [Dependency] protected IGameTiming GameTiming = default!;
    [Dependency] private SharedDecalSystem _decalSystem = default!;

    /// <summary>
    ///     From the corner a decal's coordinates are of to its middle, for one a tile wide.
    /// </summary>
    protected static readonly Vector2 DecalOffset = Vector2.One / 2;

    /// <summary>
    ///     Marks the floor at <paramref name="coordinates"/> with blood just spilled, unless there is none there.
    /// </summary>
    /// <param name="decalId">A decal that dries (<see cref="DecalPrototype.KsDries"/>).</param>
    /// <param name="coordinates">The middle of the mark, relative to the grid it is on.</param>
    /// <param name="bloodColor">The blood's own colour. What it looks like follows from how dry it is.</param>
    /// <param name="kept">Whether this is for the hit of a client's kept copy of its own shot (<see cref="BloodSpraySystem.BeginHit"/>).</param>
    /// <param name="size">How wide the decal's sprite is, in tiles.</param>
    /// <returns>The decal. Null if there is no floor there, or for a kept copy's.</returns>
    public DecalIndex? AddMark(ProtoId<DecalPrototype> decalId, EntityCoordinates coordinates, Color bloodColor, Angle rotation, bool kept = false, float size = 1f)
    {
        var decal = new Decal(coordinates.Position - DecalOffset * size, decalId, bloodColor, rotation, zIndex: 0, cleanable: true)
        {
            KsDrying = new KsBloodDrying(GameTiming.CurTime),
        };

        // A kept copy's hit is never run again, so a decal written into the networked chunk would be gone with the
        //      next state: it is kept apart from it until the server's arrives.
        if (kept)
        {
            _decalSystem.KsAddKeptPredictedDecal(decal, coordinates);
            return null;
        }

        if (!_decalSystem.TryAddDecal(decal, coordinates, out var decalIndex))
            return null;

        OnMarkAdded(coordinates.EntityId, decalIndex);
        return decalIndex;
    }

    protected virtual void OnMarkAdded(EntityUid gridUid, DecalIndex decalIndex)
    {
    }
}
