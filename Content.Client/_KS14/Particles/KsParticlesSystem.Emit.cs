using System.Numerics;
using Content.Shared._KS14.Particles;

namespace Content.Client._KS14.Particles;

/// <summary>
///     Particles placed by the caller, rather than by the emitter's own rate.
/// </summary>
public sealed partial class KsParticlesSystem
{
    /// <summary>
    ///     Spawns <paramref name="count"/> particles of a <see cref="KsParticleSpace.World"/> emitter, whatever its
    ///         spawning rate says, spread evenly along the segment <paramref name="from"/> to <paramref name="to"/> (map
    ///         coordinates), the prototype's generators applied around each point. Honours the emitter's count, the
    ///         density cvar and the global alive budget. For an effect fed from outside, frame by frame: dust where a
    ///         wheel rolled since the last frame, so a fast one at a low frame rate leaves a continuous wake. A
    ///         <see cref="KsParticleSpace.Local"/> emitter spawns nothing.
    /// </summary>
    /// <param name="inheritedVelocity">Added to each particle's velocity, map frame, metres per second.</param>
    /// <param name="speedScale">Multiplies the prototype's velocity, on top of the component's speed.</param>
    /// <param name="tint">Multiplied into each particle's colour, unless the prototype has a gradient.</param>
    /// <returns>How many spawned.</returns>
    public int Emit(Entity<KsParticlesComponent, KsParticleEmitterComponent> emitter, Vector2 from, Vector2 to, Vector2 inheritedVelocity, float speedScale, Color tint, int count)
    {
        var particlesComponent = emitter.Comp1;
        var emitterComponent = emitter.Comp2;
        if (!_enabled || count <= 0 || emitterComponent.Prototype is not { } prototype)
            return 0;

        // A local emitter's particles are in its own frame, which a map position means nothing in.
        if (prototype.Space != KsParticleSpace.World)
            return 0;

        var extraVelocity = new Vector3(inheritedVelocity, 0f);
        var speed = particlesComponent.Speed * speedScale;
        var spawned = Reserve(particlesComponent, emitterComponent, prototype, count, exact: false);
        for (var i = 0; i < spawned; i++)
        {
            var origin = Vector2.Lerp(from, to, (i + 0.5f) / count);
            SpawnParticle(particlesComponent, emitterComponent, prototype, origin, extraVelocity, speed, tint);
        }

        return spawned;
    }

    /// <summary>
    ///     Spawns one particle of a <see cref="KsParticleSpace.Local"/> emitter at a place on the map, from where on it
    ///         moves with the emitter. Held to the same limits as <see cref="Emit"/>; a
    ///         <see cref="KsParticleSpace.World"/> emitter spawns nothing.
    /// </summary>
    /// <param name="position">Map frame.</param>
    /// <param name="velocity">Added to the prototype's own, map frame, metres per second.</param>
    public bool EmitLocal(Entity<KsParticlesComponent, KsParticleEmitterComponent> emitter, Vector2 position, Vector2 velocity, Color tint)
    {
        var particlesComponent = emitter.Comp1;
        var emitterComponent = emitter.Comp2;
        if (!_enabled || emitterComponent.Prototype is not { Space: KsParticleSpace.Local } prototype)
            return false;

        // It may not have had a frame yet to learn where it is.
        UpdateFrame(particlesComponent, emitterComponent, prototype, Transform(emitter.Owner));
        if (!Matrix3x2.Invert(emitterComponent.Matrix, out var inverse) ||
            Reserve(particlesComponent, emitterComponent, prototype, 1, exact: false) == 0)
            return false;

        var extraVelocity = new Vector3(Vector2.TransformNormal(velocity, inverse), 0f);
        SpawnParticle(particlesComponent, emitterComponent, prototype, Vector2.Transform(position, inverse), extraVelocity, particlesComponent.Speed, tint);
        return true;
    }
}
