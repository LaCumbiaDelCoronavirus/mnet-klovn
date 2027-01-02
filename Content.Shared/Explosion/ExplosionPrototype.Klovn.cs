using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Whitelist;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared.Explosion;

public sealed partial class ExplosionPrototype
{
    /// <summary>
    ///     What this explosion leaves undamaged, such as the walls an anti-personnel round shouldn't breach. Null spares
    ///         nothing.
    /// </summary>
    [DataField]
    public EntityWhitelist? KsSpared;

    /// <summary>
    ///     Exceptions to <see cref="KsSpared"/>: damaged even when they match it. Null makes no exceptions.
    /// </summary>
    [DataField]
    public EntityWhitelist? KsNotSpared;

    /// <summary>
    ///     Joules put at once into the temperature of each thing it reaches, per fire stack it gives
    ///         (<see cref="FireStacks"/>), whether or not that thing can burn. Most explosions heat nothing themselves and
    ///         leave it to the fire they start.
    /// </summary>
    [DataField]
    public float KsBodyHeatPerFireStack;

    /// <summary>
    ///     Joules put at once into each solution of each thing it reaches, puddles included, per fire stack it gives
    ///         (<see cref="FireStacks"/>). A thing with a temperature that <see cref="KsBodyHeatPerFireStack"/> went to gets
    ///         none, so a mob's blood isn't heated apart from its body, however much of the body heat its protection stopped.
    /// </summary>
    [DataField]
    public float KsSolutionHeatPerFireStack;

    /// <summary>
    ///     A body within this many tiles of where it went off is gibbed outright, whatever its health and armour. Zero gibs
    ///         nothing.
    /// </summary>
    [DataField]
    public float KsGibRadius;

    /// <summary>
    ///     How this explosion looks. Null leaves it to upstream's fire overlay and light.
    /// </summary>
    [DataField]
    public ProtoId<KsExplosionVisualsPrototype>? KsVisuals = "KsExplosionFire";

    /// <summary>
    ///     The look this explosion is drawn in, in place of the default one. A <c>KsExplosionLook</c> component on what
    ///         exploded goes over this. Null leaves it at the default.
    /// </summary>
    [DataField]
    public ProtoId<KsExplosionLookPrototype>? KsLook;

    /// <summary>
    ///     The <see cref="Sound"/> of an explosion over at least <see cref="KsLargeSoundIterationThreshold"/> rings of
    ///         tiles. Null plays <see cref="Sound"/> however big it is, as a type with a sound of its own should.
    /// </summary>
    [DataField]
    public SoundSpecifier? KsLargeSound = new SoundCollectionSpecifier("KsExplosionLarge",
        AudioParams.Default.WithMaxDistance(40f).WithReferenceDistance(8f).WithVariation(0.08f));

    /// <summary>
    ///     The <see cref="SoundFar"/> of an explosion over at least <see cref="KsLargeSoundIterationThreshold"/> rings of
    ///         tiles. Null plays <see cref="SoundFar"/> however big it is.
    /// </summary>
    [DataField]
    public SoundSpecifier? KsLargeSoundFar = new SoundCollectionSpecifier("KsExplosionFar", AudioParams.Default.WithVolume(2f).WithVariation(0.08f));

    /// <summary>
    ///     How many rings of tiles an explosion spreads over to sound large.
    /// </summary>
    [DataField]
    public int KsLargeSoundIterationThreshold = 10;

    /// <summary>
    ///     What an explosion over <paramref name="rings"/> rings of tiles sounds like to those near it.
    /// </summary>
    public SoundSpecifier KsGetSound(int rings)
    {
        if (rings < SmallSoundIterationThreshold)
            return SmallSound;

        return rings >= KsLargeSoundIterationThreshold && KsLargeSound is { } largeSound ? largeSound : Sound;
    }

    /// <summary>
    ///     What an explosion over <paramref name="rings"/> rings of tiles sounds like to those out of range of
    ///         <see cref="KsGetSound"/>.
    /// </summary>
    public SoundSpecifier KsGetSoundFar(int rings)
    {
        if (rings < SmallSoundIterationThreshold)
            return SmallSoundFar;

        return rings >= KsLargeSoundIterationThreshold && KsLargeSoundFar is { } largeSoundFar ? largeSoundFar : SoundFar;
    }
}
