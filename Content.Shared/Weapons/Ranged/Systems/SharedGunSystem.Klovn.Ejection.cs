using System.Numerics;
using Content.Shared.Weapons.Ranged.Components;

namespace Content.Shared.Weapons.Ranged.Systems;

public abstract partial class SharedGunSystem
{
    /// <summary>
    ///     Notes that a cartridge was just thrown out of a gun, for clients to show it flying to where it was put.
    /// </summary>
    /// <param name="from">Where in the world the gun is.</param>
    private void KsMarkEjected(EntityUid cartridgeUid, Vector2 from)
    {
        if (!TryComp<CartridgeAmmoComponent>(cartridgeUid, out var cartridgeComponent))
            return;

        cartridgeComponent.KsEjectedAt = Timing.CurTime;
        cartridgeComponent.KsEjectedFrom = from - TransformSystem.GetWorldPosition(cartridgeUid);
        Dirty(cartridgeUid, cartridgeComponent);
    }
}
