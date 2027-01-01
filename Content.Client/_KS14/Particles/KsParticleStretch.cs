using System.Numerics;
using Content.Shared._KS14.Particles;

namespace Content.Client._KS14.Particles;

/// <summary>
///     The shape of a particle drawn stretched along its motion (<see cref="KsParticlesPrototype.Stretch"/>).
/// </summary>
public static class KsParticleStretch
{
    private const float StillSpeedSquared = 0.0001f;

    /// <summary>
    ///     Turns a particle's x axis along <paramref name="velocity"/> and adds speed times
    ///         <paramref name="stretch"/> to its width. One that is all but still is left as it was.
    /// </summary>
    /// <param name="rotation">Radians, counter-clockwise, as it is drawn.</param>
    public static void Apply(Vector2 velocity, float stretch, ref Vector2 size, ref float rotation)
    {
        var speedSquared = velocity.LengthSquared();
        if (speedSquared <= StillSpeedSquared)
            return;

        size.X += MathF.Sqrt(speedSquared) * stretch;
        rotation = MathF.Atan2(velocity.Y, velocity.X);
    }
}
