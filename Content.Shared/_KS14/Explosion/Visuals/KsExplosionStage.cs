using Content.Shared._KS14.Particles;
using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.Explosion.Visuals;

/// <summary>
///     One puff of particles from an explosion's centre, some time into it.
/// </summary>
[DataDefinition]
public sealed partial record KsExplosionStage
{
    /// <summary>
    ///     What it throws out. One that isn't one-shot is cut off when the rest of the explosion's effects are over.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<KsParticlesPrototype> Particles;

    /// <summary>
    ///     How long after the explosion starts.
    /// </summary>
    [DataField]
    public TimeSpan Delay;

    /// <summary>
    ///     Multiplies how many particles spawn.
    /// </summary>
    [DataField]
    public float Amount = 1f;

    /// <summary>
    ///     The particles' speed multiplier per metre of the explosion's radius. Null leaves their speed alone.
    /// </summary>
    [DataField]
    public float? SpeedPerRadius;

    /// <summary>
    ///     The scale of the whole puff per metre of the explosion's radius. Null leaves it alone.
    /// </summary>
    [DataField]
    public float? ScalePerRadius;

    /// <summary>
    ///     Plays only with a floor under the explosion's centre.
    /// </summary>
    [DataField]
    public bool OnGroundOnly;

    /// <summary>
    ///     Plays only without a floor under the explosion's centre.
    /// </summary>
    [DataField]
    public bool OffGroundOnly;

    /// <summary>
    ///     Colours the particles like the floor under the explosion's centre: what was blown out of it.
    /// </summary>
    [DataField]
    public bool FloorTint;

    /// <summary>
    ///     Part of the flash: left out for a player who turned flashes off.
    /// </summary>
    [DataField]
    public bool Flash;

    /// <summary>
    ///     The most other explosions that can have just gone off close by for it to still play. Null always plays.
    /// </summary>
    [DataField]
    public int? MaxCrowd = 7;

    /// <summary>
    ///     This stage as <paramref name="change"/> has it.
    /// </summary>
    public KsExplosionStage With(KsExplosionStageChange change)
    {
        return this with
        {
            Particles = change.Particles ?? Particles,
            Amount = Amount * change.Amount,
            FloorTint = FloorTint && !change.NoFloorTint,
        };
    }
}
