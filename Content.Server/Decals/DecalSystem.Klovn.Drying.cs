using Content.Shared._KS14.BloodSpray;
using Content.Shared.Decals;
using Robust.Shared.Prototypes;

namespace Content.Server.Decals;

public sealed partial class DecalSystem
{
    /// <summary>
    ///     Changes how a mark of blood dries (<see cref="Decal.KsDrying"/>).
    /// </summary>
    public bool KsSetDrying(EntityUid gridUid, DecalIndex decalIndex, KsBloodDrying drying)
        => ModifyDecal(gridUid, decalIndex, decal =>
        {
            // A copy: a decal is never changed in place, as states hold the same object.
            var changed = decal.WithColor(decal.Color);
            changed.KsDrying = drying;
            return changed;
        });

    /// <summary>
    ///     Turns a mark of blood into <paramref name="decalId"/>, as fresh as if it were all spilled when
    ///         <paramref name="drying"/> says.
    /// </summary>
    public bool KsGrowMark(EntityUid gridUid, DecalIndex decalIndex, ProtoId<DecalPrototype> decalId, KsBloodDrying drying)
        => ModifyDecal(gridUid, decalIndex, decal =>
        {
            var changed = decal.WithId(decalId);
            changed.KsDrying = drying;
            return changed;
        });
}
