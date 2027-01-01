using System.Numerics;
using Content.Client._KS14.Graphics;
using Content.Shared._KS14.IoC;
using Content.Shared._KS14.Weapons.GunEffects;
using Content.Shared.Projectiles;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     Keeps the streaks behind projectiles that have a <see cref="KsTracerComponent"/>, which <see cref="KsTracerOverlay"/>
///         draws.
/// </summary>
public sealed partial class KsTracerSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private SystemCollectionHookManager _hookManager = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<EmbeddableProjectileComponent> _embeddableQuery = default!;

    private readonly List<KsTracerStreak> _streaks = new();

    /// <summary>
    ///     Every streak, those included that have nothing to draw yet.
    /// </summary>
    public IReadOnlyList<KsTracerStreak> Streaks => _streaks;

    public override void Initialize()
    {
        base.Initialize();

        UpdatesAfter.Add(typeof(TransformSystem)); // which smooths the projectiles' movement
        _hookManager.HookAction(OnDependenciesReady);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayManager.KsRemoveAndDisposeOverlay<KsTracerOverlay>();
    }

    private void OnDependenciesReady(IDependencyCollection dependencyCollection)
    {
        var overlay = new KsTracerOverlay();
        dependencyCollection.InjectDependencies(overlay, oneOff: true);
        _overlayManager.AddOverlay(overlay);
    }

    [SubscribeLocalEvent]
    private void OnStartup(Entity<KsTracerComponent> entity, ref ComponentStartup args)
    {
        if (entity.Comp.Color.A > 0f)
            _streaks.Add(new KsTracerStreak(entity, entity.Comp));
    }

    /// <summary>
    ///     A projectile is gone in the tick it hits, usually before it was ever drawn where it did. Its streak goes all the
    ///         way there.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnTerminating(Entity<KsTracerComponent> entity, ref EntityTerminatingEvent args)
    {
        foreach (var streak in _streaks)
        {
            if (streak.Projectile != entity.Owner)
                continue;

            var transformComponent = Transform(entity);
            if (streak.Points.Count > 0 && streak.Frame == transformComponent.ParentUid)
                streak.Extend(transformComponent.LocalPosition);

            streak.Projectile = null;
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        for (var i = _streaks.Count - 1; i >= 0; i--)
        {
            var streak = _streaks[i];
            streak.Fade(frameTime);

            if (streak.Projectile is { } stuckUid && _embeddableQuery.TryComp(stuckUid, out var embeddableComponent) && embeddableComponent.EmbeddedIntoUid != null)
                StopAt(streak, stuckUid);

            if (streak.Projectile is { } projectileUid && !Deleted(projectileUid))
                Follow(streak, projectileUid);
            else if (streak.Points.Count == 0)
                _streaks.RemoveAt(i);

            if (Deleted(streak.Frame))
                streak.Clear();
        }
    }

    /// <summary>
    ///     Draws a streak out to its projectile, if that can be seen: one out of view, or that the client shows its own copy
    ///         of instead, has none.
    /// </summary>
    private void Follow(KsTracerStreak streak, EntityUid projectileUid)
    {
        var transformComponent = Transform(projectileUid);
        if (!transformComponent.ParentUid.IsValid() ||
            !_spriteQuery.TryComp(projectileUid, out var spriteComponent) ||
            !spriteComponent.Visible)
            return;

        if (streak.Frame != transformComponent.ParentUid)
            ChangeFrame(streak, transformComponent.ParentUid);

        streak.Extend(transformComponent.LocalPosition);
    }

    /// <summary>
    ///     A projectile stuck in something stays, but no longer flies: drawing its streak out to it would keep the head
    ///         bright for as long as it is there. The streak reaches it once more and then only fades.
    /// </summary>
    private void StopAt(KsTracerStreak streak, EntityUid projectileUid)
    {
        // In the frame it already has: the tail shouldn't move and turn with whatever was hit.
        if (streak.Points.Count > 0 && !Deleted(streak.Frame))
        {
            var position = _transformSystem.GetWorldPosition(projectileUid);
            streak.Extend(Vector2.Transform(position, _transformSystem.GetInvWorldMatrix(streak.Frame)));
        }

        streak.Projectile = null;
    }

    private void ChangeFrame(KsTracerStreak streak, EntityUid frameUid)
    {
        if (streak.Points.Count > 0 && !Deleted(streak.Frame))
            streak.Transform(_transformSystem.GetWorldMatrix(streak.Frame) * _transformSystem.GetInvWorldMatrix(frameUid));

        streak.Frame = frameUid;
    }
}
