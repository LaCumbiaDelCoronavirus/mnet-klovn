using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.Explosion.Visuals;

/// <summary>
///     The look of the explosions this entity sets off, over that of the explosion's type
///         (<c>ExplosionPrototype.KsLook</c>) and over the one the player chose.
/// </summary>
[RegisterComponent]
public sealed partial class KsExplosionLookComponent : Component
{
    [DataField(required: true)]
    public ProtoId<KsExplosionLookPrototype> Look;
}
