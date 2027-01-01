using System.Numerics;
using Content.Client._KS14.Graphics;
using Content.Client._KS14.OverlayZIndex;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;
using DependencyAttribute = Robust.Shared.IoC.DependencyAttribute;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Draws every explosion's fireballs (<see cref="KsExplosionFireComponent"/>). A ball starts out burning, so it
///         ignores darkness, and ends as soot, which doesn't glow.
/// </summary>
public sealed partial class KsExplosionFireOverlay(ShaderInstance unshadedShader) : Overlay
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<KsExplosionEffectComponent> _effectQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _transformQuery = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public const int ContentZIndex = (int)WorldSpaceEntitiesZIndex.ExplosionFire;

    /// <summary>
    ///     The share of its life until which a fireball is all glow, and from which it has none.
    /// </summary>
    private const float GlowFadeStart = 0.35f;

    private const float GlowFadeEnd = 0.55f;

    /// <summary>
    ///     How much a fireball grows over its life, as a share of its size.
    /// </summary>
    private const float Growth = 0.15f;

    private readonly ShaderInstance _unshadedShader = unshadedShader;

    /// <summary>
    ///     This pass's visible fireballs: filled by <see cref="BeforeDraw"/> for the <see cref="Draw"/> right after it.
    /// </summary>
    private readonly List<VisibleFireball> _visible = [];

    private readonly record struct VisibleFireball(Matrix3x2 GroupMatrix, Texture Texture, Box2Rotated Quad, Color Color, float Glow);

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _visible.Clear();

        var enumerator = _entityManager.KsEntitiesOnMap<KsExplosionFireComponent>(args.MapId);
        while (enumerator.MoveNext(out var uid, out var fireComponent, out _))
        {
            if (fireComponent.Frames.Length == 0 || !_effectQuery.TryComp(uid, out var effectComponent))
                continue;

            foreach (var group in fireComponent.Groups)
                GatherGroup(group, fireComponent, effectComponent, args.WorldBounds);
        }

        return _visible.Count > 0;
    }

    private void GatherGroup(
        in KsExplosionFireGroup group,
        KsExplosionFireComponent fire,
        KsExplosionEffectComponent effect,
        in Box2Rotated worldBounds)
    {
        var matrix = group.SpaceMatrix;
        if (group.GridUid is { } gridUid)
        {
            // The grid may have been deleted since.
            if (!_transformQuery.TryComp(gridUid, out var gridTransformComponent))
                return;

            matrix = _transformSystem.GetWorldMatrix(gridTransformComponent);
        }

        if (!Matrix3x2.Invert(matrix, out var inverseMatrix))
            return;

        var bounds = inverseMatrix.TransformBox(worldBounds).Enlarged(fire.Size);
        foreach (var fireball in group.Fireballs)
        {
            if (fireball.Ring >= fire.Reveal.Revealed || !bounds.Contains(fireball.Position))
                continue;

            var progress = (effect.Age - fire.Reveal.GetStart(fireball.Ring) - fireball.Delay) / fire.Reveal.GetLife(fireball.Ring);
            if (progress is < 0f or >= 1f)
                continue;

            var size = fire.Size * fireball.Scale * (1f + Growth * progress);
            _visible.Add(new VisibleFireball(
                matrix,
                fire.Frames[(int)(progress * fire.Frames.Length)],
                new Box2Rotated(Box2.CenteredAround(fireball.Position, new Vector2(size, size)), fireball.Rotation, fireball.Position),
                effect.Visuals.FireColor,
                GetGlow(progress)));
        }
    }

    private static float GetGlow(float progress)
    {
        return 1f - Math.Clamp((progress - GlowFadeStart) / (GlowFadeEnd - GlowFadeStart), 0f, 1f);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var worldHandle = args.WorldHandle;

        // The soot is whole under what glow is left on it: two halves of a fade would let the floor through.
        foreach (var fireball in _visible)
        {
            if (fireball.Glow < 1f)
                DrawFireball(worldHandle, fireball, fireball.Color);
        }

        worldHandle.UseShader(_unshadedShader);
        foreach (var fireball in _visible)
        {
            if (fireball.Glow > 0f)
                DrawFireball(worldHandle, fireball, fireball.Color.WithAlpha(fireball.Color.A * fireball.Glow));
        }

        worldHandle.UseShader(null);
        worldHandle.SetTransform(Matrix3x2.Identity);
    }

    private static void DrawFireball(DrawingHandleWorld worldHandle, in VisibleFireball fireball, Color color)
    {
        worldHandle.SetTransform(fireball.GroupMatrix);
        worldHandle.DrawTextureRect(fireball.Texture, fireball.Quad, color);
    }
}
