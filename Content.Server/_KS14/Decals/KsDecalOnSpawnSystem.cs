using System.Numerics;
using Content.Server.Decals;
using Content.Shared._KS14.Decals;
using Content.Shared.Decals;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Server._KS14.Decals;

/// <summary>
///     Adds a random decal of a tag to a tile, up to a limit: for <see cref="KsDecalOnSpawnComponent"/>, for the burn
///         marks a hotspot leaves (<c>AtmosphereSystem.ProcessHotspot</c>), and for explosions' scorch marks.
/// </summary>
public sealed partial class KsDecalOnSpawnSystem : EntitySystem
{
    [Dependency] private DecalSystem _decalSystem = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;

    /// <summary>
    ///     The ids of the decal prototypes with each tag asked for so far.
    /// </summary>
    private readonly Dictionary<string, string[]> _decalsByTag = new();

    [SubscribeLocalEvent]
    private void OnMapInit(Entity<KsDecalOnSpawnComponent> entity, ref MapInitEvent args)
    {
        var transformComponent = Transform(entity);
        if (transformComponent.GridUid is not { } gridUid ||
            !TryComp<MapGridComponent>(gridUid, out var gridComponent))
            return;

        var tile = _mapSystem.CoordinatesToTile(gridUid, gridComponent, transformComponent.Coordinates);
        TryAddTaggedDecal(gridUid, tile, entity.Comp.Tag, entity.Comp.MaxDecals);
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<DecalPrototype>())
            _decalsByTag.Clear();
    }

    /// <summary>
    ///     Adds a scorch mark to a tile, as a full tile fire does, unless it already has
    ///         <see cref="KsDecalTags.DefaultMaxDecals"/>.
    /// </summary>
    public bool TryAddBurnDecal(EntityUid gridUid, Vector2i tile)
    {
        return TryAddTaggedDecal(gridUid, tile, KsDecalTags.Burnt, KsDecalTags.DefaultMaxDecals);
    }

    /// <summary>
    ///     Adds a random cleanable decal with <paramref name="tag"/> to a tile, unless it already has
    ///         <paramref name="maxDecals"/> decals with that tag.
    /// </summary>
    /// <returns>Whether a decal was added.</returns>
    public bool TryAddTaggedDecal(EntityUid gridUid, Vector2i tile, string tag, int maxDecals)
    {
        var decalIds = GetDecalIds(tag);
        if (decalIds.Length == 0)
            return false;

        var taggedDecals = 0;
        foreach (var (_, decal) in _decalSystem.GetDecalsInRange(gridUid, tile))
        {
            if (Array.IndexOf(decalIds, decal.Id) == -1)
                continue;

            if (++taggedDecals >= maxDecals)
                return false;
        }

        return _decalSystem.TryAddDecal(decalIds[_random.Next(decalIds.Length)],
            new EntityCoordinates(gridUid, tile),
            out _,
            cleanable: true);
    }

    /// <summary>
    ///     Adds a random cleanable decal with <paramref name="tag"/>, two tiles wide, centred on a tile, unless the middle
    ///         of another is within <paramref name="spacing"/> metres.
    /// </summary>
    /// <returns>Whether a decal was added.</returns>
    public bool TryAddLargeDecal(EntityUid gridUid, Vector2i tile, string tag, float spacing)
    {
        var decalIds = GetDecalIds(tag);
        if (decalIds.Length == 0)
            return false;

        // A decal is placed by its south-west corner.
        var centre = tile + Vector2Helpers.Half;
        var corner = centre - Vector2.One;
        var bounds = Box2.CenteredAround(corner, new Vector2(spacing * 2f));
        foreach (var (_, decal) in _decalSystem.GetDecalsIntersecting(gridUid, bounds))
        {
            if (Array.IndexOf(decalIds, decal.Id) != -1 && Vector2.Distance(decal.Coordinates, corner) <= spacing)
                return false;
        }

        // The tile is checked at the middle, not at the corner.
        return _decalSystem.TryAddDecal(
            new Decal(corner, decalIds[_random.Next(decalIds.Length)], null, Angle.Zero, 0, cleanable: true),
            new EntityCoordinates(gridUid, centre),
            out _);
    }

    private string[] GetDecalIds(string tag)
    {
        if (_decalsByTag.TryGetValue(tag, out var decalIds))
            return decalIds;

        var matchingIds = new List<string>();
        foreach (var decalPrototype in ProtoMan.EnumeratePrototypes<DecalPrototype>())
        {
            if (decalPrototype.Tags.Contains(tag))
                matchingIds.Add(decalPrototype.ID);
        }

        decalIds = matchingIds.ToArray();
        _decalsByTag[tag] = decalIds;
        return decalIds;
    }
}
