using System.Numerics;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.SurfaceMarks;
using Content.Shared.Doors.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using Robust.Shared.Utility;
using static Robust.Client.GameObjects.SpriteComponent;

namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     Keeps the marks hits leave on surfaces: makes them, fades them out, and drops the oldest when a surface, or this
///         client, has too many.
/// </summary>
/// <remarks>
///     Each mark is a layer of the surface's own sprite, so it moves, is lit, is hidden and goes with the surface.
/// </remarks>
public sealed partial class KsSurfaceMarksSystem : EntitySystem
{
    /// <summary>
    ///     The most marks on one surface, and so, for anything that fills its tile, on one tile.
    /// </summary>
    public const int MaxPerSurface = 12;

    /// <summary>
    ///     The share of its life a mark spends fading, at the end.
    /// </summary>
    private const float FadeShare = 0.25f;

    /// <summary>
    ///     Marks fade over a minute or so, so there is no need to do it every frame.
    /// </summary>
    private static readonly TimeSpan FadeInterval = TimeSpan.FromSeconds(0.5);

    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private AppearanceSystem _appearanceSystem = default!;
    [Dependency] private EntityLookupSystem _entityLookupSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<AppearanceComponent> _appearanceQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    private int _maxMarks;
    private TimeSpan _lifetime;
    private TimeSpan _nextFade;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, KsCCVars.SurfaceMarksLifetime, value => _lifetime = TimeSpan.FromSeconds(Math.Max(value, 0f)), true);
        Subs.CVar(_configurationManager, KsCCVars.SurfaceMarksMax, OnMaxMarksChanged, true);
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (_gameTiming.CurTime < _nextFade)
            return;

        _nextFade = _gameTiming.CurTime + FadeInterval;

        var query = AllEntityQuery<KsSurfaceMarksComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var marksComponent, out var spriteComponent))
        {
            if (marksComponent.LifeStage <= ComponentLifeStage.Running)
                FadeMarks((uid, marksComponent, spriteComponent));
        }
    }

    /// <summary>
    ///     Leaves a mark on a surface where something hit it.
    /// </summary>
    /// <param name="entry">Where the hit met the surface.</param>
    /// <param name="worldDirection">Which way the hit was going. Needn't be normalised.</param>
    /// <param name="damageShare">
    ///     The damage the hit dealt over the damage that destroys the surface, which picks the mark's size; null for a
    ///         mark with one size.
    /// </param>
    public void AddMark(EntityUid surfaceUid, ProtoId<KsSurfaceMarkPrototype> markId, EntityCoordinates entry, Vector2 worldDirection, float? damageShare = null)
    {
        if (_maxMarks <= 0 ||
            !_spriteQuery.TryComp(surfaceUid, out var spriteComponent) ||
            !ProtoMan.TryIndex(markId, out var mark))
            return;

        var marksComponent = EnsureComp<KsSurfaceMarksComponent>(surfaceUid);
        var surface = new Entity<KsSurfaceMarksComponent, SpriteComponent>(surfaceUid, marksComponent, spriteComponent);
        if (marksComponent.Marks.Count == 0)
            marksComponent.Hidden = IsOpenDoor(surfaceUid);

        var layerKey = $"ks-surface-mark-{marksComponent.NextKey++}";
        AddLayer(surface, mark, layerKey, entry, worldDirection, damageShare);
        marksComponent.Marks.Add(new KsSurfaceMark(layerKey, _gameTiming.CurTime));

        if (marksComponent.Marks.Count > MaxPerSurface)
            RemoveOldest(surface);

        TrimToMax();
    }

    private void AddLayer(
        Entity<KsSurfaceMarksComponent, SpriteComponent> surface,
        KsSurfaceMarkPrototype mark,
        string layerKey,
        EntityCoordinates entry,
        Vector2 worldDirection,
        float? damageShare)
    {
        var (sprites, margin) = GetSize(mark, damageShare);
        var localEntry = Vector2.Transform(_transformSystem.ToMapCoordinates(entry).Position, _transformSystem.GetInvWorldMatrix(surface));
        var localDirection = (-_transformSystem.GetWorldRotation(surface)).RotateVec(worldDirection);
        var position = KsSurfaceMarkPlacement.GetPosition(
            _entityLookupSystem.GetAABBNoContainer(surface, Vector2.Zero, Angle.Zero),
            localEntry,
            localDirection,
            _random.NextFloat(mark.MaxDepth),
            _random.NextFloat(-mark.Scatter, mark.Scatter),
            margin);

        // A layer is placed in its sprite's frame, and some sprites are offset from their entity (trees).
        if (Matrix3x2.Invert(surface.Comp2.LocalMatrix, out var inverseSpriteMatrix))
            position = Vector2.Transform(position, inverseSpriteMatrix);

        Entity<SpriteComponent?> sprite = (surface, surface.Comp2);
        var layerIndex = _spriteSystem.AddLayer(sprite, _random.Pick(sprites));
        _spriteSystem.LayerMapSet(sprite, layerKey, layerIndex);
        _spriteSystem.LayerSetOffset(sprite, layerIndex, position);
        _spriteSystem.LayerSetRotation(sprite, layerIndex, GetRotation(mark.Orientation, localDirection));
        _spriteSystem.LayerSetVisible(sprite, layerIndex, !surface.Comp1.Hidden);

        // Many walls and doors are drawn upright whichever way the camera is turned. A mark stays on the side that was hit.
        _spriteSystem.SetGranularLayersRendering(sprite, true);
        _spriteSystem.LayerSetRenderingStrategy(sprite, layerIndex, LayerRenderingStrategy.Default);
    }

    private static (List<SpriteSpecifier.Rsi> Sprites, float Margin) GetSize(KsSurfaceMarkPrototype mark, float? damageShare)
    {
        if (damageShare is { } share)
        {
            if (mark.Small is { } small && share < small.Share)
                return (small.Sprites, small.Margin);

            if (mark.Large is { } large && share >= large.Share)
                return (large.Sprites, large.Margin);
        }

        return (mark.Sprites, mark.Margin);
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

    #region Ageing and limits

    private void FadeMarks(Entity<KsSurfaceMarksComponent, SpriteComponent> surface)
    {
        var marks = surface.Comp1.Marks;
        while (marks.Count > 0 && _gameTiming.CurTime - marks[0].Time >= _lifetime)
        {
            RemoveOldest(surface);
        }

        foreach (var mark in marks)
        {
            var remaining = 1f - (float)((_gameTiming.CurTime - mark.Time) / _lifetime);
            // The rest are newer still.
            if (remaining >= FadeShare)
                break;

            _spriteSystem.LayerSetColor((surface, surface.Comp2), mark.LayerKey, Color.White.WithAlpha(remaining / FadeShare));
        }
    }

    private void OnMaxMarksChanged(int value)
    {
        _maxMarks = value;
        TrimToMax();
    }

    /// <summary>
    ///     Removes this client's oldest marks until it has no more than it may.
    /// </summary>
    private void TrimToMax()
    {
        while (CountMarks(out var oldest) > Math.Max(_maxMarks, 0) && oldest is { } surface)
        {
            RemoveOldest(surface);
        }
    }

    /// <param name="oldest">The surface with the oldest mark of all.</param>
    private int CountMarks(out Entity<KsSurfaceMarksComponent, SpriteComponent>? oldest)
    {
        oldest = null;
        var count = 0;
        var oldestTime = TimeSpan.MaxValue;

        var query = AllEntityQuery<KsSurfaceMarksComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var marksComponent, out var spriteComponent))
        {
            count += marksComponent.Marks.Count;
            if (marksComponent.Marks.Count == 0 || marksComponent.Marks[0].Time >= oldestTime)
                continue;

            oldestTime = marksComponent.Marks[0].Time;
            oldest = (uid, marksComponent, spriteComponent);
        }

        return count;
    }

    private void RemoveOldest(Entity<KsSurfaceMarksComponent, SpriteComponent> surface)
    {
        var marks = surface.Comp1.Marks;
        _spriteSystem.RemoveLayer((surface, surface.Comp2), marks[0].LayerKey, logMissing: false);
        marks.RemoveAt(0);

        if (marks.Count == 0)
            RemCompDeferred(surface, surface.Comp1);
    }

    [SubscribeLocalEvent]
    private void OnShutdown(Entity<KsSurfaceMarksComponent> entity, ref ComponentShutdown args)
    {
        if (TerminatingOrDeleted(entity) || !_spriteQuery.TryComp(entity, out var spriteComponent))
            return;

        foreach (var mark in entity.Comp.Marks)
        {
            _spriteSystem.RemoveLayer((entity, spriteComponent), mark.LayerKey, logMissing: false);
        }

        entity.Comp.Marks.Clear();
    }

    #endregion

    #region Doors

    /// <summary>
    ///     A door's marks would hang in the air while it slides open and stands open.
    /// </summary>
    [SubscribeLocalEvent]
    private void OnAppearanceChange(Entity<KsSurfaceMarksComponent> entity, ref AppearanceChangeEvent args)
    {
        var hidden = IsOpenDoor(entity);
        if (hidden == entity.Comp.Hidden || args.Sprite is not { } spriteComponent)
            return;

        entity.Comp.Hidden = hidden;
        foreach (var mark in entity.Comp.Marks)
        {
            _spriteSystem.LayerSetVisible((entity, spriteComponent), mark.LayerKey, !hidden);
        }
    }

    private bool IsOpenDoor(EntityUid uid)
    {
        return _appearanceQuery.TryComp(uid, out var appearanceComponent) &&
               _appearanceSystem.TryGetData<DoorState>(uid, DoorVisuals.State, out var state, appearanceComponent) &&
               state is DoorState.Open or DoorState.Opening or DoorState.Closing;
    }

    #endregion
}
