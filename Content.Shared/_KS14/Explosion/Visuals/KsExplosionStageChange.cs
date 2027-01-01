using Content.Shared._KS14.Particles;
using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.Explosion.Visuals;

/// <summary>
///     How one kind of particles differs from the <see cref="KsExplosionVisualsPrototype.Tiers"/> an explosion's visuals
///         inherited, in every tier that has it.
/// </summary>
[DataDefinition]
public sealed partial class KsExplosionStageChange
{
    /// <summary>
    ///     What it throws out instead. Null keeps the particles.
    /// </summary>
    [DataField]
    public ProtoId<KsParticlesPrototype>? Particles;

    /// <summary>
    ///     Multiplies the stage's own amount. Zero leaves the stage out.
    /// </summary>
    [DataField]
    public float Amount = 1f;

    /// <summary>
    ///     What the particles are instead, such as None where what flies is not the floor. Null keeps it.
    /// </summary>
    [DataField]
    public KsExplosionMaterial? Material;
}
