using System.Numerics;
using Content.Shared._KS14.HitReaction;
using Content.Shared.Camera;
using Robust.Client.Player;

namespace Content.Client._KS14.HitReaction;

/// <summary>
///     Kicks the camera of a player who lands a melee hit, or takes one, the way the blow went.
///         <see cref="SharedCameraRecoilSystem.KickCamera"/> scales it by the screen shake intensity setting.
/// </summary>
public sealed partial class KsMeleeCameraKickSystem : EntitySystem
{
    // In metres, at FullKickDamage and above.
    private const float AttackerLightKick = 0.06f;
    private const float AttackerHeavyKick = 0.13f;
    private const float VictimLightKick = 0.14f;
    private const float VictimHeavyKick = 0.28f;

    private const float FullKickDamage = 25f;

    /// <summary>
    ///     What a hit that did next to nothing kicks by, as a share of the full kick.
    /// </summary>
    private const float MinKickShare = 0.4f;

    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private SharedCameraRecoilSystem _cameraRecoilSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;

    public void Kick(KsMeleeHit hit)
    {
        if (_playerManager.LocalEntity is not { } localUid)
            return;

        if (localUid == hit.Attacker)
            Kick(localUid, GetSummedDirection(hit), hit.Damage, hit.Heavy ? AttackerHeavyKick : AttackerLightKick);
        else if (hit.Targets.Contains(localUid))
            Kick(localUid, GetDirection(hit.Attacker, localUid), hit.Damage, hit.Heavy ? VictimHeavyKick : VictimLightKick);
    }

    private void Kick(EntityUid localUid, Vector2 direction, float damage, float strength)
    {
        if (direction.LengthSquared() <= 0.0001f)
            return;

        var share = float.Lerp(MinKickShare, 1f, Math.Clamp(damage / FullKickDamage, 0f, 1f));
        _cameraRecoilSystem.KickCamera(localUid, direction.Normalized() * strength * share);
    }

    private Vector2 GetSummedDirection(KsMeleeHit hit)
    {
        var sum = Vector2.Zero;
        foreach (var targetUid in hit.Targets)
        {
            sum += GetDirection(hit.Attacker, targetUid);
        }

        return sum;
    }

    private Vector2 GetDirection(EntityUid fromUid, EntityUid toUid)
    {
        return _transformSystem.GetWorldPosition(toUid) - _transformSystem.GetWorldPosition(fromUid);
    }
}
