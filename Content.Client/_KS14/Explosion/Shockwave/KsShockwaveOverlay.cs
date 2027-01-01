using System.Numerics;
using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Graphics;
using Content.Client._KS14.Portal;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using DependencyAttribute = Robust.Shared.IoC.DependencyAttribute;

namespace Content.Client._KS14.Explosion.Shockwave;

/// <summary>
///     Draws every explosion's wave of distorted air (<see cref="KsShockwaveComponent"/>). Each covers only its own ring,
///         so that several can be seen at once.
/// </summary>
/// <param name="shaders">
///     One for each wave there can be at once: parameters are read when the draws are flushed, so waves sharing a shader
///         would all be drawn as the last.
/// </param>
public sealed partial class KsShockwaveOverlay(ShaderInstance[] shaders) : Overlay
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<KsExplosionEffectComponent> _effectQuery = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpace;
    public override bool RequestScreenTexture => true;

    private readonly ShaderInstance[] _shaders = shaders;

    /// <summary>
    ///     This pass's visible waves: filled by <see cref="BeforeDraw"/> for the <see cref="Draw"/> right after it.
    /// </summary>
    private readonly List<VisibleWave> _visible = [];

    /// <param name="Extent">Half the width of <paramref name="Quad"/>: how far out the wave's outer edge is.</param>
    private readonly record struct VisibleWave(Box2 Quad, float Extent, float Thickness, KsShockwaveCurve.Sample Sample);

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _visible.Clear();

        // Not drawn into portal views: it distorts the screen texture, which in a portal pass is not this view.
        if (KsPortalRenderSystem.PassActive || args.Viewport.Eye == null)
            return false;

        var enumerator = _entityManager.KsEntitiesOnMap<KsShockwaveComponent>(args.MapId);
        while (_visible.Count < _shaders.Length && enumerator.MoveNext(out var uid, out var component, out var transformComponent))
        {
            if (!_effectQuery.TryComp(uid, out var effectComponent))
                continue;

            var sample = component.Curve.Evaluate(effectComponent.Age);
            var extent = sample.Radius + component.Curve.Thickness / 2f;
            var quad = Box2.CenteredAround(_transformSystem.GetWorldPosition(transformComponent), new Vector2(extent * 2f, extent * 2f));
            if (sample.Shift > 0f && args.WorldAABB.Intersects(quad))
                _visible.Add(new VisibleWave(quad, extent, component.Curve.Thickness, sample));
        }

        return _visible.Count > 0;
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        if (ScreenTexture == null)
            return;

        // What a metre along each world axis is in the screen texture. Its Y runs up, the viewport's down.
        var worldToLocal = args.Viewport.GetWorldToLocalMatrix();
        var size = (Vector2)args.Viewport.Size;
        var metreX = new Vector2(worldToLocal.M11, -worldToLocal.M12) / size;
        var metreY = new Vector2(worldToLocal.M21, -worldToLocal.M22) / size;

        var worldHandle = args.WorldHandle;
        for (var i = 0; i < _visible.Count; i++)
        {
            var wave = _visible[i];
            var shader = _shaders[i];
            shader.SetParameter("SCREEN_TEXTURE", ScreenTexture);
            shader.SetParameter("metreX", metreX);
            shader.SetParameter("metreY", metreY);
            shader.SetParameter("extent", wave.Extent);
            shader.SetParameter("ringRadius", wave.Sample.Radius);
            shader.SetParameter("halfThickness", wave.Thickness / 2f);
            shader.SetParameter("shift", wave.Sample.Shift);

            worldHandle.UseShader(shader);
            worldHandle.DrawRect(wave.Quad, Color.White);
        }

        worldHandle.UseShader(null);
    }

    protected override void DisposeBehavior()
    {
        base.DisposeBehavior();

        foreach (var shader in _shaders)
            shader.Dispose();
    }
}
