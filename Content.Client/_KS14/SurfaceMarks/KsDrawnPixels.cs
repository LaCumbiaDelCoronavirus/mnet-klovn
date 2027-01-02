using System.Numerics;
using Content.Client.Clickable;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Utility;
using Robust.Shared.Graphics.RSI;
using static Robust.Client.GameObjects.SpriteComponent;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Which pixels of an entity its sprite draws on, in the entity's own frame. Only those drawn on whichever of the four
///         ways the camera is turned: many walls, doors and trees are drawn upright in all of them, so what they cover of the
///         entity changes with it.
/// </summary>
/// <remarks>
///     For one look at a sprite as it is now: it doesn't follow the sprite's changes.
/// </remarks>
public sealed class KsDrawnPixels
{
    private const int Views = 4;

    private readonly record struct DrawnLayer(Layer Layer, RsiDirection Direction, Matrix3x2 InverseMatrix);

    private readonly IClickMapManager _clickMapManager;
    private readonly List<DrawnLayer>[] _views = new List<DrawnLayer>[Views];

    /// <summary>
    ///     What has been asked already.
    /// </summary>
    private readonly Dictionary<Vector2i, bool> _known = new();

    /// <param name="layers">Those to look at, all of <paramref name="spriteComponent"/>'s own and visible.</param>
    /// <param name="screenAngle">How the entity is turned on the screen: its rotation in the world and the eye's.</param>
    public KsDrawnPixels(IClickMapManager clickMapManager, SpriteComponent spriteComponent, IReadOnlyList<Layer> layers, Angle screenAngle)
    {
        _clickMapManager = clickMapManager;

        for (var view = 0; view < Views; view++)
        {
            var drawnLayers = new List<DrawnLayer>(layers.Count);
            var viewAngle = (screenAngle + Angle.FromDegrees(90 * view)).Reduced().FlipPositive();
            foreach (var layer in layers)
            {
                if (TryGetDrawnLayer(spriteComponent, layer, viewAngle, out var drawnLayer))
                    drawnLayers.Add(drawnLayer);
            }

            _views[view] = drawnLayers;
        }
    }

    /// <param name="pixel">Counted from the entity's middle, right and up.</param>
    public bool IsDrawn(Vector2i pixel)
    {
        if (_known.TryGetValue(pixel, out var drawn))
            return drawn;

        var position = ((Vector2)pixel + Vector2.One / 2f) / EyeManager.PixelsPerMeter;
        drawn = Array.TrueForAll(_views, view => view.Exists(layer => IsOpaqueAt(layer, position)));
        _known[pixel] = drawn;
        return drawn;
    }

    private bool IsOpaqueAt(DrawnLayer drawnLayer, Vector2 position)
    {
        var layer = drawnLayer.Layer;
        var size = layer.ActualState?.Size ?? layer.Texture!.Size;
        var layerPosition = Vector2.Transform(position, drawnLayer.InverseMatrix) * EyeManager.PixelsPerMeter * new Vector2(1, -1) + (Vector2)size / 2f;
        var layerPixel = new Vector2i((int)MathF.Floor(layerPosition.X), (int)MathF.Floor(layerPosition.Y));

        return layer.ActualState is { } state
            ? _clickMapManager.IsOpaque(state.RSI, state.StateId, drawnLayer.Direction, layer.AnimationFrame, layerPixel)
            : _clickMapManager.IsOpaque(layer.Texture!, layerPixel);
    }

    /// <summary>
    ///     Where a layer is drawn, as <c>SpriteSystem.RenderSprite</c> has it, but in the entity's frame, not the world's.
    /// </summary>
    private static bool TryGetDrawnLayer(SpriteComponent spriteComponent, Layer layer, Angle viewAngle, out DrawnLayer drawnLayer)
    {
        drawnLayer = default;
        var state = layer.ActualState;
        if (state == null && layer.Texture == null)
            return false;

        var direction = state == null ? RsiDirection.South : Layer.GetDirection(state.RsiDirections, viewAngle);
        layer.GetLayerDrawMatrix(direction, out var layerMatrix);

        if (spriteComponent.EnableDirectionOverride && state != null)
            direction = spriteComponent.DirectionOverride.Convert(state.RsiDirections);

        var matrix = layerMatrix * spriteComponent.LocalMatrix * Matrix3Helpers.CreateRotation(GetUprightTurn(spriteComponent, layer, viewAngle));
        if (!Matrix3x2.Invert(matrix, out var inverseMatrix))
            return false;

        drawnLayer = new DrawnLayer(layer, direction.OffsetRsiDir(layer.DirOffset), inverseMatrix);
        return true;
    }

    /// <summary>
    ///     How far a layer is turned back from its entity's rotation, to be drawn upright.
    /// </summary>
    private static Angle GetUprightTurn(SpriteComponent spriteComponent, Layer layer, Angle viewAngle)
    {
        var strategy = spriteComponent.GranularLayersRendering ? layer.RenderingStrategy : LayerRenderingStrategy.UseSpriteStrategy;
        if (strategy == LayerRenderingStrategy.UseSpriteStrategy)
        {
            strategy = spriteComponent.NoRotation ? LayerRenderingStrategy.NoRotation
                : spriteComponent.SnapCardinals ? LayerRenderingStrategy.SnapToCardinals
                : LayerRenderingStrategy.Default;
        }

        return strategy switch
        {
            LayerRenderingStrategy.NoRotation => -viewAngle,
            LayerRenderingStrategy.SnapToCardinals => -viewAngle.RoundToCardinalAngle(),
            _ => Angle.Zero,
        };
    }
}
