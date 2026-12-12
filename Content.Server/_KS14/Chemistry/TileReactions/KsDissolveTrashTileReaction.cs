using Content.Shared.Chemistry.Reaction;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Tag;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server._KS14.Chemistry.TileReactions;

/// <summary>
///     Dissolves the loose trash lying on a tile: every unanchored entity tagged as trash (spent casings, wrappers),
///         for <see cref="DissolveCost"/> of the reagent each, until the reagent runs out.
/// </summary>
[DataDefinition]
public sealed partial class KsDissolveTrashTileReaction : ITileReaction
{
    private static readonly ProtoId<TagPrototype> TrashTag = "Trash";

    /// <summary>
    ///     How much of the reagent dissolving one item costs.
    /// </summary>
    [DataField]
    public FixedPoint2 DissolveCost = FixedPoint2.New(1);

    [DataField]
    public SoundSpecifier DissolveSound = new SoundPathSpecifier("/Audio/Effects/Chemistry/bubbles.ogg");

    public FixedPoint2 TileReact(TileRef tile,
        ReagentPrototype reagent,
        FixedPoint2 reactVolume,
        IEntityManager entityManager,
        List<ReagentData>? data)
    {
        if (reactVolume < DissolveCost)
            return FixedPoint2.Zero;

        var lookupSystem = entityManager.System<EntityLookupSystem>();
        var tagSystem = entityManager.System<TagSystem>();
        var audioSystem = entityManager.System<SharedAudioSystem>();
        var transformQuery = entityManager.GetEntityQuery<TransformComponent>();

        var used = FixedPoint2.Zero;
        var dissolved = new List<EntityUid>();
        foreach (var uid in lookupSystem.GetLocalEntitiesIntersecting(tile, 0f))
        {
            if (used + DissolveCost > reactVolume)
                break;

            if (!tagSystem.HasTag(uid, TrashTag) ||
                !transformQuery.TryGetComponent(uid, out var transform) ||
                transform.Anchored)
                continue;

            dissolved.Add(uid);
            used += DissolveCost;
        }

        foreach (var uid in dissolved)
        {
            audioSystem.PlayPvs(DissolveSound, uid);
            entityManager.QueueDeleteEntity(uid);
        }

        return used;
    }
}
