using Content.Server._KS14.Decals;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Explosion;
using Content.Shared.Explosion.Components;
using Robust.Shared.Map.Components;
using Robust.Shared.Random;

namespace Content.Server.Explosion.EntitySystems;

// The scorch marks an explosion leaves on the floor.
public sealed partial class ExplosionSystem
{
    [Dependency] private KsDecalOnSpawnSystem _ksDecalOnSpawnSystem = default!;

    /// <summary>
    ///     The most small burn marks one explosion leaves, besides the large one where it went off.
    /// </summary>
    public const int KsMaxBurnMarks = 20;

    /// <summary>
    ///     The chance of a burn mark on a tile where it went off, falling off to none at
    ///         <see cref="KsBurnReach"/> of its rings.
    /// </summary>
    private const float KsBurnChance = 0.6f;

    private const float KsBurnReach = 0.5f;

    /// <summary>
    ///     How near, in metres, an older large scorch mark keeps another from being added.
    /// </summary>
    private const float KsScorchSpacing = 1.5f;

    private void KsScorch(EntityUid visualUid)
    {
        if (!_cfg.GetCVar(KsCCVars.ExplosionScorch) ||
            !TryComp<ExplosionVisualsComponent>(visualUid, out var visualsComponent) ||
            !ProtoMan.TryIndex<ExplosionPrototype>(visualsComponent.ExplosionType, out var explosionPrototype) ||
            !ProtoMan.TryIndex(explosionPrototype.KsVisuals, out var visuals) ||
            visuals.ScorchTag is not { } scorchTag)
            return;

        var rings = visualsComponent.Intensity.Count;
        if (visuals.GetTier(rings) >= KsExplosionTier.Small &&
            _map.TryFindGridAt(visualsComponent.Epicenter, out var epicenterGridUid, out var epicenterGridComponent))
        {
            var epicenterTile = _map.CoordinatesToTile(epicenterGridUid, epicenterGridComponent, visualsComponent.Epicenter);
            _ksDecalOnSpawnSystem.TryAddLargeDecal(epicenterGridUid, epicenterTile, scorchTag, KsScorchSpacing);
        }

        var reach = rings * KsBurnReach;
        var candidates = new List<(EntityUid GridUid, Vector2i Tile, float Chance)>();
        foreach (var (gridUid, tilesByRing) in visualsComponent.Tiles)
        {
            if (!HasComp<MapGridComponent>(gridUid))
                continue;

            foreach (var (ring, tiles) in tilesByRing)
            {
                if (ring >= reach)
                    continue;

                foreach (var tile in tiles)
                    candidates.Add((gridUid, tile, KsBurnChance * (1f - ring / reach)));
            }
        }

        // Shuffled, so that the limit doesn't cut off one side.
        _robustRandom.Shuffle(candidates);

        var marks = 0;
        foreach (var (gridUid, tile, chance) in candidates)
        {
            if (marks >= KsMaxBurnMarks)
                return;

            if (_robustRandom.Prob(chance) && _ksDecalOnSpawnSystem.TryAddBurnDecal(gridUid, tile))
                marks++;
        }
    }
}
