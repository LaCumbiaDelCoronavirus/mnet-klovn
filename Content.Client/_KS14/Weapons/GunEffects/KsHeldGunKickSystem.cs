using System.Numerics;
using Content.Client._KS14.Sprite;
using Content.Shared.Hands;
using Content.Shared.Hands.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     Kicks a gun back in the hand of whoever fires it: thrown back along the shot at once, then eased forward again.
///         Only the gun's own layers on their sprite move.
/// </summary>
public sealed partial class KsHeldGunKickSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private KsSpriteFrameOffsetSystem _frameOffsetSystem = default!;
    [Dependency] private SharedHandsSystem _handsSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<GunComponent> _gunQuery = default!;
    [Dependency] private EntityQuery<HandsComponent> _handsQuery = default!;
    [Dependency] private EntityQuery<KsHeldGunKickComponent> _kickQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    private static readonly TimeSpan Duration = TimeSpan.FromSeconds(0.15);

    /// <summary>
    ///     How far back a gun goes that kicks the camera as much as most do, and the most and least that any does, in tiles.
    /// </summary>
    private const float BaseDistance = 2.5f / EyeManager.PixelsPerMeter;
    private const float MinDistance = 1f / EyeManager.PixelsPerMeter;
    private const float MaxDistance = 5f / EyeManager.PixelsPerMeter;

    /// <summary>
    ///     Kicks a gun, if it is in someone's hand.
    /// </summary>
    /// <param name="shotAngle">Which way the shot went, in the world.</param>
    public void Kick(EntityUid gunUid, Angle shotAngle)
    {
        var holderUid = Transform(gunUid).ParentUid;
        if (!_gunQuery.TryComp(gunUid, out var gunComponent) ||
            !_handsQuery.TryComp(holderUid, out var handsComponent) ||
            !_handsSystem.IsHolding((holderUid, handsComponent), gunUid, out var handId) ||
            !_handsSystem.TryGetHand((holderUid, handsComponent), handId, out var hand))
            return;

        var revealedLayers = handsComponent.RevealedLayers;
        if (!revealedLayers.TryGetValue(hand.Value.Location, out var layers))
            return;

        if (!_kickQuery.TryComp(gunUid, out var kickComponent) || kickComponent.LifeStage > ComponentLifeStage.Running)
        {
            kickComponent = new KsHeldGunKickComponent();
            AddComp(gunUid, kickComponent, overwrite: true);
            TakeLayers(kickComponent, holderUid, layers);
        }

        kickComponent.ShotAngle = shotAngle;
        kickComponent.Distance = Math.Clamp(BaseDistance * gunComponent.CameraRecoilScalarModified, MinDistance, MaxDistance);
        kickComponent.Age = 0f;
    }

    /// <summary>
    ///     The layers are made anew whenever the gun's look changes, and are gone once it leaves the hand.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnHeldVisualsUpdated(Entity<KsHeldGunKickComponent> entity, ref HeldVisualsUpdatedEvent args)
    {
        TakeLayers(entity.Comp, args.User, args.RevealedLayers);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<KsHeldGunKickComponent> entity, ref ComponentShutdown args)
    {
        MoveLayers(entity.Comp, Vector2.Zero);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<KsHeldGunKickComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            if (component.LifeStage > ComponentLifeStage.Running)
                continue;

            var left = 1f - component.Age / (float)Duration.TotalSeconds;
            component.Age += frameTime;

            if (left > 0f)
                MoveLayers(component, GetOffset(component, left * left));
            else
                RemCompDeferred(uid, component);
        }
    }

    /// <summary>
    ///     How far a kicked gun is from where it rests, in its layers' own frame.
    /// </summary>
    private Vector2 GetOffset(KsHeldGunKickComponent component, float strength)
    {
        if (!_spriteQuery.TryComp(component.HolderUid, out var spriteComponent))
            return Vector2.Zero;

        var eyeRotation = _eyeManager.CurrentEye.Rotation;
        var onScreen = -(component.ShotAngle + eyeRotation).ToVec() * component.Distance * strength;
        var inSprite = _frameOffsetSystem.GetScreenOffset((component.HolderUid, spriteComponent, Transform(component.HolderUid)), onScreen, eyeRotation);

        // The layers turn with the sprite, as when its owner lies down
        return (-spriteComponent.Rotation).RotateVec(inSprite);
    }

    private void TakeLayers(KsHeldGunKickComponent component, EntityUid holderUid, HashSet<string> layers)
    {
        component.HolderUid = holderUid;
        component.RestingOffsets.Clear();

        foreach (var key in layers)
        {
            if (_spriteSystem.TryGetLayer(holderUid, key, out var layer, logMissing: false))
                component.RestingOffsets[key] = layer.Offset;
        }
    }

    private void MoveLayers(KsHeldGunKickComponent component, Vector2 offset)
    {
        foreach (var (key, restingOffset) in component.RestingOffsets)
        {
            if (_spriteSystem.TryGetLayer(component.HolderUid, key, out var layer, logMissing: false))
                _spriteSystem.LayerSetOffset(layer, restingOffset + offset);
        }
    }
}
