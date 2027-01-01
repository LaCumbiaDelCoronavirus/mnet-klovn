using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.Explosion.Visuals;

/// <summary>
///     Gives the tile that this anchored entity is on another <see cref="KsExplosionSurfacePrototype"/>: a carpet over a
///         metal floor. Data only, read by the client when an explosion goes off.
/// </summary>
[RegisterComponent]
public sealed partial class KsExplosionSurfaceSourceComponent : Component
{
    [DataField(required: true)]
    public ProtoId<KsExplosionSurfacePrototype> Surface;
}
