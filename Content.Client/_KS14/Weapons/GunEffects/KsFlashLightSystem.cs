using System.Numerics;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Weapons.GunEffects;
using Robust.Client.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.Map;
using Robust.Shared.Utility;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     Shows <see cref="KsFlashLight"/>s: puts them on client-side effects or at a spot of their own, fades them, and keeps
///         how many shine at once within <see cref="KsCCVars.GunFlashLightsMax"/>.
/// </summary>
public sealed partial class KsFlashLightSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private PointLightSystem _pointLightSystem = default!;
    [Dependency] private EntityQuery<PointLightComponent> _pointLightQuery = default!;

    /// <summary>
    ///     How much of the budget lights that could be missed may use.
    /// </summary>
    private const float MinorBudgetShare = 2f / 3f;

    private bool _enabled;
    private int _maxLights;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, KsCCVars.GunFlashLights, value => _enabled = value, true);
        Subs.CVar(_configurationManager, KsCCVars.GunFlashLightsMax, value => _maxLights = value, true);
    }

    /// <summary>
    ///     Gives a client-side effect a flash light, which follows it.
    /// </summary>
    /// <param name="offset">Where the light is from the effect, in the effect's own frame.</param>
    public void AddTo(EntityUid uid, KsFlashLight light, Vector2 offset)
    {
        DebugTools.Assert(IsClientSide(uid), "A flash light takes over its entity's point light, so it only goes on effects.");

        if (HasRoom(minor: false))
            Attach(uid, light, offset, deleteEntity: false);
    }

    /// <summary>
    ///     Makes a flash light at a spot.
    /// </summary>
    /// <param name="minor">Whether it is among the first to be left out when there are many.</param>
    public void SpawnAt(EntityCoordinates coordinates, KsFlashLight light, bool minor = false)
    {
        if (HasRoom(minor))
            Attach(Spawn(null, coordinates), light, Vector2.Zero, deleteEntity: true);
    }

    /// <summary>
    ///     How bright a flash light is at a point of its life, both from 0 to 1: a spike held for a moment, then a fall that
    ///         is fast at first.
    /// </summary>
    public static float GetBrightness(float progress)
    {
        const float holdUntil = 0.15f;

        var left = 1f - Math.Clamp((progress - holdUntil) / (1f - holdUntil), 0f, 1f);
        return left * left;
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = EntityQueryEnumerator<KsFlashLightComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            // Ended in an earlier frame of this tick, and not yet taken off
            if (component.LifeStage > ComponentLifeStage.Running)
                continue;

            var progress = component.Age / (float)component.Light.Duration.TotalSeconds;
            component.Age += frameTime;

            if (progress < 1f)
                _pointLightSystem.SetEnergy(uid, component.Light.Energy * GetBrightness(progress));
            else
                End((uid, component));
        }
    }

    private bool HasRoom(bool minor)
    {
        return _enabled && Count<KsFlashLightComponent>() < (minor ? _maxLights * MinorBudgetShare : _maxLights);
    }

    private void Attach(EntityUid uid, KsFlashLight light, Vector2 offset, bool deleteEntity)
    {
        var component = EnsureComp<KsFlashLightComponent>(uid);
        component.Light = light;
        component.DeleteEntity = deleteEntity;

        var pointLightComponent = _pointLightSystem.EnsureLight(uid);
        _pointLightSystem.SetColor(uid, light.Color, pointLightComponent);
        _pointLightSystem.SetRadius(uid, light.Radius, pointLightComponent);
        _pointLightSystem.SetEnergy(uid, light.Energy, pointLightComponent);
        _pointLightSystem.SetOffset(uid, offset, pointLightComponent);
    }

    private void End(Entity<KsFlashLightComponent> entity)
    {
        if (entity.Comp.DeleteEntity)
        {
            QueueDel(entity);
            return;
        }

        if (_pointLightQuery.TryComp(entity, out var pointLightComponent))
            _pointLightSystem.SetEnabled(entity, false, pointLightComponent);

        RemCompDeferred(entity, entity.Comp);
    }
}
