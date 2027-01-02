using System.Numerics;
using Content.Client._KS14.Graphics;
using Content.Client._KS14.IconSmoothing;
using Content.Client.Fluids;
using Content.Client.IconSmoothing;
using Content.Shared._KS14.Fluids.Pools;
using Content.Shared._KS14.IoC;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Fluids.Pools;

/// <summary>
///     Gives puddles of blood a pool that widens with what is in them (<see cref="KsPuddlePoolVisualsComponent"/>), where
///         they started (<see cref="KsPuddleOriginComponent"/>). The pool is a layer over the puddle's own, which shows once
///         the puddle joins the ones next to it. <see cref="KsPuddlePoolOverlay"/> draws both, merged with those of the
///         puddles around; the sprite itself is for what else draws it, such as an examine window, and for clicking.
/// </summary>
public sealed partial class KsPuddlePoolSystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private SystemCollectionHookManager _systemCollectionHookManager = default!;
    [Dependency] private IconSmoothSystem _iconSmoothSystem = default!;
    [Dependency] private KsPredictedSpillSystem _predictedSpillSystem = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<IconSmoothComponent> _iconSmoothQuery = default!;
    [Dependency] private EntityQuery<KsPuddlePoolComponent> _poolQuery = default!;
    [Dependency] private EntityQuery<KsPuddleOriginComponent> _originQuery = default!;
    [Dependency] private EntityQuery<PuddleComponent> _puddleQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    /// <summary>
    ///     The layer <see cref="PuddleSystem"/> and <see cref="IconSmoothSystem"/> draw a puddle with.
    /// </summary>
    public const int PuddleLayer = 0;

    private static readonly ProtoId<ShaderPrototype> LayerShader = "KsPuddlePoolLayer";

    /// <summary>
    ///     On the layers of every pool, so that hiding them all at once is one uniform.
    /// </summary>
    private ShaderInstance _layerShader = default!;

    /// <summary>
    ///     Which pass of drawing the merged pools is under way, 0 when none is: between the overlay's drawing them and
    ///         the end of the sprites of that viewport.
    /// </summary>
    private int _pass;

    private int _lastPass;

    public override void Initialize()
    {
        base.Initialize();

        // So that a pool is first drawn with its surroundings known: it would fade away in view otherwise.
        UpdatesAfter.Add(typeof(AppearanceSystem));
        UpdatesAfter.Add(typeof(IconSmoothSystem));

        _layerShader = ProtoMan.Index(LayerShader).InstanceUnique();
        _systemCollectionHookManager.HookAction(OnDependenciesReady);
    }

    private void OnDependenciesReady(IDependencyCollection dependencyCollection)
    {
        var overlay = new KsPuddlePoolOverlay();
        dependencyCollection.InjectDependencies(overlay, oneOff: true);
        overlay.LoadShaders();
        _overlayManager.AddOverlay(overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayManager.KsRemoveAndDisposeOverlay<KsPuddlePoolOverlay>();
        _layerShader.Dispose();
    }

    /// <summary>
    ///     The overlay has drawn the pools of a viewport, whose sprites come next: those leave theirs out.
    /// </summary>
    internal void BeginPass()
    {
        _pass = ++_lastPass;
        _layerShader.SetParameter("hidden", 1f);
    }

    /// <summary>
    ///     How a pool has been drawn in this pass, for what is drawn later in it.
    /// </summary>
    internal void SetMerged(KsPuddlePoolComponent poolComponent, Texture texture, Box2 box, UIBox2 region)
        => poolComponent.Merged = new KsMergedPool(_pass, texture, box, region);

    internal bool TryGetMerged(KsPuddlePoolComponent poolComponent, out KsMergedPool merged)
    {
        merged = poolComponent.Merged;
        return _pass != 0 && merged.Pass == _pass;
    }

    internal void EndPass()
    {
        if (_pass == 0)
            return;

        _pass = 0;
        _layerShader.SetParameter("hidden", 0f);
    }

    // After it has settled whether the puddle is big enough to join others.
    [SubscribeLocalEvent(after: [typeof(PuddleSystem)])]
    private void OnAppearanceChange(Entity<KsPuddlePoolVisualsComponent> entity, ref AppearanceChangeEvent args)
    {
        if (args.Sprite is not { } spriteComponent || !_puddleQuery.TryComp(entity, out var puddleComponent))
            return;

        if (!_solutionContainerSystem.ResolveSolution(entity.Owner, puddleComponent.SolutionName, ref puddleComponent.Solution, out var solution) ||
            !Pools(solution))
        {
            RemovePool((entity.Owner, spriteComponent));
            return;
        }

        if (!_poolQuery.TryComp(entity, out var poolComponent))
            poolComponent = AddPool(entity, spriteComponent);

        var volume = args.AppearanceData.TryGetValue(PuddleVisuals.CurrentVolume, out var volumeData) ? (float)volumeData : 0f;
        volume = Math.Clamp(_predictedSpillSystem.GetDrawnVolume(entity, volume), 0f, 1f);

        // The area is what goes with the volume.
        poolComponent.TargetStage = (int)MathF.Round(MathF.Sqrt(volume) * (entity.Comp.Stages - 1));
        poolComponent.Joined = HasJoined(entity);
    }

    [SubscribeLocalEvent]
    private void OnIconSmoothed(Entity<KsPuddlePoolVisualsComponent> entity, ref KsIconSmoothedEvent args)
    {
        if (_poolQuery.TryComp(entity, out var poolComponent))
            poolComponent.Joined = HasJoined(entity);
    }

    // It arrives with the puddle, but not necessarily before the pool is added.
    [SubscribeLocalEvent]
    private void OnOriginState(Entity<KsPuddleOriginComponent> entity, ref AfterAutoHandleStateEvent args)
    {
        if (_poolQuery.HasComp(entity) && _spriteQuery.TryComp(entity, out var spriteComponent))
            _spriteSystem.LayerSetOffset((entity.Owner, spriteComponent), KsPuddlePoolLayers.Pool, GetPoolOffset(entity));
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<KsPuddlePoolComponent, KsPuddlePoolVisualsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var poolComponent, out var visualsComponent, out var spriteComponent))
        {
            var targetJoining = poolComponent.Joined ? 1f : 0f;
            if (poolComponent.Shown && poolComponent.Stage == poolComponent.TargetStage && poolComponent.Joining == targetJoining)
                continue;

            if (poolComponent.Shown)
            {
                poolComponent.Stage = MoveTowards(poolComponent.Stage, poolComponent.TargetStage, visualsComponent.StagesPerSecond * frameTime);
                poolComponent.Joining = MoveTowards(poolComponent.Joining, targetJoining, frameTime / (float)visualsComponent.JoinTime.TotalSeconds);
            }
            else
            {
                poolComponent.Shown = true;
                poolComponent.Stage = poolComponent.TargetStage;
                poolComponent.Joining = targetJoining;
            }

            DrawPool((uid, poolComponent, spriteComponent));
        }
    }

    private void DrawPool(Entity<KsPuddlePoolComponent, SpriteComponent> entity)
    {
        var poolComponent = entity.Comp1;
        var sprite = (entity.Owner, entity.Comp2);
        _spriteSystem.LayerSetRsiState(sprite, KsPuddlePoolLayers.Pool, $"pool-{poolComponent.Shape}-{(int)MathF.Round(poolComponent.Stage)}");
        _spriteSystem.LayerSetVisible(sprite, PuddleLayer, poolComponent.Joining > 0f);
    }

    private KsPuddlePoolComponent AddPool(Entity<KsPuddlePoolVisualsComponent> entity, SpriteComponent spriteComponent)
    {
        // By the tile, so that a puddle looks the same when it is seen again, and as the one predicted for it did.
        var random = new System.Random(Transform(entity).LocalPosition.Floored().GetHashCode());

        var poolComponent = AddComp<KsPuddlePoolComponent>(entity);
        poolComponent.Shape = random.Next(entity.Comp.Shapes);

        var sprite = (entity.Owner, spriteComponent);
        var layer = _spriteSystem.AddRsiLayer(sprite, $"pool-{poolComponent.Shape}-0", entity.Comp.Sprite);
        _spriteSystem.LayerMapSet(sprite, KsPuddlePoolLayers.Pool, layer);
        _spriteSystem.LayerSetRotation(sprite, layer, Angle.FromDegrees(90 * random.Next(4)));
        _spriteSystem.LayerSetOffset(sprite, layer, GetPoolOffset(entity));
        spriteComponent.LayerSetShader(layer, _layerShader);
        spriteComponent.LayerSetShader(PuddleLayer, _layerShader);
        return poolComponent;
    }

    /// <summary>
    ///     On whole pixels, for its own to line up with those of the puddles.
    /// </summary>
    private Vector2 GetPoolOffset(EntityUid puddleUid)
        => _originQuery.TryComp(puddleUid, out var originComponent)
            ? (originComponent.Offset * EyeManager.PixelsPerMeter).Rounded() / EyeManager.PixelsPerMeter
            : Vector2.Zero;

    private void RemovePool(Entity<SpriteComponent> sprite)
    {
        if (!RemComp<KsPuddlePoolComponent>(sprite))
            return;

        _spriteSystem.RemoveLayer(sprite.AsNullable(), KsPuddlePoolLayers.Pool);
        _spriteSystem.LayerSetVisible(sprite.AsNullable(), PuddleLayer, true);
        sprite.Comp.LayerSetShader(PuddleLayer, (ShaderInstance?)null);
    }

    /// <summary>
    ///     Whether most of <paramref name="solution"/> is of what pools.
    /// </summary>
    private bool Pools(Solution solution)
    {
        var pooling = FixedPoint2.Zero;
        foreach (var (reagent, quantity) in solution.Contents)
        {
            if (ProtoMan.Index<ReagentPrototype>(reagent.Prototype).KsPools)
                pooling += quantity;
        }

        return pooling > solution.Volume * 0.5f;
    }

    private bool HasJoined(EntityUid puddleUid)
        => _iconSmoothQuery.TryComp(puddleUid, out var iconSmoothComponent) &&
           _iconSmoothSystem.KsJoinsItsKind((puddleUid, iconSmoothComponent));

    private static float MoveTowards(float value, float target, float maxStep)
        => value + Math.Clamp(target - value, -maxStep, maxStep);
}

public enum KsPuddlePoolLayers : byte
{
    Pool,
}
