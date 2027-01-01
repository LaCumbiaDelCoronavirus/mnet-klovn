using System.Numerics;
using Content.Client._KS14.Sprite;
using Content.Client._KS14.SpriteDepth;
using Content.Client._KS14.Standing;
using Content.Client.DamageState;
using Content.Shared._KS14.Despawn;
using Content.Shared.Weapons.Ranged.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Timing;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     Shows a casing tumbling out of the gun, over whoever fired, to where it lies, with a small bounce as it lands. Only
///         its sprite moves: the casing itself is where it lands all along.
/// </summary>
public sealed partial class KsCasingFlightSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private KsDrawDepthSystem _drawDepthSystem = default!;
    [Dependency] private KsSpriteFrameOffsetSystem _frameOffsetSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<CartridgeAmmoComponent> _cartridgeQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    /// <summary>
    ///     From leaving the gun to lying still, the bounce included.
    /// </summary>
    public static readonly TimeSpan Duration = TimeSpan.FromSeconds(0.55);

    /// <summary>
    ///     The part of the flight at which it first hits the floor. The rest is the bounce.
    /// </summary>
    private const float FirstLanding = 0.65f;

    /// <summary>
    ///     How far up the screen it goes, in tiles, before it first lands and after.
    /// </summary>
    private const float ArcHeight = 0.5f;
    private const float BounceHeight = 0.1f;

    private const float Turns = 2f;

    public override void Initialize()
    {
        base.Initialize();
        UpdatesBefore.Add(typeof(KsSpriteFrameOffsetApplySystem));
    }

    /// <summary>
    ///     How high a casing is, in tiles, at a point of its flight from 0 to 1.
    /// </summary>
    public static float GetHeight(float progress)
    {
        return progress < FirstLanding
            ? Arc(progress / FirstLanding) * ArcHeight
            : Arc((progress - FirstLanding) / (1f - FirstLanding)) * BounceHeight;

        static float Arc(float along) => 4f * along * (1f - along);
    }

    // A predicted shot's; anyone else's comes with the cartridge's state
    [SubscribeLocalEvent]
    private void OnCartridgeEjected(ref KsCartridgeEjectedEvent args)
    {
        if (_cartridgeQuery.TryComp(args.Cartridge, out var cartridgeComponent))
            TryStart((args.Cartridge, cartridgeComponent));
    }

    [SubscribeLocalEvent]
    private void OnCartridgeState(Entity<CartridgeAmmoComponent> entity, ref AfterAutoHandleStateEvent args)
    {
        TryStart(entity);
    }

    private void TryStart(Entity<CartridgeAmmoComponent> entity)
    {
        // Long over for one that only now came into view
        if (GetProgress(entity.Comp, _gameTiming.CurTime) is null or >= 1f ||
            HasComp<KsCasingFlightComponent>(entity) ||
            !_spriteQuery.TryComp(entity, out var spriteComponent))
            return;

        AddComp(entity, new KsCasingFlightComponent { RestingRotation = spriteComponent.Rotation });
        _drawDepthSystem.Refresh((entity, spriteComponent));
    }

    [SubscribeLocalEvent]
    private void OnGetDrawDepth(Entity<KsCasingFlightComponent> entity, ref KsGetDrawDepthEvent args)
    {
        if (entity.Comp.LifeStage <= ComponentLifeStage.Running)
            args.RaiseTo((int)DrawDepth.OverMobs);
    }

    // Appearance handlers save and restore draw depths, so the casing's is laid again after them
    [SubscribeLocalEvent(after: [typeof(DamageStateVisualizerSystem), typeof(KsDownedDrawDepthSystem)])]
    private void OnAppearanceChange(Entity<KsCasingFlightComponent> entity, ref AppearanceChangeEvent args)
    {
        _drawDepthSystem.Refresh((entity.Owner, args.Sprite));
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<KsCasingFlightComponent> entity, ref ComponentShutdown args)
    {
        _frameOffsetSystem.SetContribution(entity, KsSpriteFrameOffset.CasingFlight, Vector2.Zero);
        _drawDepthSystem.Refresh(entity.Owner);

        if (_spriteQuery.TryComp(entity, out var spriteComponent))
            _spriteSystem.SetRotation((entity, spriteComponent), entity.Comp.RestingRotation);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var curTime = _gameTiming.CurTime + _gameTiming.TickRemainder;
        var query = EntityQueryEnumerator<KsCasingFlightComponent, CartridgeAmmoComponent, SpriteComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var flightComponent, out var cartridgeComponent, out var spriteComponent, out var transformComponent))
        {
            if (flightComponent.LifeStage > ComponentLifeStage.Running)
                continue;

            if (GetProgress(cartridgeComponent, curTime) is { } progress and < 1f)
                Pose((uid, spriteComponent, transformComponent), flightComponent, cartridgeComponent.KsEjectedFrom, progress);
            else
                RemCompDeferred(uid, flightComponent);
        }
    }

    private void Pose(Entity<SpriteComponent, TransformComponent> entity, KsCasingFlightComponent flightComponent, Vector2 from, float progress)
    {
        var eyeRotation = _eyeManager.CurrentEye.Rotation;
        var left = 1f - progress;

        var offset = eyeRotation.RotateVec(from) * left;
        var spin = Angle.FromDegrees(360f * Turns * left * left * (offset.X > 0f ? 1f : -1f));
        offset.Y += GetHeight(progress);

        _frameOffsetSystem.SetContribution(
            entity,
            KsSpriteFrameOffset.CasingFlight,
            _frameOffsetSystem.GetScreenOffset(entity, offset, eyeRotation));
        _spriteSystem.SetRotation((entity, entity.Comp1), flightComponent.RestingRotation + spin);
    }

    /// <summary>
    ///     How far along its flight a casing is, from 0, or null if no gun threw it out.
    /// </summary>
    private static float? GetProgress(CartridgeAmmoComponent cartridgeComponent, TimeSpan time)
    {
        return cartridgeComponent.KsEjectedAt is { } ejectedAt
            ? Math.Max(0f, (float)((time - ejectedAt) / Duration))
            : null;
    }
}
