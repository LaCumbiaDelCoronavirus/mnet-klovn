using System.Numerics;
using Content.Client._KS14.Explosion.Effects;
using Content.Client._KS14.Particles;
using Content.Shared._KS14.Particles;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared._KS14.Explosion.Visuals;
using Robust.Shared.Map;
using Robust.Shared.Random;

namespace Content.Client._KS14.Explosion.Shockwave;

/// <summary>
///     The dust a shockwave knocks off the floor and walls as it passes (<see cref="KsShockwaveDust"/>).
/// </summary>
public sealed partial class KsShockwaveDustSystem : EntitySystem
{
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private KsExplosionGroundSystem _groundSystem = default!;
    [Dependency] private KsExplosionStageSystem _stageSystem = default!;
    [Dependency] private KsParticlesSystem _particlesSystem = default!;

    /// <summary>
    ///     How far in front of a wall's face its dust starts, metres.
    /// </summary>
    private const float WallGap = 0.15f;

    /// <summary>
    ///     One step of one wave.
    /// </summary>
    private readonly record struct Kick(
        Entity<KsParticlesComponent, KsParticleEmitterComponent> Emitter,
        KsShockwaveDust Dust,
        MapId MapId,
        float Scale);

    /// <summary>
    ///     Raises dust from what <paramref name="front"/> ran over.
    /// </summary>
    /// <param name="emitterUid">The wave's own emitter, made here when first needed.</param>
    public void Raise(Entity<KsExplosionEffectComponent> effect, MapId mapId, in KsShockwaveFront front, ref EntityUid? emitterUid)
    {
        if (effect.Comp.Visuals.ShockwaveDust is not { } dust || !_particlesSystem.Enabled || !_stageSystem.IsInView(effect))
            return;

        if (emitterUid == null || TerminatingOrDeleted(emitterUid.Value))
        {
            // Attached to the effect, so that it cannot outlive it.
            emitterUid = _particlesSystem.SpawnLocal(dust.Particles, new EntityCoordinates(effect.Owner, Vector2.Zero), once: true);
            // The last of it is raised as the wave ends.
            effect.Comp.LastUntil(front.Curve.Duration + ProtoMan.Index(dust.Particles).Lifespan.MaxFloat);
        }

        if (!TryComp<KsParticlesComponent>(emitterUid, out var particlesComponent) ||
            !TryComp<KsParticleEmitterComponent>(emitterUid, out var emitterComponent))
            return;

        var kick = new Kick((emitterUid.Value, particlesComponent, emitterComponent), dust, mapId, KsExplosionStageSystem.GetCrowdScale(effect.Comp.Crowd));
        RaiseFromFloor(kick, front);
        RaiseFromWalls(kick, front);
    }

    private void RaiseFromFloor(in Kick kick, in KsShockwaveFront front)
    {
        var innerSquared = front.InnerRadius * front.InnerRadius;
        var outerSquared = front.OuterRadius * front.OuterRadius;
        var area = MathF.PI * (outerSquared - innerSquared);
        var count = Round(area * kick.Dust.FloorDensity * front.Curve.GetStrength((front.InnerRadius + front.OuterRadius) / 2f) * kick.Scale);

        for (var i = 0; i < count; i++)
        {
            // Evenly over the area of the ring.
            var radius = MathF.Sqrt(MathHelper.Lerp(innerSquared, outerSquared, _random.NextFloat()));
            var position = front.Center + _random.NextAngle().ToVec() * radius;
            if (front.TryCross(position, out var direction, out _))
                Puff(kick, position, position, direction * kick.Dust.Speed);
        }
    }

    private void RaiseFromWalls(in Kick kick, in KsShockwaveFront front)
    {
        const float rayStep = MathF.Tau / KsShockwaveReach.RayCount;
        for (var i = 0; i < KsShockwaveReach.RayCount; i++)
        {
            var ray = front.Reach[i];
            if (ray.WallNormal is not { } wallNormal || ray.Distance <= front.InnerRadius || ray.Distance > front.OuterRadius)
                continue;

            // What of the wall this ray stands for.
            var length = ray.Distance * rayStep;
            var count = Round(length * kick.Dust.WallDensity * front.Curve.GetStrength(ray.Distance) * kick.Scale);
            var normal = front.Rotation.RotateVec(wallNormal);
            for (var j = 0; j < count; j++)
            {
                var angle = front.Rotation + KsShockwaveReach.GetRayAngle(i) + new Angle((_random.NextFloat() - 0.5f) * rayStep);
                var position = front.Center + angle.ToVec() * ray.Distance + normal * WallGap;
                // A wall has no floor under it to go by: the floor in front of it does.
                Puff(kick, position, position + normal * 0.5f, normal * kick.Dust.Speed);
            }
        }
    }

    /// <summary>
    ///     One particle, if the ground at <paramref name="groundPosition"/> gives off dust.
    /// </summary>
    private void Puff(in Kick kick, Vector2 position, Vector2 groundPosition, Vector2 velocity)
    {
        var ground = _groundSystem.Read(new MapCoordinates(groundPosition, kick.MapId));
        if (!ground.Exists)
            return;

        var (tint, amount) = ground.GetMaterial(KsExplosionMaterial.Dust);
        if (_random.NextFloat() >= amount)
            return;

        _particlesSystem.EmitLocal(kick.Emitter, position, velocity * _random.NextFloat(0.4f, 1f), tint);
    }

    /// <summary>
    ///     To a whole number, up as often as its fraction says.
    /// </summary>
    private int Round(float value)
    {
        return (int)(value + _random.NextFloat());
    }
}
