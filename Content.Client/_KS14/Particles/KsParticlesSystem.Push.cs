using System.Numerics;
using Content.Shared._KS14.Explosion.Shockwave;
using Content.Shared._KS14.Particles;
using Robust.Shared.Map;

namespace Content.Client._KS14.Particles;

/// <summary>
///     Shockwaves shoving the particles that are already in the air
///         (<see cref="KsParticlesPrototype.ShockwavePush"/>): one change of velocity as the wave passes, which the
///         particle's own friction then wears down.
/// </summary>
public sealed partial class KsParticlesSystem
{
    /// <summary>
    ///     Particles this much older than a wave, seconds, or less came out of its own blast.
    /// </summary>
    private const float PushAgeMargin = 0.15f;

    /// <summary>
    ///     Pushes every particle that <paramref name="front"/> ran over this step.
    /// </summary>
    /// <param name="waveSerial">Tells one wave from another, so that one cannot push a particle twice by having its
    ///         own push carry it into the next step's stretch.</param>
    /// <param name="waveAge">Seconds since the blast.</param>
    public void Push(MapId mapId, in KsShockwaveFront front, int waveSerial, float waveAge)
    {
        var query = EntityQueryEnumerator<KsParticleEmitterComponent>();
        while (query.MoveNext(out var emitterComponent))
        {
            if (emitterComponent.Prototype is not { ShockwavePush: > 0f } prototype ||
                emitterComponent.MapId != mapId ||
                emitterComponent.Alive == 0 ||
                !Touches(emitterComponent.WorldBounds, front))
                continue;

            PushParticles(emitterComponent, prototype, front, waveSerial, waveAge + PushAgeMargin);
        }
    }

    /// <summary>
    ///     Whether any of <paramref name="bounds"/> can be in the stretch.
    /// </summary>
    private static bool Touches(Box2 bounds, in KsShockwaveFront front)
    {
        var nearest = Vector2.Clamp(front.Center, bounds.BottomLeft, bounds.TopRight) - front.Center;
        var farthest = Vector2.Max(Vector2.Abs(bounds.BottomLeft - front.Center), Vector2.Abs(bounds.TopRight - front.Center));
        return nearest.LengthSquared() <= front.OuterRadius * front.OuterRadius &&
               farthest.LengthSquared() > front.InnerRadius * front.InnerRadius;
    }

    private static void PushParticles(
        KsParticleEmitterComponent emitterComponent,
        KsParticlesPrototype prototype,
        in KsShockwaveFront front,
        int waveSerial,
        float youngest)
    {
        // A local emitter's particles are in its own frame.
        var local = prototype.Space == KsParticleSpace.Local;
        var matrix = local ? emitterComponent.Matrix : Matrix3x2.Identity;
        if (!Matrix3x2.Invert(matrix, out var inverse))
            return;

        var particles = emitterComponent.Particles;
        for (var i = 0; i < emitterComponent.Alive; i++)
        {
            ref var particle = ref particles[i];
            if (particle.Stuck || particle.Age <= youngest || particle.PushedBy == waveSerial)
                continue;

            var position = new Vector2(particle.Position.X, particle.Position.Y);
            if (local)
                position = Vector2.Transform(position, matrix);

            if (!front.TryCross(position, out var direction, out var strength))
                continue;

            var change = direction * (prototype.ShockwavePush * strength);
            if (local)
                change = Vector2.TransformNormal(change, inverse);

            particle.Velocity += new Vector3(change, 0f);
            particle.PushedBy = waveSerial;
            emitterComponent.BoundsDirty = true;
        }
    }
}
