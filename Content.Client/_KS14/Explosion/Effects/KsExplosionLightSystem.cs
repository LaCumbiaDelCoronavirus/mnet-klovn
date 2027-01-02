using System.Numerics;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Visuals;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Gives an explosion its light, and runs it along its <see cref="KsExplosionLightCurve"/>.
/// </summary>
public sealed partial class KsExplosionLightSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private PointLightSystem _pointLightSystem = default!;
    [Dependency] private EntityQuery<KsExplosionLightComponent> _lightQuery = default!;
    [Dependency] private EntityQuery<PointLightComponent> _pointLightQuery = default!;

    public static readonly EntProtoId LightPrototype = "KsExplosionLight";

    private bool _flash;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, KsCCVars.ExplosionFlash, value => _flash = value, true);
    }

    /// <param name="effect">The explosion.</param>
    /// <param name="fireColor">Its type's own light colour. A transparent one means no light.</param>
    public void Start(Entity<KsExplosionEffectComponent> effect, Color fireColor)
    {
        if (fireColor.A <= 0f)
            return;

        fireColor = effect.Comp.Visuals.LightColor ?? fireColor;
        var lightUid = SpawnAttachedTo(LightPrototype, new EntityCoordinates(effect.Owner, Vector2.Zero));
        var lightComponent = AddComp<KsExplosionLightComponent>(lightUid);
        lightComponent.Curve = new KsExplosionLightCurve(
            effect.Comp.Rings,
            HasEmber: effect.Comp.Tier >= KsExplosionTier.Normal,
            _flash,
            effect.Comp.Visuals.FlashColor ?? fireColor,
            fireColor,
            effect.Comp.Visuals.EmberColor ?? fireColor,
            effect.Comp.Visuals.LightDuration);

        effect.Comp.LightUid = lightUid;
        effect.Comp.LastUntil(lightComponent.Curve.Duration);
        Apply(lightUid, lightComponent.Curve.Evaluate(0f));
    }

    public void Advance(Entity<KsExplosionEffectComponent> effect)
    {
        if (effect.Comp.LightUid is not { } lightUid || !_lightQuery.TryComp(lightUid, out var lightComponent))
            return;

        // Smoke can go on for seconds after this.
        if (effect.Comp.Age >= lightComponent.Curve.Duration)
        {
            QueueDel(lightUid);
            effect.Comp.LightUid = null;
            return;
        }

        Apply(lightUid, lightComponent.Curve.Evaluate(effect.Comp.Age));
    }

    private void Apply(EntityUid lightUid, KsExplosionLightCurve.Sample sample)
    {
        if (!_pointLightQuery.TryComp(lightUid, out var pointLightComponent))
            return;

        _pointLightSystem.SetEnergy(lightUid, sample.Energy, pointLightComponent);
        _pointLightSystem.SetColor(lightUid, sample.Color, pointLightComponent);

        // Whole tiles: every change of radius updates the light tree.
        _pointLightSystem.SetRadius(lightUid, MathF.Ceiling(sample.Radius), pointLightComponent);
    }
}
