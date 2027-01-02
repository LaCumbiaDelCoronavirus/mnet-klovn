using Content.Client._KS14.HitReaction;
using Content.Client.Effects;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared.Mobs.Components;
using Robust.Shared.Map;

namespace Content.Client._KS14.Explosion.Shockwave;

/// <summary>
///     Jolts the mobs just outside an explosion's blast as its shockwave gets to them. Only what is drawn of them moves.
/// </summary>
public sealed partial class KsShockwaveJoltSystem : EntitySystem
{
    [Dependency] private KsHitJoltSystem _hitJoltSystem = default!;
    [Dependency] private KsShockwaveBystanderSystem _bystanderSystem = default!;

    /// <summary>
    ///     The most mobs one wave jolts: the nearest ones.
    /// </summary>
    private const int MaxJolted = 32;

    /// <summary>
    ///     How much further a wave at full strength knocks a mob than the weakest hit does.
    /// </summary>
    private const float JoltScale = 4f;

    /// <summary>
    ///     The mobs that a wave may jolt. Those on <paramref name="blastArea"/> are left to what the blast does to them.
    /// </summary>
    public List<EntityUid> FindMobs(MapCoordinates epicenter, KsShockwaveCurve curve, KsBlastArea blastArea)
    {
        return _bystanderSystem.Find<MobStateComponent>(epicenter, curve, blastArea, MaxJolted);
    }

    /// <summary>
    ///     Jolts those of <paramref name="mobs"/> that <paramref name="front"/> ran over.
    /// </summary>
    public void Jolt(List<EntityUid> mobs, MapId mapId, in KsShockwaveFront front)
    {
        foreach (var hit in _bystanderSystem.GetHits(mobs, mapId, front))
        {
            if (!IsDisguised(hit.Uid))
                _hitJoltSystem.Jolt(hit.Uid, hit.Direction, damage: 0f, JoltScale * hit.Strength);
        }
    }

    /// <summary>
    ///     Whether it is drawn as something else, which a jolt would give away.
    /// </summary>
    private bool IsDisguised(EntityUid mobUid)
    {
        var targetEv = new GetFlashEffectTargetEvent(mobUid);
        RaiseLocalEvent(mobUid, ref targetEv);
        return targetEv.Target != mobUid;
    }
}
