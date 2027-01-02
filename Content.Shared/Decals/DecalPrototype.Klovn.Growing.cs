using Robust.Shared.Prototypes;

namespace Content.Shared.Decals;

public sealed partial class DecalPrototype
{
    /// <summary>
    ///     For a pool of blood, what it looks like once it has spread a step further. Null for one that spreads no more.
    /// </summary>
    [DataField]
    public ProtoId<DecalPrototype>? KsGrowsInto { get; private set; }
}
