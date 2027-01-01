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
///         ignores darkness, and ends as soot, which doesn't glow. While they are at their hottest
///         they also add to each other, which melts the outlines between them: one fire rather than a heap of balls.
/// </summary>
public sealed partial class KsExplosionFireOverlay(ShaderInstance unshadedShader, ShaderInstance additiveShader) : Overlay
{
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<KsExplosionEffectComponent> _effectQuery = default!;
    [Dependency] private EntityQuery<TransformComponent> _transformQuery = default!;

    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities;

    public const int ContentZIndex = (int)WorldSpaceEntitiesZIndex.ExplosionFire;

    /// <summary>
    ///     How wide the ball itself is in the sprite, as a share of the sprite's width. The rest is glow.
    /// </summary>
    private const float BallShare = 0.56f;

    /// <summary>
    ///     The share of its animation until which a fireball is all glow, and from which it has none.
    /// </summary>
    private const float GlowFadeStart = 0.25f;

    private const float GlowFadeEnd = 0.5f;

    /// <summary>
    ///     How much of a new fireball is added to what is behind it, and the share of its animation at which that is over.
    /// </summary>
    private const float MeltStrength = 0.4f;

    private const float MeltEnd = 0.45f;

    /// <summary>
    ///     A fireball's size when it appears, as a share of the size it swells to, and how much it still grows over the
    ///         rest of its life.
    /// </summary>
    private const float InitialScale = 0.75f;

    private const float Growth = 0.1f;

    private readonly ShaderInstance _unshadedShader = unshadedShader;
    private readonly ShaderInstance _additiveShader = additiveShader;

    /// <summary>
    ///     This pass's visible fireballs: filled by <see cref="BeforeDraw"/> for the <see cref="Draw"/> right after it.
    /// </summary>
    private readonly List<VisibleFireball> _visible = [];

    private readonly record struct VisibleFireball(Matrix3x2 GroupMatrix, Texture Texture, Box2Rotated Quad, Color Color, float Progress);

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

        var bounds = inverseMatrix.TransformBox(worldBounds);
        foreach (var fireball in group.Fireballs)
        {
            if (fireball.Ring >= fire.Reveal.Revealed)
                continue;

            var age = effect.Age - fire.Reveal.GetStart(fireball.Ring);
            var lived = age / (fire.Reveal.GetLife(fireball.Ring) * fireball.LifeScale);
            var progress = MathHelper.Lerp(fireball.HeadStart, 1f, lived);
            if (progress >= 1f)
                continue;

            var width = fireball.Radius * 2f / BallShare * GetScale(age / fire.Reveal.GetSwellTime(fireball.Ring), lived);
            var quad = Box2.CenteredAround(fireball.Position * group.TileSize, new Vector2(width, width) * group.TileSize);
            if (!bounds.Intersects(quad))
                continue;

            _visible.Add(new VisibleFireball(
                matrix,
                fire.Frames[(int)(progress * fire.Frames.Length)],
                new Box2Rotated(quad, fireball.Rotation, quad.Center),
                effect.Visuals.FireColor,
                progress));
        }
    }

    /// <param name="swell">How far it is into its swelling: fast at first, and over at one.</param>
    /// <param name="lived">The share of its life that is over.</param>
    private static float GetScale(float swell, float lived)
    {
        var left = 1f - MathF.Min(swell, 1f);
        return MathHelper.Lerp(1f, InitialScale, left * left) * (1f + Growth * lived);
    }

    /// <summary>
    ///     One until <paramref name="start"/>, falling to nothing at <paramref name="end"/>.
    /// </summary>
    private static float Fade(float progress, float start, float end)
    {
        return 1f - Math.Clamp((progress - start) / (end - start), 0f, 1f);
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        var worldHandle = args.WorldHandle;

        // The soot is whole under what glow is left on it: two halves of a fade would let the floor through.
        foreach (var fireball in _visible)
        {
            if (fireball.Progress > GlowFadeStart)
                DrawFireball(worldHandle, fireball, 1f);
        }

        worldHandle.UseShader(_unshadedShader);
        foreach (var fireball in _visible)
            DrawFireball(worldHandle, fireball, Fade(fireball.Progress, GlowFadeStart, GlowFadeEnd));

        worldHandle.UseShader(_additiveShader);
        foreach (var fireball in _visible)
            DrawFireball(worldHandle, fireball, MeltStrength * Fade(fireball.Progress, 0f, MeltEnd));

        worldHandle.UseShader(null);
        worldHandle.SetTransform(Matrix3x2.Identity);
    }

    private static void DrawFireball(DrawingHandleWorld worldHandle, in VisibleFireball fireball, float strength)
    {
        if (strength <= 0f)
            return;

        worldHandle.SetTransform(fireball.GroupMatrix);
        worldHandle.DrawTextureRect(fireball.Texture, fireball.Quad, fireball.Color.WithAlpha(fireball.Color.A * strength));
    }
}
