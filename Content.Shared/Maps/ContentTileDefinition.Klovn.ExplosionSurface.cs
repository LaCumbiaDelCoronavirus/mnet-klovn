using Content.Shared._KS14.Explosion.Visuals;
using Robust.Shared.Prototypes;

namespace Content.Shared.Maps;

public sealed partial class ContentTileDefinition
{
    /// <summary>
    ///     What an explosion throws up from this tile. Null takes that of its <see cref="KsGroundEffect"/>, and is an
    ///         ordinary built floor without one. Set from
    ///         <c>Resources/Prototypes/_KS14/Tiles/Partials/explosion_surfaces.yml</c>.
    /// </summary>
    [DataField]
    public ProtoId<KsExplosionSurfacePrototype>? KsExplosionSurface;
}
