namespace Content.Shared._KS14.Explosion.Visuals;

/// <summary>
///     What the particles of a <see cref="KsExplosionStage"/> are made of, where that depends on what the explosion went
///         off on. See <see cref="KsExplosionSurfacePrototype.Materials"/>.
/// </summary>
public enum KsExplosionMaterial : byte
{
    /// <summary>
    ///     The explosion's own: flash, sparks, shrapnel. The same everywhere.
    /// </summary>
    None,

    /// <summary>
    ///     Pieces of the ground.
    /// </summary>
    Debris,

    /// <summary>
    ///     What the blast drives off the ground.
    /// </summary>
    Dust,

    /// <summary>
    ///     What burnt. Hangs only where there is air.
    /// </summary>
    Smoke,
}

/// <summary>
///     How a surface changes the particles of one <see cref="KsExplosionMaterial"/>.
/// </summary>
[DataDefinition]
public sealed partial record KsExplosionMaterialChange
{
    /// <summary>
    ///     Multiplied into the particles' own colours, so it can only darken them.
    /// </summary>
    [DataField]
    public Color Tint = Color.White;

    /// <summary>
    ///     Multiplies how many there are. Zero leaves them out.
    /// </summary>
    [DataField]
    public float Amount = 1f;
}
