using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Client._KS14.Graphics;
using Content.Client._KS14.OverlayZIndex;
using Content.Shared.Maps;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Enums;
using Robust.Shared.Graphics.RSI;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Fluids.Pools;

/// <summary>
///     Draws the pools of blood in view (<see cref="KsPuddlePoolSystem"/>) and the puddle sprites that have joined as one
///         body of liquid, in place of those sprites.
/// </summary>
/// <remarks>
///     Grid by grid, in the grid's frame and at one pixel per pixel of the sprites, so that the result lines up with them
///         at any zoom and rotation: everything goes into <see cref="KsPuddlePoolTargets.Colour"/> and
///         <see cref="KsPuddlePoolTargets.Detail"/>, one pass joins what lies close together, and one quad puts that on the
///         floor, lit. So besides the quads, which batch, a grid costs the same however many puddles it has.
///     <see cref="Content.Client._KS14.Mirror.KsMirrorOverlay"/> reflects in the joined shape, by
///         <see cref="KsPuddlePoolComponent.Merged"/>.
/// </remarks>
public sealed partial class KsPuddlePoolOverlay : Overlay
{
    [Dependency] private IClyde _clyde = default!;
    [Dependency] private IEntityManager _entityManager = default!;
    [Dependency] private IPrototypeManager _prototypeManager = default!;
    [Dependency] private KsPuddlePoolSystem _poolSystem = default!;
    [Dependency] private SharedMapSystem _mapSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private TurfSystem _turfSystem = default!;
    [Dependency] private EntityQuery<MapGridComponent> _gridQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    // The second is where the sprites of the viewport are done, and nothing is drawn there.
    public override OverlaySpace Space => OverlaySpace.WorldSpaceEntities | OverlaySpace.WorldSpaceBelowFOV;

    private static readonly ProtoId<ShaderPrototype> ColourShader = "KsPuddlePoolColour";
    private static readonly ProtoId<ShaderPrototype> DetailShader = "KsPuddlePoolDetail";
    private static readonly ProtoId<ShaderPrototype> EraseShader = "KsPuddlePoolErase";
    private static readonly ProtoId<ShaderPrototype> MergeShader = "KsPuddlePoolMerge";
    private static readonly ProtoId<ShaderPrototype> CompositeShader = "KsPuddlePoolComposite";

    /// <summary>
    ///     How far from a puddle's middle it can be drawn: a pool at the corner of its tile, and what joins it to others.
    /// </summary>
    private const float Reach = PoolReach + MergeReach + 0.5f;

    /// <summary>
    ///     Half of the size of the pool sprites.
    /// </summary>
    private const float PoolReach = 24f / EyeManager.PixelsPerMeter;

    /// <summary>
    ///     How far merge.swsl looks.
    /// </summary>
    private const float MergeReach = 6f / EyeManager.PixelsPerMeter;

    private ShaderInstance _colourShader = default!;
    private ShaderInstance _detailShader = default!;
    private ShaderInstance _eraseShader = default!;
    private ShaderInstance _mergeShader = default!;
    private ShaderInstance _compositeShader = default!;

    private readonly KsPuddlePoolTargets _targets = new();

    /// <summary>
    ///     The pools in view, those of a grid together.
    /// </summary>
    private readonly List<Pool> _pools = [];

    private readonly List<Vector2i> _spaceTiles = [];

    // What the passes of the grid being drawn go by. The passes are kept, since making a delegate allocates.
    private readonly Action _drawColour;
    private readonly Action _drawDetail;
    private readonly Action _drawMerged;
    private DrawingHandleWorld _worldHandle = default!;
    private Range _gridPools;
    private KsPuddlePoolFrame _frame;

    public KsPuddlePoolOverlay()
    {
        ZIndex = (int)WorldSpaceEntitiesZIndex.PuddlePools;
        _drawColour = DrawColour;
        _drawDetail = DrawDetail;
        _drawMerged = DrawMerged;
    }

    /// <summary>
    ///     Call once dependencies are injected.
    /// </summary>
    public void LoadShaders()
    {
        _colourShader = _prototypeManager.Index(ColourShader).Instance();
        _detailShader = _prototypeManager.Index(DetailShader).Instance();
        _eraseShader = _prototypeManager.Index(EraseShader).Instance();
        _mergeShader = _prototypeManager.Index(MergeShader).InstanceUnique();
        _compositeShader = _prototypeManager.Index(CompositeShader).InstanceUnique();
    }

    protected override void DisposeBehavior()
    {
        _targets.Dispose();
        _mergeShader.Dispose();
        _compositeShader.Dispose();
        base.DisposeBehavior();
    }

    protected override bool BeforeDraw(in OverlayDrawArgs args)
    {
        _poolSystem.EndPass();
        _pools.Clear();
        if (args.Space != OverlaySpace.WorldSpaceEntities || args.Viewport.Eye == null)
            return false;

        Gather(args.MapId, args.WorldBounds);
        return _pools.Count > 0;
    }

    private void Gather(MapId mapId, Box2Rotated worldBounds)
    {
        var gridUid = EntityUid.Invalid;
        var view = Box2.Empty;

        var enumerator = _entityManager.KsEntitiesOnMap<KsPuddlePoolComponent>(mapId);
        while (enumerator.MoveNext(out var uid, out var poolComponent, out var transformComponent))
        {
            // Most of them are on the same grid.
            if (transformComponent.ParentUid != gridUid)
            {
                if (!_gridQuery.HasComp(transformComponent.ParentUid))
                    continue;

                gridUid = transformComponent.ParentUid;
                view = _transformSystem.GetInvWorldMatrix(gridUid).TransformBox(worldBounds).Enlarged(Reach);
            }

            if (view.Contains(transformComponent.LocalPosition) &&
                _spriteQuery.TryComp(uid, out var spriteComponent) &&
                spriteComponent is { Visible: true, ContainerOccluded: false })
                _pools.Add(new Pool(gridUid, transformComponent.LocalPosition, poolComponent, spriteComponent));
        }

        // Always the same one on top where two overlap.
        _pools.Sort(static (a, b) =>
        {
            var order = a.GridUid.CompareTo(b.GridUid);
            if (order == 0)
                order = a.Position.Y.CompareTo(b.Position.Y);
            return order != 0 ? order : a.Position.X.CompareTo(b.Position.X);
        });
    }

    protected override void Draw(in OverlayDrawArgs args)
    {
        _worldHandle = args.WorldHandle;
        _poolSystem.BeginPass();

        var gridIndex = 0;
        for (var start = 0; start < _pools.Count;)
        {
            var end = start + 1;
            while (end < _pools.Count && _pools[end].GridUid == _pools[start].GridUid)
                end++;

            _gridPools = start..end;
            DrawGrid(args.Viewport, _pools[start].GridUid, gridIndex++);
            start = end;
        }

        _worldHandle.UseShader(null);
        _worldHandle.SetTransform(Matrix3x2.Identity);
        _pools.Clear();
    }

    private void DrawGrid(IClydeViewport viewport, EntityUid gridUid, int gridIndex)
    {
        _frame = KsPuddlePoolFrame.Around(GetBounds(), _targets.Ensure(_clyde, GetBounds().Size, gridIndex));
        FindSpaceTiles((gridUid, _gridQuery.GetComponent(gridUid)));

        var merged = _targets.Merged[gridIndex];
        _worldHandle.RenderInRenderTarget(_targets.Colour!, _drawColour, Color.Transparent);
        _worldHandle.RenderInRenderTarget(_targets.Detail!, _drawDetail, Color.Transparent);
        // The passes before have been drawn by now, those of the grid before this one too.
        _mergeShader.SetParameter("detail", _targets.Detail!.Texture);
        _worldHandle.RenderInRenderTarget(merged, _drawMerged, Color.Transparent);

        var eye = viewport.Eye!;
        var worldMatrix = _transformSystem.GetWorldMatrix(gridUid);
        worldMatrix.Translation += KsPixelSnap.GetOffset(
            worldMatrix.Translation,
            eye.Position.Position + eye.Offset,
            eye.Rotation,
            eye.Scale * viewport.RenderScale * new Vector2(EyeManager.PixelsPerMeter, -EyeManager.PixelsPerMeter),
            viewport.Size);

        _compositeShader.SetParameter("detail", _targets.Detail.Texture);
        _compositeShader.SetParameter("corner", _frame.Box.BottomLeft * _frame.Density);
        _worldHandle.SetTransform(worldMatrix);
        _worldHandle.UseShader(_compositeShader);
        _worldHandle.DrawTextureRectRegion(merged.Texture, _frame.Box, subRegion: _frame.GetRegion(_frame.Box));

        for (var i = _gridPools.Start.Value; i < _gridPools.End.Value; i++)
        {
            var pool = _pools[i];
            var box = Box2.CenteredAround(pool.Position, new Vector2(2f * Reach)).Intersect(_frame.Box);
            _poolSystem.SetMerged(pool.Component, merged.Texture, box.Translated(-pool.Position), _frame.GetRegion(box));
        }
    }

    /// <summary>
    ///     What the pools of the grid cover, out to whole tiles.
    /// </summary>
    private Box2 GetBounds()
    {
        var bounds = Box2.CenteredAround(_pools[_gridPools.Start].Position, Vector2.Zero);
        for (var i = _gridPools.Start.Value; i < _gridPools.End.Value; i++)
            bounds = bounds.ExtendToContain(_pools[i].Position);

        bounds = bounds.Enlarged(Reach);
        return new Box2(bounds.BottomLeft.Floored(), bounds.TopRight.Ceiled());
    }

    /// <summary>
    ///     Finds the tiles without a floor that a pool reaches over.
    /// </summary>
    private void FindSpaceTiles(Entity<MapGridComponent> grid)
    {
        _spaceTiles.Clear();
        for (var i = _gridPools.Start.Value; i < _gridPools.End.Value; i++)
        {
            if (!TryGetLayer(_pools[i].Sprite, KsPuddlePoolLayers.Pool, out var layer))
                continue;

            var box = Box2.CenteredAround(_pools[i].Position + layer.Offset, new Vector2(2f * PoolReach));
            var (left, bottom) = _mapSystem.LocalToTile(grid, grid, new EntityCoordinates(grid, box.BottomLeft));
            var (right, top) = _mapSystem.LocalToTile(grid, grid, new EntityCoordinates(grid, box.TopRight));
            for (var x = left; x <= right; x++)
            {
                for (var y = bottom; y <= top; y++)
                {
                    var tile = new Vector2i(x, y);
                    if (_turfSystem.IsSpace(_mapSystem.GetTileRef(grid, grid, tile)))
                        _spaceTiles.Add(tile);
                }
            }
        }
    }

    #region Passes

    private void DrawColour()
    {
        _worldHandle.SetTransform(_frame.ToTarget);
        _worldHandle.UseShader(_colourShader);
        DrawLayers(static (sprite, _) => sprite.Color.WithAlpha(1f));

        _worldHandle.UseShader(_eraseShader);
        foreach (var tile in _spaceTiles)
            _worldHandle.DrawRect(Box2.FromDimensions(tile, Vector2.One), Color.Transparent);
    }

    private void DrawDetail()
    {
        _worldHandle.SetTransform(_frame.ToTarget);
        _worldHandle.UseShader(_detailShader);
        // Converted back because the shader gets colours made linear, and these are no colours.
        DrawLayers(static (sprite, isPool) => Color.ToSrgb(new Color(1f, isPool ? 0f : 1f, sprite.Color.A)));
    }

    private void DrawMerged()
    {
        _worldHandle.SetTransform(_frame.ToTarget);
        _worldHandle.UseShader(_mergeShader);
        _worldHandle.DrawTextureRectRegion(_targets.Colour!.Texture, _frame.Box, subRegion: _frame.GetRegion(_frame.Box));
    }

    /// <summary>
    ///     The puddles' own sprites, and over them the pools, which so cover the rims of those they have run over.
    /// </summary>
    private void DrawLayers(Func<SpriteComponent, bool, Color> getColor)
    {
        for (var i = _gridPools.Start.Value; i < _gridPools.End.Value; i++)
        {
            var pool = _pools[i];
            if (pool.Component.Joining > 0f && TryGetLayer(pool.Sprite, KsPuddlePoolSystem.PuddleLayer, out var layer))
                DrawJoining(pool, layer, getColor(pool.Sprite, false));
        }

        for (var i = _gridPools.Start.Value; i < _gridPools.End.Value; i++)
        {
            var pool = _pools[i];
            if (!TryGetLayer(pool.Sprite, KsPuddlePoolLayers.Pool, out var layer))
                continue;

            var texture = GetTexture(layer);
            var box = Box2.CenteredAround(pool.Position + layer.Offset, (Vector2)texture.Size / EyeManager.PixelsPerMeter);
            _worldHandle.DrawTextureRectRegion(texture, new Box2Rotated(box, layer.Rotation, box.Center), getColor(pool.Sprite, true));
        }
    }

    /// <summary>
    ///     As much of the puddle's sprite as has been revealed, around where its pool is.
    /// </summary>
    private void DrawJoining(in Pool pool, SpriteComponent.Layer layer, Color color)
    {
        var texture = GetTexture(layer);
        var size = (Vector2)texture.Size / EyeManager.PixelsPerMeter;
        var box = Box2.CenteredAround(Vector2.Zero, size);
        if (pool.Component.Joining >= 1f)
        {
            _worldHandle.DrawTextureRectRegion(texture, box.Translated(pool.Position), color);
            return;
        }

        var middle = TryGetLayer(pool.Sprite, KsPuddlePoolLayers.Pool, out var poolLayer) ? poolLayer.Offset : Vector2.Zero;
        // From the far corner of its tile it is twice its size to the other.
        var revealed = Box2.CenteredAround(middle, size * 2f * pool.Component.Joining).Intersect(box);
        var corner = new Vector2(revealed.Left - box.Left, box.Top - revealed.Top) * EyeManager.PixelsPerMeter;
        var region = UIBox2.FromDimensions(corner, revealed.Size * EyeManager.PixelsPerMeter);
        _worldHandle.DrawTextureRectRegion(texture, revealed.Translated(pool.Position), color, region);
    }

    private bool TryGetLayer(SpriteComponent spriteComponent, int index, [NotNullWhen(true)] out SpriteComponent.Layer? layer)
    {
        layer = index < spriteComponent.LayerData.Count ? spriteComponent.LayerData[index] : null;
        return layer != null;
    }

    private bool TryGetLayer(SpriteComponent spriteComponent, Enum key, [NotNullWhen(true)] out SpriteComponent.Layer? layer)
    {
        layer = null;
        return spriteComponent.LayerMapTryGet(key, out var index) && TryGetLayer(spriteComponent, index, out layer);
    }

    private Texture GetTexture(SpriteComponent.Layer layer)
        => layer.ActualState?.GetFrame(RsiDirection.South, layer.AnimationFrame) ?? _spriteSystem.GetFallbackTexture();

    #endregion

    private readonly record struct Pool(EntityUid GridUid, Vector2 Position, KsPuddlePoolComponent Component, SpriteComponent Sprite);
}
