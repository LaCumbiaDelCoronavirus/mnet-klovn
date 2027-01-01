using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared._KS14.Weapons.GunEffects;

/// <summary>
///     What a hitscan shot was and where it went, for effects that need more than the sprites of
///         <see cref="Content.Shared.Weapons.Ranged.Systems.SharedGunSystem.HitscanEvent"/>.
/// </summary>
/// <param name="Hitscan">The prototype of the hitscan entity.</param>
/// <param name="From">Where the beam starts.</param>
/// <param name="Angle">Which way it goes, in the frame of <paramref name="From"/>'s entity.</param>
/// <param name="Distance">How far it got.</param>
[Serializable, NetSerializable]
public readonly record struct KsHitscanBeam(EntProtoId Hitscan, NetCoordinates From, Angle Angle, float Distance);
