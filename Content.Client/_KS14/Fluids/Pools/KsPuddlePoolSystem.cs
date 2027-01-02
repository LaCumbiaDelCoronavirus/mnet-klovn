using Content.Client._KS14.IconSmoothing;
using Content.Client.Fluids;
using Content.Client.IconSmoothing;
using Content.Shared._KS14.Fluids.Pools;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.FixedPoint;
using Content.Shared.Fluids;
using Content.Shared.Fluids.Components;
using Robust.Client.GameObjects;

namespace Content.Client._KS14.Fluids.Pools;

/// <summary>
///     Draws puddles of blood as pools that widen with what is in them (<see cref="KsPuddlePoolVisualsComponent"/>). The
///         pool is a layer over the puddle's own, which is hidden meanwhile: a see-through liquid would show both. Once
///         the puddle joins the ones next to it the pool fades away over it.
/// </summary>
public sealed partial class KsPuddlePoolSystem : EntitySystem
{
    [Dependency] private IconSmoothSystem _iconSmoothSystem = default!;
    [Dependency] private KsPredictedSpillSystem _predictedSpillSystem = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<IconSmoothComponent> _iconSmoothQuery = default!;
    [Dependency] private EntityQuery<KsPuddlePoolComponent> _poolQuery = default!;
    [Dependency] private EntityQuery<PuddleComponent> _puddleQuery = default!;

    /// <summary>
    ///     The layer <see cref="PuddleSystem"/> and <see cref="IconSmoothSystem"/> draw a puddle with.
    /// </summary>
    private const int PuddleLayer = 0;

    public override void Initialize()
    {
        base.Initialize();

        // So that a pool is first drawn with its surroundings known: it would fade away in view otherwise.
        UpdatesAfter.Add(typeof(AppearanceSystem));
        UpdatesAfter.Add(typeof(IconSmoothSystem));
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

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<KsPuddlePoolComponent, KsPuddlePoolVisualsComponent, SpriteComponent>();
        while (query.MoveNext(out var uid, out var poolComponent, out var visualsComponent, out var spriteComponent))
        {
            var targetOpacity = poolComponent.Joined ? 0f : 1f;
            if (poolComponent.Shown && poolComponent.Stage == poolComponent.TargetStage && poolComponent.Opacity == targetOpacity)
                continue;

            if (poolComponent.Shown)
            {
                poolComponent.Stage = MoveTowards(poolComponent.Stage, poolComponent.TargetStage, visualsComponent.StagesPerSecond * frameTime);
                poolComponent.Opacity = MoveTowards(poolComponent.Opacity, targetOpacity, frameTime / (float)visualsComponent.FadeTime.TotalSeconds);
            }
            else
            {
                poolComponent.Shown = true;
                poolComponent.Stage = poolComponent.TargetStage;
                poolComponent.Opacity = targetOpacity;
            }

            DrawPool((uid, poolComponent, spriteComponent));
        }
    }

    private void DrawPool(Entity<KsPuddlePoolComponent, SpriteComponent> entity)
    {
        var poolComponent = entity.Comp1;
        var sprite = (entity.Owner, entity.Comp2);
        _spriteSystem.LayerSetRsiState(sprite, KsPuddlePoolLayers.Pool, $"pool-{poolComponent.Shape}-{(int)MathF.Round(poolComponent.Stage)}");
        _spriteSystem.LayerSetColor(sprite, KsPuddlePoolLayers.Pool, Color.White.WithAlpha(poolComponent.Opacity));
        _spriteSystem.LayerSetVisible(sprite, KsPuddlePoolLayers.Pool, poolComponent.Opacity > 0f);
        _spriteSystem.LayerSetVisible(sprite, PuddleLayer, poolComponent.Opacity < 1f);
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
        _spriteSystem.LayerSetVisible(sprite, layer, false);
        return poolComponent;
    }

    private void RemovePool(Entity<SpriteComponent?> sprite)
    {
        if (!RemComp<KsPuddlePoolComponent>(sprite))
            return;

        _spriteSystem.RemoveLayer(sprite, KsPuddlePoolLayers.Pool);
        _spriteSystem.LayerSetVisible(sprite, PuddleLayer, true);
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
