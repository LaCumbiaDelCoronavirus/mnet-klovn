using System.Numerics;
using Content.Client._KS14.GroundEffect;
using Content.Client._KS14.Particles;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Visuals;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Throws out an explosion's particles, each stage at its time. Fewer where several explosions go off together, and
///         none where nobody would see them.
/// </summary>
public sealed partial class KsExplosionStageSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private KsExplosionGroundSystem _groundSystem = default!;
    [Dependency] private KsParticlesSystem _particlesSystem = default!;

    /// <summary>
    ///     How quickly particles thin out with each explosion around, and the least of them that is left.
    /// </summary>
    private const float CrowdThinning = 0.35f;

    private const float MinCrowdScale = 0.25f;

    /// <summary>
    ///     How far outside a view an explosion's edge can be and still have particles, in metres.
    /// </summary>
    private const float ViewMargin = 4f;

    private bool _flash;
    private bool _cull;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, KsCCVars.ExplosionFlash, value => _flash = value, true);
        Subs.CVar(_configurationManager, KsCCVars.ExplosionParticleCull, value => _cull = value, true);
    }

    /// <summary>
    ///     How much of their usual particles explosions throw out with <paramref name="crowd"/> others around.
    /// </summary>
    public static float GetCrowdScale(int crowd) => MathF.Max(MinCrowdScale, 1f / (1f + CrowdThinning * crowd));

    public void Start(Entity<KsExplosionEffectComponent> effect)
    {
        var visuals = effect.Comp.Visuals;

        // Looked up now: by the time the debris flies, the blast may have taken the floor away.
        var ground = _groundSystem.Read(effect.Owner);
        effect.Comp.OnGround = ground.Exists;

        foreach (var stage in visuals.GetStages(effect.Comp.Tier))
            Add(effect.Comp, stage, ground, Color.White);

        foreach (var layer in ground.Layers)
        {
            foreach (var stage in layer.Surface.Throws)
                Add(effect.Comp, stage with { Amount = stage.Amount * visuals.GroundThrow }, ground, layer.Surface.ThrowTint * layer.Tint);
        }
    }

    /// <summary>
    ///     Has a stage play when it is due, as <paramref name="ground"/> changes it, if it plays there at all.
    /// </summary>
    private void Add(KsExplosionEffectComponent effect, KsExplosionStage stage, KsExplosionGround ground, Color tint)
    {
        var (materialTint, materialAmount) = ground.GetMaterial(stage.Material);
        stage = stage with { Amount = stage.Amount * materialAmount };
        if (stage.Amount <= 0f || !ShouldPlay(stage, effect, ground.Exists))
            return;

        effect.PendingStages.Add((stage, tint * materialTint));
        effect.LastUntil((float)stage.Delay.TotalSeconds);
    }

    private bool ShouldPlay(KsExplosionStage stage, KsExplosionEffectComponent effect, bool onGround)
    {
        return (_flash || !stage.Flash) &&
               (onGround ? !stage.OffGroundOnly : !stage.OnGroundOnly) &&
               (stage.MaxCrowd is not { } maxCrowd || effect.Crowd <= maxCrowd);
    }

    /// <summary>
    ///     Plays every stage that is due.
    /// </summary>
    public void Advance(Entity<KsExplosionEffectComponent> effect)
    {
        var pendingStages = effect.Comp.PendingStages;
        for (var i = pendingStages.Count - 1; i >= 0; i--)
        {
            var (stage, tint) = pendingStages[i];
            if (stage.Delay.TotalSeconds > effect.Comp.Age)
                continue;

            pendingStages.RemoveAt(i);
            Play(effect, stage, tint);
        }
    }

    private void Play(Entity<KsExplosionEffectComponent> effect, KsExplosionStage stage, Color tint)
    {
        if (!_particlesSystem.Enabled || !IsInView(effect))
            return;

        // Attached to the effect, so that nothing it throws out can outlive it.
        var coordinates = new EntityCoordinates(effect.Owner, Vector2.Zero);
        if (_particlesSystem.SpawnLocal(stage.Particles, coordinates, once: true) is not { } emitterUid)
            return;

        _particlesSystem.SetAmount(emitterUid, stage.Amount * GetCrowdScale(effect.Comp.Crowd));
        if (stage.SpeedPerRadius is { } speedPerRadius)
            _particlesSystem.SetSpeed(emitterUid, speedPerRadius * effect.Comp.Radius);
        if (stage.ScalePerRadius is { } scalePerRadius)
            _particlesSystem.SetScale(emitterUid, scalePerRadius * effect.Comp.Radius);
        _particlesSystem.SetColor(emitterUid, tint);

        if (ProtoMan.Index(stage.Particles).OneShotLifetime is { } lifetime)
            effect.Comp.LastUntil(effect.Comp.Age + (float)lifetime.TotalSeconds);
    }

    /// <summary>
    ///     Whether any of the explosion is near enough to something drawn last frame to be worth showing.
    /// </summary>
    public bool IsInView(Entity<KsExplosionEffectComponent> effect)
    {
        if (!_cull)
            return true;

        var coordinates = _transformSystem.GetMapCoordinates(effect.Owner);
        return KsGroundEffectMath.IsInAnyView(
            _particlesSystem.RecordedViews,
            _particlesSystem.RecordedViewCount,
            _particlesSystem.RecordedViewsOverflowed,
            coordinates.MapId,
            coordinates.Position,
            effect.Comp.Rings + ViewMargin);
    }
}
