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
    ///     From the middle of a decal to the corner its coordinates are of.
    /// </summary>
    private static readonly Vector2 DecalOffset = Vector2.One / 2;

    /// <summary>
    ///     Marks the floor at <paramref name="coordinates"/> with blood just spilled, unless there is none there.
    /// </summary>
    /// <param name="decalId">A decal that dries (<see cref="DecalPrototype.KsDries"/>).</param>
    /// <param name="coordinates">The middle of the mark, relative to the grid it is on.</param>
    /// <param name="bloodColor">The blood's own colour. What it looks like follows from how dry it is.</param>
    /// <param name="kept">Whether this is for the hit of a client's kept copy of its own shot (<see cref="BloodSpraySystem.BeginHit"/>).</param>
    public void AddMark(ProtoId<DecalPrototype> decalId, EntityCoordinates coordinates, Color bloodColor, Angle rotation, bool kept = false)
    {
        var decal = new Decal(coordinates.Position - DecalOffset, decalId, bloodColor, rotation, zIndex: 0, cleanable: true)
        {
            KsDrying = new KsBloodDrying(GameTiming.CurTime),
        };

        // A kept copy's hit is never run again, so a decal written into the networked chunk would be gone with the
        //      next state: it is kept apart from it until the server's arrives.
        if (kept)
            _decalSystem.KsAddKeptPredictedDecal(decal, coordinates);
        else if (_decalSystem.TryAddDecal(decal, coordinates, out var decalIndex))
            OnMarkAdded(coordinates.EntityId, decalIndex);
    }

    protected virtual void OnMarkAdded(EntityUid gridUid, DecalIndex decalIndex)
    {
    }
}
