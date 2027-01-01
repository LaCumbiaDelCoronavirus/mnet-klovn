using System.Numerics;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     On a gun in someone's hand that is shown kicked back by a shot. Lives only as long as it is.
/// </summary>
[RegisterComponent, UnsavedComponent, Access(typeof(KsHeldGunKickSystem))]
public sealed partial class KsHeldGunKickComponent : Component
{
    [ViewVariables]
    public EntityUid HolderUid;

    /// <summary>
    ///     The layers of the holder's sprite that show the gun, and the offset each has when it is not kicked.
    /// </summary>
    [ViewVariables]
    public Dictionary<string, Vector2> RestingOffsets = new();

    /// <summary>
    ///     Which way the last shot went, in the world.
    /// </summary>
    [ViewVariables]
    public Angle ShotAngle;

    /// <summary>
    ///     How far back the last shot threw the gun, in tiles.
    /// </summary>
    [ViewVariables]
    public float Distance;

    /// <summary>
    ///     Seconds since the last shot, counted in drawn frames so that the first of them has the gun all the way back.
    /// </summary>
    [ViewVariables]
    public float Age;
}
