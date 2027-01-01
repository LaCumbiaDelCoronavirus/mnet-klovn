using System.Numerics;

namespace Content.Shared.Weapons.Ranged.Components;

// For clients to show the casing flying out of the gun. Not saved: it is over in under a second.
public sealed partial class CartridgeAmmoComponent
{
    /// <summary>
    ///     When a gun last threw this out. Null if none has.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public TimeSpan? KsEjectedAt;

    /// <summary>
    ///     Where the gun was from where this landed, along the map's axes.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public Vector2 KsEjectedFrom;
}
