using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client._KS14.Graphics;
using Content.Shared._KS14.IoC;
using Content.Shared._KS14.PredictedSpawning;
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
    [Dependency] private KsSharedPredictedSpawnSystem _predictedSpawnSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<EmbeddableProjectileComponent> _embeddableQuery = default!;
    [Dependency] private EntityQuery<ProjectileComponent> _projectileQuery = default!;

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
    ///     A projectile hits between two frames, so it was never drawn where it did. Its streak goes all the way there.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnProjectileHit(Entity<KsTracerComponent> entity, ref ProjectileHitEvent args)
    {
        // A tick that is predicted again makes its hits again
        if (_predictedSpawnSystem.IsFirstTimePredicted(entity) && TryGetStreak(entity, out var streak))
            ExtendTo(streak, _transformSystem.GetWorldPosition(entity));
    }

    [SubscribeLocalEvent]
    private void OnTerminating(Entity<KsTracerComponent> entity, ref EntityTerminatingEvent args)
    {
        if (!TryGetStreak(entity, out var streak))
            return;

        // The tick a round is spent in still moves it on, by more than a tile, before it is gone: its streak ended at the hit
        var spent = _projectileQuery.TryComp(entity, out var projectileComponent) && projectileComponent.ProjectileSpent;
        if (!spent && Transform(entity).ParentUid == streak.Frame)
            ExtendTo(streak, _transformSystem.GetWorldPosition(entity));

        streak.Projectile = null;
    }

    private bool TryGetStreak(EntityUid projectileUid, [NotNullWhen(true)] out KsTracerStreak? streak)
    {
        streak = _streaks.Find(candidate => candidate.Projectile == projectileUid);
        return streak != null;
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
        ExtendTo(streak, _transformSystem.GetWorldPosition(projectileUid));
        streak.Projectile = null;
    }

    /// <summary>
    ///     Draws a streak out to a place in the world, in the frame it already has: the tail shouldn't move and turn with
    ///         whatever was hit. One that was never drawn stays so.
    /// </summary>
    private void ExtendTo(KsTracerStreak streak, Vector2 worldPosition)
    {
        if (streak.Points.Count > 0 && !Deleted(streak.Frame))
            streak.Extend(Vector2.Transform(worldPosition, _transformSystem.GetInvWorldMatrix(streak.Frame)));
    }

    private void ChangeFrame(KsTracerStreak streak, EntityUid frameUid)
    {
        if (streak.Points.Count > 0 && !Deleted(streak.Frame))
            streak.Transform(_transformSystem.GetWorldMatrix(streak.Frame) * _transformSystem.GetInvWorldMatrix(frameUid));

        streak.Frame = frameUid;
    }
}
