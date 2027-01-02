using System.Numerics;
using Content.Client.Clickable;
using Content.Shared._KS14.SurfaceMarks;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Random;
using Robust.Shared.Utility;
using static Robust.Client.GameObjects.SpriteComponent;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Makes the sprite layer that draws a mark: picks its sprite, and puts it where the hit was and all of it is on the
///         surface. What can't be, on something as thin as a directional window, is cut off.
///         <see cref="KsSurfaceMarksSystem"/> keeps the layers.
/// </summary>
public sealed partial class KsSurfaceMarkLayerSystem : EntitySystem
{
    [Dependency] private IClickMapManager _clickMapManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private EntityLookupSystem _entityLookupSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<KsSurfaceMarksComponent> _marksQuery = default!;

    /// <summary>
    ///     Adds a mark's layer to a surface's sprite. <see cref="KsSurfaceMarksSystem.AddMark"/> says what the rest is.
    /// </summary>
    /// <param name="face">Which way the face the mark is on looks, in the surface's own frame. Zero is south.</param>
    /// <returns>False if nothing is drawn of the surface where the mark would go.</returns>
    public bool TryAddLayer(Entity<SpriteComponent> surface, KsSurfaceMarkPrototype mark, EntityCoordinates entry, Vector2 worldDirection, float? damageShare, out int layerIndex, out Angle face)
    {
        layerIndex = default;
        face = default;

        // A layer is placed in its sprite's frame, and some sprites are offset from their entity (trees).
        if (!Matrix3x2.Invert(surface.Comp.LocalMatrix, out var inverseSpriteMatrix))
            return false;

        var localEntry = Vector2.Transform(_transformSystem.ToMapCoordinates(entry).Position, _transformSystem.GetInvWorldMatrix(surface));
        var localDirection = (-_transformSystem.GetWorldRotation(surface)).RotateVec(worldDirection);
        var bounds = _entityLookupSystem.GetAABBNoContainer(surface, Vector2.Zero, Angle.Zero);
        face = KsSurfaceMarkPlacement.GetFace(bounds, localEntry);
        var position = KsSurfaceMarkPlacement.GetPosition(
            bounds,
            localEntry,
            localDirection,
            _random.NextFloat(mark.MaxDepth),
            _random.NextFloat(-mark.Scatter, mark.Scatter));

        var state = _spriteSystem.GetState(_random.Pick(GetSprites(mark, damageShare)));
        var rotation = GetRotation(mark.Orientation, localDirection);

        var drawnPixels = GetDrawnPixels(surface);
        var markPixels = GetMarkPixels(state, rotation, surface.Comp.LocalMatrix);
        position = KsSurfaceMarkPlacement.Fit(markPixels, position, drawnPixels.IsDrawn);
        if (KsSurfaceMarkPlacement.Crop(markPixels, position, state.Size, drawnPixels.IsDrawn) is not { } crop)
            return false;

        layerIndex = AddLayer(surface, state, crop, Vector2.Transform(position, inverseSpriteMatrix), rotation);
        return true;
    }

    /// <param name="crop">The part of <paramref name="state"/>'s sprite to draw, from its top left.</param>
    /// <param name="offset">Where the middle of the whole sprite goes.</param>
    private int AddLayer(Entity<SpriteComponent> surface, RSI.State state, Box2i crop, Vector2 offset, Angle rotation)
    {
        var sprite = surface.AsNullable();
        int layerIndex;
        if (crop.Size == state.Size)
        {
            layerIndex = _spriteSystem.AddRsiLayer(sprite, state.StateId, state.RSI);
        }
        else
        {
            // A layer is drawn about its middle, which for what is left is not the whole sprite's.
            var frame = (AtlasTexture)state.GetFrame(RsiDirection.South, 0);
            var region = UIBox2.FromDimensions(frame.SubRegion.TopLeft + (Vector2)crop.BottomLeft, crop.Size);
            layerIndex = _spriteSystem.AddTextureLayer(sprite, new AtlasTexture(frame.SourceTexture, region));
            offset += rotation.RotateVec(FromTopLeft(crop.Center, state.Size));
        }

        _spriteSystem.LayerSetOffset(sprite, layerIndex, offset);
        _spriteSystem.LayerSetRotation(sprite, layerIndex, rotation);

        // Many walls and doors are drawn upright whichever way the camera is turned. A mark stays on the side that was hit.
        _spriteSystem.SetGranularLayersRendering(sprite, true);
        _spriteSystem.LayerSetRenderingStrategy(sprite, layerIndex, LayerRenderingStrategy.Default);
        return layerIndex;
    }

    /// <summary>
    ///     What the surface's sprite draws on, its marks aside.
    /// </summary>
    private KsDrawnPixels GetDrawnPixels(Entity<SpriteComponent> surface)
    {
        var markLayers = new HashSet<Layer>();
        if (_marksQuery.TryComp(surface, out var marksComponent))
        {
            foreach (var mark in marksComponent.Marks)
            {
                if (_spriteSystem.TryGetLayer(surface.AsNullable(), mark.LayerKey, out var markLayer, logMissing: false))
                    markLayers.Add(markLayer);
            }
        }

        var layers = new List<Layer>();
        foreach (var spriteLayer in surface.Comp.AllLayers)
        {
            if (spriteLayer is Layer layer && _spriteSystem.IsVisible(layer) && !markLayers.Contains(layer))
                layers.Add(layer);
        }

        return new KsDrawnPixels(_clickMapManager, surface.Comp, layers, _transformSystem.GetWorldRotation(surface) + _eyeManager.CurrentEye.Rotation);
    }

    private List<KsSurfaceMarkPlacement.MarkPixel> GetMarkPixels(RSI.State state, Angle rotation, Matrix3x2 spriteMatrix)
    {
        var pixels = new List<KsSurfaceMarkPlacement.MarkPixel>();
        for (var y = 0; y < state.Size.Y; y++)
        {
            for (var x = 0; x < state.Size.X; x++)
            {
                var source = new Vector2i(x, y);
                if (!_clickMapManager.IsOpaque(state.RSI, state.StateId, RsiDirection.South, 0, source))
                    continue;

                var offset = rotation.RotateVec(FromTopLeft((Vector2)source + Vector2.One / 2f, state.Size));
                pixels.Add(new KsSurfaceMarkPlacement.MarkPixel(source, Vector2.TransformNormal(offset, spriteMatrix)));
            }
        }

        return pixels;
    }

    /// <summary>
    ///     A place in a sprite, in pixels from its top left, in metres from its middle, Y up.
    /// </summary>
    private static Vector2 FromTopLeft(Vector2 position, Vector2i size)
    {
        return (position - (Vector2)size / 2f) * new Vector2(1f, -1f) / EyeManager.PixelsPerMeter;
    }

    private static List<SpriteSpecifier.Rsi> GetSprites(KsSurfaceMarkPrototype mark, float? damageShare)
    {
        if (damageShare is { } share)
        {
            if (mark.Small is { } small && share < small.Share)
                return small.Sprites;

            if (mark.Large is { } large && share >= large.Share)
                return large.Sprites;
        }

        return mark.Sprites;
    }

    private Angle GetRotation(KsSurfaceMarkOrientation orientation, Vector2 direction)
    {
        return orientation switch
        {
            KsSurfaceMarkOrientation.Random => Angle.FromDegrees(90 * _random.Next(4)),
            KsSurfaceMarkOrientation.AcrossBlow => MathF.Abs(direction.X) > MathF.Abs(direction.Y) ? Angle.FromDegrees(90) : Angle.Zero,
            _ => Angle.Zero,
        };
    }
}
