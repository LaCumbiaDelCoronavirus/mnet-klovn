using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.Explosion.Visuals;

/// <summary>
///     A style that a player can choose for explosions: other visuals in place of the usual ones, for some of the
///         explosion types and sizes. What it doesn't name looks as usual.
/// </summary>
[Prototype]
public sealed partial class KsExplosionLookPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     The biggest explosions that it changes.
    /// </summary>
    [DataField]
    public KsExplosionTier MaxTier = KsExplosionTier.Large;

    /// <summary>
    ///     What an explosion has in this look, by the visuals it would have had.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<KsExplosionVisualsPrototype>, ProtoId<KsExplosionVisualsPrototype>> Visuals = new();
}
