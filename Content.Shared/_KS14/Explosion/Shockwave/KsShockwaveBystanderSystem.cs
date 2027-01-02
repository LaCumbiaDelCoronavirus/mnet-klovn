using System.Numerics;
using Content.Shared._KS14.CCVar;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Shared._KS14.Explosion.Shockwave;

/// <summary>
///     Finds what is just outside an explosion's blast, and says when its shockwave gets there and how hard it hits. What
///         that does to each is up to the caller.
/// </summary>
public sealed partial class KsShockwaveBystanderSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private EntityLookupSystem _entityLookupSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;

    /// <summary>
    ///     The shortest reach, in metres, that is not taken as none.
    /// </summary>
    private const float MinReach = 0.01f;

    private float _reachShare;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, KsCCVars.ExplosionShockwavePushReach, value => _reachShare = Math.Clamp(value, 0f, 1f), invokeImmediately: true);
    }

    private float GetReach(KsShockwaveCurve curve) => curve.Reach * _reachShare;

    /// <summary>
    ///     Everything with a <typeparamref name="T"/> that the wave is strong enough to move where it is, in no container,
    ///         and on no tile of <paramref name="blastArea"/>. Nearest first. Walls are not looked at.
    /// </summary>
    /// <param name="max">The most there can be. The furthest are left out.</param>
    /// <param name="filter">What else has to be true of each.</param>
    public List<EntityUid> Find<T>(
        MapCoordinates epicenter,
        KsShockwaveCurve curve,
        KsBlastArea blastArea,
        int max,
        Func<EntityUid, bool>? filter = null) where T : IComponent
    {
        var uids = new List<EntityUid>();
        var reach = GetReach(curve);
        if (reach < MinReach)
            return uids;

        var bystanders = new List<(EntityUid Uid, float DistanceSquared)>();
        foreach (var (uid, _) in _entityLookupSystem.GetEntitiesInRange<T>(epicenter, reach, LookupFlags.Dynamic | LookupFlags.Sundries | LookupFlags.Approximate))
        {
            if (filter?.Invoke(uid) != false && !IsCovered(blastArea, uid))
                bystanders.Add((uid, Vector2.DistanceSquared(_transformSystem.GetWorldPosition(uid), epicenter.Position)));
        }

        bystanders.Sort((a, b) => a.DistanceSquared.CompareTo(b.DistanceSquared));
        for (var i = 0; i < bystanders.Count && i < max; i++)
            uids.Add(bystanders[i].Uid);

        return uids;
    }

    private bool IsCovered(KsBlastArea blastArea, EntityUid uid)
    {
        var bounds = _entityLookupSystem.GetWorldAABB(uid);
        if (Transform(uid).GridUid is not { } gridUid || !_gridQuery.TryComp(gridUid, out var gridComponent))
            return blastArea.CoversInSpace(bounds);

        return blastArea.CoversOnGrid(gridUid, gridComponent.TileSize, _transformSystem.GetInvWorldMatrix(gridUid).TransformBox(bounds));
    }

    /// <summary>
    ///     Those of <paramref name="bystanders"/> that <paramref name="front"/> ran over, and that still exist.
    /// </summary>
    public List<KsShockwaveHit> GetHits(List<EntityUid> bystanders, MapId mapId, in KsShockwaveFront front)
    {
        var hits = new List<KsShockwaveHit>();
        foreach (var uid in bystanders)
        {
            if (TerminatingOrDeleted(uid))
                continue;

            var coordinates = _transformSystem.GetMapCoordinates(uid);
            if (coordinates.MapId != mapId || !front.TryCross(coordinates.Position, out var direction, out _))
                continue;

            var strength = front.Curve.GetStrength(Vector2.Distance(coordinates.Position, front.Center), GetReach(front.Curve));
            hits.Add(new KsShockwaveHit(uid, direction, strength));
        }

        return hits;
    }
}

/// <param name="Direction">Away from the blast.</param>
/// <param name="Strength">How hard the wave hit it: 1 near a blast of five rings, and nothing where it stops moving things.</param>
public readonly record struct KsShockwaveHit(EntityUid Uid, Vector2 Direction, float Strength);
