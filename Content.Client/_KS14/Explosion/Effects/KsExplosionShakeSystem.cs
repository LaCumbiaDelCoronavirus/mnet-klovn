using System.Numerics;
using Content.Client._KS14.Camera;
using Content.Shared._KS14.Explosion.Visuals;
using Robust.Client.Player;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     How hard an explosion shakes the local player's camera. The server's single kick away from it comes on top.
/// </summary>
public sealed partial class KsExplosionShakeSystem : EntitySystem
{
    [Dependency] private IPlayerManager _playerManager = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private KsScreenShakeSystem _screenShakeSystem = default!;

    /// <summary>
    ///     The rumble of a big explosion too far away to shake the camera properly.
    /// </summary>
    private const float FarTrauma = 0.15f;

    public void Shake(Entity<KsExplosionEffectComponent> effect)
    {
        if (_playerManager.LocalEntity is not { } playerUid)
            return;

        var playerCoordinates = _transformSystem.GetMapCoordinates(playerUid);
        var effectCoordinates = _transformSystem.GetMapCoordinates(effect.Owner);
        if (playerCoordinates.MapId != effectCoordinates.MapId)
            return;

        var distance = Vector2.Distance(playerCoordinates.Position, effectCoordinates.Position);
        _screenShakeSystem.AddTrauma(GetTrauma(distance, effect.Comp.Rings, effect.Comp.Tier) * effect.Comp.Visuals.Shake);
    }

    /// <summary>
    ///     The trauma at <paramref name="distance"/> tiles from an explosion.
    /// </summary>
    public static float GetTrauma(float distance, int rings, KsExplosionTier tier)
    {
        var nearRange = 2f * rings + 4f;
        var near = MathF.Min(1f, 0.35f + 0.05f * rings) * MathF.Max(0f, 1f - distance / nearRange);
        var far = tier >= KsExplosionTier.Normal && distance <= 5f * rings ? FarTrauma : 0f;
        return MathF.Max(near, far);
    }
}
