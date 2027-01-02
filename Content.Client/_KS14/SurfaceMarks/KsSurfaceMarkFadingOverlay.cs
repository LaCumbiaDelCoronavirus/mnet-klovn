using Content.Client._KS14.ArcVisibility;
using Content.Client._KS14.Graphics;
using Robust.Client.Graphics;
using Robust.Shared.Enums;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Draws nothing: has <see cref="KsSurfaceMarkFadingSystem"/> fade the marks for a viewport right before it draws its
///         entities, marks and all.
/// </summary>
public sealed partial class KsSurfaceMarkFadingOverlay : Overlay
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private ArcVisibilitySystem _arcVisibilitySystem = default!;
    [Dependency] private KsSurfaceMarkFadingSystem _surfaceMarkFadingSystem = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceBelowEntities;

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        return _entityManager.KsAnyOnMap<KsSurfaceMarksComponent>(args.MapId);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var fades = _arcVisibilitySystem.TryGetFadingEyeState(args.Viewport, out var eyeState);
        _surfaceMarkFadingSystem.FadeMarks(args.MapId, args.WorldAABB, fades ? eyeState : null);
    }
}
