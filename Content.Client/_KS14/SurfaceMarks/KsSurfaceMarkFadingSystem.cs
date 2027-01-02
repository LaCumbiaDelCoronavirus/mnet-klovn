using Content.Client._KS14.ArcVisibility;
using Content.Client._KS14.Graphics;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.IoC;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Map;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Shows the marks on a surface only from the side they are on, as the stains on it are, and fades them out with age.
///         The one place that sets the colour of a mark's layer; whether the layer is visible is for
///         <see cref="KsSurfaceMarksSystem"/>, which hides the marks of an open door.
/// </summary>
/// <remarks>
///     Every viewport sees a surface from somewhere else but draws the same layers, so <see cref="KsSurfaceMarkFadingOverlay"/>
///         runs this again right before each draws its entities.
/// </remarks>
public sealed partial class KsSurfaceMarkFadingSystem : EntitySystem
{
    /// <summary>
    ///     How far outside the view, in metres, a surface's sprite can still reach into it.
    /// </summary>
    private const float CullMargin = 2f;

    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private SystemCollectionHookManager _systemCollectionHookManager = default!;
    [Dependency] private ArcVisibilitySystem _arcVisibilitySystem = default!;
    [Dependency] private KsSurfaceMarksSystem _surfaceMarksSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    /// <summary>
    ///     How wide an arc a mark is seen from: that of stains, which are on the same walls.
    /// </summary>
    private Angle _arc;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, KsCCVars.StainArcDegrees, degrees => _arc = Angle.FromDegrees(degrees), invokeImmediately: true);
        _systemCollectionHookManager.HookAction(OnDependenciesReady);
    }

    private void OnDependenciesReady(IDependencyCollection dependencyCollection)
    {
        var overlay = new KsSurfaceMarkFadingOverlay();
        dependencyCollection.InjectDependencies(overlay, oneOff: true);
        _overlayManager.AddOverlay(overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayManager.KsRemoveAndDisposeOverlay<KsSurfaceMarkFadingOverlay>();
    }

    /// <summary>
    ///     Fades every mark in view for one eye.
    /// </summary>
    /// <param name="eyeState">Null for an eye that sees every side of everything.</param>
    public void FadeMarks(MapId mapId, Box2 viewBounds, ArcVisibilityEyeState? eyeState)
    {
        viewBounds = viewBounds.Enlarged(CullMargin);

        var enumerator = EntityManager.KsEntitiesOnMap<KsSurfaceMarksComponent>(mapId);
        while (enumerator.MoveNext(out var uid, out var marksComponent, out var transformComponent))
        {
            // Those of an open door aren't drawn.
            if (marksComponent.Hidden ||
                !viewBounds.Contains(_transformSystem.GetWorldPosition(transformComponent)) ||
                !_spriteQuery.TryComp(uid, out var spriteComponent))
                continue;

            // What can be seen straight through, like a window, shows the marks on its far side too.
            var surfaceEyeState = _arcVisibilitySystem.IsOnOccludedTile(transformComponent) ? eyeState : null;
            FadeSurfaceMarks((uid, marksComponent, spriteComponent, transformComponent), surfaceEyeState);
        }
    }

    private void FadeSurfaceMarks(Entity<KsSurfaceMarksComponent, SpriteComponent, TransformComponent> surface, ArcVisibilityEyeState? eyeState)
    {
        var (worldPosition, worldRotation) = _transformSystem.GetWorldPositionRotation(surface.Comp3);
        foreach (var mark in surface.Comp1.Marks)
        {
            if (!_spriteSystem.TryGetLayer((surface, surface.Comp2), mark.LayerKey, out var layer, logMissing: false))
                continue;

            var alpha = _surfaceMarksSystem.GetAgeAlpha(mark);
            if (eyeState is { } state &&
                !_arcVisibilitySystem.TryGetArcAlpha(state, worldPosition, worldRotation, mark.Face, _arc, alpha, out alpha))
                alpha = 0f;

            _spriteSystem.LayerSetColor(layer, Color.White.WithAlpha(Math.Max(alpha, 0f)));
        }
    }
}
