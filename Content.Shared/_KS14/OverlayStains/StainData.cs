using System.Numerics;
using Content.Shared._KS14.BloodSpray;
using Robust.Shared.Serialization;
using Robust.Shared.Utility;

namespace Content.Shared._KS14.OverlayStains;

/// <summary>
///     Data describing a single stain rendered on an entity with a <see cref="StainedComponent"/>.
///         <see cref="Texture"/> may be of any size; it is always drawn centered on <see cref="Offset"/>.
/// </summary>
[Serializable, NetSerializable, DataDefinition]
public sealed partial class StainData
{
    /// <summary>
    ///     Texture drawn for this stain.
    /// </summary>
    [DataField(required: true)]
    public SpriteSpecifier Texture = default!;

    /// <summary>
    ///     Offset from the center of the entity this stain is on.
    /// </summary>
    [DataField]
    public Vector2 Offset;

    /// <summary>
    ///     Rotation of the stain, from 0 to 1 representing 0 to a full turn.
    /// </summary>
    [DataField]
    public float Rotation;

    /// <summary>
    ///     Cardinal direction this stain faces, relative to the rotation of the entity it is on.
    ///         Zero is south, matching <see cref="Wall.WallMountComponent.Direction"/>.
    ///         Stains are faded out for viewers that are not looking at the side they are on.
    /// </summary>
    /// <remarks>
    ///     Always rounded to a cardinal angle, since stains sit on tile-aligned surfaces.
    /// </remarks>
    [DataField]
    public Angle Direction = Angle.Zero;

    [DataField]
    public Color Color = Color.White;

    /// <summary>
    ///     When this was spilled, if it is blood, which darkens as it dries. Null for a stain that stays as it is.
    /// </summary>
    public KsBloodDrying? Drying;

    /// <summary>
    ///     A copy of this stain that dries as <paramref name="drying"/> says: a stain is not changed in place, as states
    ///         hold the same object.
    /// </summary>
    public StainData WithDrying(KsBloodDrying drying) => new()
    {
        Texture = Texture,
        Offset = Offset,
        Rotation = Rotation,
        Direction = Direction,
        Color = Color,
        Drying = drying,
    };
}
