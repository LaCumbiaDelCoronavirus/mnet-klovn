using Content.Server.Decals;
using Content.Shared._KS14.BloodSpray;
using Content.Shared._KS14.CCVar;
using Content.Shared.Decals;
using Robust.Shared.Configuration;
using Robust.Shared.GameStates;

namespace Content.Server._KS14.BloodSpray;

/// <summary>
///     Keeps the marks of blood on each chunk of floor within <see cref="KsCCVars.BloodMarksMax"/>: the oldest past that
///         fades away on every client, and is then removed.
/// </summary>
public sealed partial class KsBloodMarksSystem : KsSharedBloodMarksSystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private DecalSystem _decalSystem = default!;
    [Dependency] private ChunkEntitySystem _chunkEntitySystem = default!;
    [Dependency] private EntityQuery<DecalChunkComponent> _decalChunkQuery = default!;

    private int _maxMarks;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_configurationManager, KsCCVars.BloodMarksMax, value => _maxMarks = value, invokeImmediately: true);
    }

    protected override void OnMarkAdded(EntityUid gridUid, DecalIndex decalIndex)
    {
        if (!_chunkEntitySystem.TryGetChunk(gridUid, decalIndex.Chunk, out var chunkEntity) ||
            !_decalChunkQuery.TryComp(chunkEntity.Value.Owner, out var decalChunkComponent))
            return;

        var marks = 0;
        (ushort Id, KsBloodDrying Drying)? oldest = null;
        foreach (var (id, decal) in decalChunkComponent.Decals)
        {
            if (decal.KsDrying is not { IsFading: false } drying)
                continue;

            marks++;
            if (oldest is not { } oldestMark || drying.SpilledAt < oldestMark.Drying.SpilledAt)
                oldest = (id, drying);
        }

        if (marks <= _maxMarks || oldest is not { } fadingMark)
            return;

        var fading = fadingMark.Drying.Fade(GameTiming.CurTime);
        _decalSystem.KsSetDrying(gridUid, new DecalIndex(decalIndex.Chunk, fadingMark.Id), fading);

        // Whichever began to fade first is gone first, so one already being waited for stays the next.
        if (!EnsureComp<KsFadingBloodMarksComponent>(chunkEntity.Value.Owner, out var fadingComponent))
            fadingComponent.NextGoneAt = fading.GoneAt!.Value;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        // Removing a chunk's last decal deletes the chunk, so nothing is removed until all are gone over.
        var goneMarks = new List<(EntityUid GridUid, DecalIndex Index)>();
        var now = GameTiming.CurTime;

        var query = EntityQueryEnumerator<KsFadingBloodMarksComponent, DecalChunkComponent, ChunkEntityComponent>();
        while (query.MoveNext(out var uid, out var fadingComponent, out var decalChunkComponent, out var chunkComponent))
        {
            if (fadingComponent.NextGoneAt > now)
                continue;

            TimeSpan? nextGoneAt = null;
            foreach (var (id, decal) in decalChunkComponent.Decals)
            {
                if (decal.KsDrying is not { GoneAt: { } goneAt })
                    continue;

                if (goneAt <= now)
                    goneMarks.Add((chunkComponent.Root, new DecalIndex(chunkComponent.Chunk, id)));
                else if (nextGoneAt == null || goneAt < nextGoneAt)
                    nextGoneAt = goneAt;
            }

            if (nextGoneAt is { } next)
                fadingComponent.NextGoneAt = next;
            else
                RemCompDeferred(uid, fadingComponent);
        }

        foreach (var (gridUid, index) in goneMarks)
            _decalSystem.RemoveDecal(gridUid, index);
    }
}
