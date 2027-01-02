using Content.Shared._KS14.BloodSpray;
using Content.Shared.Decals;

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
}
