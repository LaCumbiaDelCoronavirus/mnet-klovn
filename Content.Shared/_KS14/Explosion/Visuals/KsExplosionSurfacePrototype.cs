using Content.Shared._KS14.GroundEffect;
using Content.Shared.Maps;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;

namespace Content.Shared._KS14.Explosion.Visuals;

/// <summary>
///     What an explosion does to the ground it goes off on, whatever its looks: the colour of its dust and debris, and what
///         else it throws up. A tile gets one from <see cref="ContentTileDefinition.KsExplosionSurface"/>, or through its
///         <see cref="KsGroundEffectPrototype.ExplosionSurface"/>; something lying on the tile gets one from a
///         <see cref="KsExplosionSurfaceSourceComponent"/>.
/// </summary>
[Prototype]
public sealed partial class KsExplosionSurfacePrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<KsExplosionSurfacePrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    /// <summary>
    ///     How the particles that explosions have anyway differ here.
    /// </summary>
    [DataField]
    public Dictionary<KsExplosionMaterial, KsExplosionMaterialChange> Materials = new();

    /// <summary>
    ///     What is thrown up besides those. One with a <see cref="KsExplosionStage.Material"/> takes that material's tint
    ///         and amount too.
    /// </summary>
    [DataField]
    public List<KsExplosionStage> Throws = [];

    /// <summary>
    ///     Multiplied into the colours of everything in <see cref="Throws"/>.
    /// </summary>
    [DataField]
    public Color ThrowTint = Color.White;

    /// <summary>
    ///     For something lying on a tile: whether the tile's own surface is out of reach under it, rather than thrown up
    ///         along with it.
    /// </summary>
    [DataField]
    public bool Covers = true;
}
