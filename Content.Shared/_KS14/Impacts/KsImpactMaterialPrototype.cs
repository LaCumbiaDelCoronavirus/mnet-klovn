using Content.Shared._KS14.Particles;
using Content.Shared._KS14.SurfaceMarks;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.Impacts;

/// <summary>
///     What a bullet's impact on a surface looks and sounds like: TGMC's debris element (<c>/datum/element/debris</c>),
///         one of its <c>DEBRIS_*</c> kinds. A surface names one with <see cref="KsImpactSurfaceComponent"/>.
/// </summary>
[Prototype]
public sealed partial class KsImpactMaterialPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     Thrown back out of the surface by a ballistic hit.
    /// </summary>
    [DataField]
    public ProtoId<KsParticlesPrototype>? Debris;

    /// <summary>
    ///     Thrown instead of <see cref="Debris"/> by a shot that only burns: a laser, a plasma bolt.
    /// </summary>
    [DataField]
    public ProtoId<KsParticlesPrototype>? EnergyDebris;

    /// <summary>
    ///     Thrown alongside <see cref="Debris"/>, the same way (armour: its chips, and a few sparks).
    /// </summary>
    [DataField]
    public List<ProtoId<KsParticlesPrototype>> ExtraDebris = new();

    /// <summary>
    ///     Thrown alongside <see cref="Debris"/> out of the far side, on along the shot, by a round that went through.
    /// </summary>
    [DataField]
    public List<ProtoId<KsParticlesPrototype>> ExitDebris = new();

    /// <summary>
    ///     Puffed out of the surface by every hit.
    /// </summary>
    [DataField]
    public ProtoId<KsParticlesPrototype>? Smoke = "KsImpactSmoke";

    /// <summary>
    ///     Played by a ballistic hit, with <see cref="SoundChance"/>: TGMC's <c>sound_bounce</c>.
    /// </summary>
    [DataField]
    public SoundSpecifier? Sound;

    [DataField]
    public float SoundChance = 0.75f;

    /// <summary>
    ///     The chance a hit throws the full burst: TGMC's, as <see cref="Debris"/> and <see cref="Smoke"/> are written.
    ///         Every other hit is a lighter one, <see cref="LightAmount"/> as many particles at <see cref="LightSpeed"/>
    ///         times the speed, so a burst of fire reads as a few chips with the odd shower among them.
    /// </summary>
    [DataField]
    public float DenseChance = 0.25f;

    /// <summary>
    ///     How many of the prototypes' particles a light hit throws.
    /// </summary>
    [DataField]
    public float LightAmount = 0.6f;

    /// <summary>
    ///     How fast, against the prototypes' velocities, a light hit's particles fly.
    /// </summary>
    [DataField]
    public float LightSpeed = 0.4f;

    /// <summary>
    ///     Left where a bullet or a pointed weapon went in.
    /// </summary>
    [DataField]
    public ProtoId<KsSurfaceMarkPrototype>? HoleMark;

    /// <summary>
    ///     Left where a round went in and stayed: a hole with the round in it. Without one, <see cref="HoleMark"/>.
    /// </summary>
    [DataField]
    public ProtoId<KsSurfaceMarkPrototype>? EmbedMark;

    /// <summary>
    ///     Left where a round that went through came in. Without one, <see cref="HoleMark"/>.
    /// </summary>
    [DataField]
    public ProtoId<KsSurfaceMarkPrototype>? EntryMark;

    /// <summary>
    ///     Left on the far face, where a round that went through came out.
    /// </summary>
    [DataField]
    public ProtoId<KsSurfaceMarkPrototype>? ExitMark;

    /// <summary>
    ///     Left by a shot that only burns.
    /// </summary>
    [DataField]
    public ProtoId<KsSurfaceMarkPrototype>? ScorchMark;

    /// <summary>
    ///     Left by a blade.
    /// </summary>
    [DataField]
    public ProtoId<KsSurfaceMarkPrototype>? SlashMark;
}
