using Content.Shared._KS14.Particles;
using Robust.Shared.Audio;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom.Prototype.Array;
using Robust.Shared.Utility;

namespace Content.Shared._KS14.Explosion.Visuals;

/// <summary>
///     How an explosion looks and how hard it shakes the camera, and what is heard after the blast itself, named by <see cref="ExplosionPrototype.KsVisuals"/>.
///         The server reads only <see cref="ScorchTag"/> and <see cref="Shockwave"/>; none of it changes the damage.
/// </summary>
[Prototype]
public sealed partial class KsExplosionVisualsPrototype : IPrototype, IInheritingPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    [ParentDataField(typeof(AbstractPrototypeIdArraySerializer<KsExplosionVisualsPrototype>))]
    public string[]? Parents { get; private set; }

    [NeverPushInheritance]
    [AbstractDataField]
    public bool Abstract { get; private set; }

    #region Fire

    /// <summary>
    ///     The animated fireball that the fire is made of, played once over each ball's life. Bright from its first
    ///         frame on, as the floor may be seen breaking in that one. Null draws no fire.
    /// </summary>
    [DataField]
    public SpriteSpecifier.Rsi? FireSprite;

    /// <summary>
    ///     Multiplied into the fireballs. An orange sprite can't be made blue this way: use a grey one.
    /// </summary>
    [DataField]
    public Color FireColor = Color.White;

    /// <summary>
    ///     Multiplies how long each fireball lives.
    /// </summary>
    [DataField]
    public float FireDuration = 1f;

    /// <summary>
    ///     The share of the explosion's rings that burn, from the centre out. What is left over has only smoke to show
    ///         that the blast reached it.
    /// </summary>
    [DataField]
    public float FireReach = 1f;

    #endregion

    #region Light

    /// <summary>
    ///     The light's colour in the first instant. Null uses the explosion's own <see cref="ExplosionPrototype.LightColor"/>.
    /// </summary>
    [DataField]
    public Color? FlashColor;

    /// <summary>
    ///     The colour of the light between its flash and its ember. Null uses the explosion's own
    ///         <see cref="ExplosionPrototype.LightColor"/>. One that gives no light still gives none.
    /// </summary>
    [DataField]
    public Color? LightColor;

    /// <summary>
    ///     The colour the light dies down to. Null uses the explosion's own <see cref="ExplosionPrototype.LightColor"/>.
    /// </summary>
    [DataField]
    public Color? EmberColor;

    /// <summary>
    ///     Multiplies how long the light takes to die down after its first instant.
    /// </summary>
    [DataField]
    public float LightDuration = 1f;

    #endregion

    /// <summary>
    ///     Whether a wave of distorted air runs out from it, which also nudges loose items just beyond the blast. Never from
    ///         a <see cref="KsExplosionTier.Tiny"/> one.
    /// </summary>
    [DataField]
    public bool Shockwave = true;

    /// <summary>
    ///     What that wave knocks off the floor and walls it passes. Null for nothing.
    /// </summary>
    [DataField]
    public KsShockwaveDust? ShockwaveDust;

    /// <summary>
    ///     Multiplies how hard it shakes the camera.
    /// </summary>
    [DataField]
    public float Shake = 1f;

    /// <summary>
    ///     Multiplies what the ground adds to it (<see cref="KsExplosionSurfacePrototype.Throws"/>). Zero for one that
    ///         does not dig into the ground.
    /// </summary>
    [DataField]
    public float GroundThrow = 1f;

    /// <summary>
    ///     The tag of the large scorch decals one of which is left where it went off. Null leaves the floor unmarked, the
    ///         small burn marks around it included. Read by the server.
    /// </summary>
    [DataField]
    public string? ScorchTag = "KsScorchLarge";

    #region Sounds after the blast

    /// <summary>
    ///     What it threw up coming down again, from a <see cref="KsExplosionTier.Normal"/> explosion or bigger. Null for
    ///         one that throws up nothing that would be heard.
    /// </summary>
    [DataField]
    public SoundSpecifier? DebrisSound;

    /// <summary>
    ///     A station's hull settling after a <see cref="KsExplosionTier.Large"/> explosion on it. Null leaves it silent.
    /// </summary>
    [DataField]
    public SoundSpecifier? CreakSound;

    #endregion

    /// <summary>
    ///     The fewest rings of tiles an explosion spreads over to count as each tier. It gets the highest it reaches.
    /// </summary>
    [DataField]
    public Dictionary<KsExplosionTier, int> TierRings = new()
    {
        [KsExplosionTier.Tiny] = 1,
        [KsExplosionTier.Small] = 4,
        [KsExplosionTier.Normal] = 6,
        [KsExplosionTier.Large] = 10,
    };

    /// <summary>
    ///     The particles each tier throws out. A tier that isn't listed throws what the next smaller one does.
    /// </summary>
    [DataField]
    public Dictionary<KsExplosionTier, List<KsExplosionStage>> Tiers = new();

    /// <summary>
    ///     What differs from <see cref="Tiers"/>, by the particles named there. For visuals that are a parent's with
    ///         something more, less or replaced, so that they follow it in the rest.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<KsParticlesPrototype>, KsExplosionStageChange> StageChanges = new();

    /// <summary>
    ///     The tier of an explosion that spreads over <paramref name="rings"/> rings of tiles.
    /// </summary>
    public KsExplosionTier GetTier(int rings)
    {
        var best = KsExplosionTier.Tiny;
        foreach (var (tier, minimum) in TierRings)
        {
            if (rings >= minimum && tier > best)
                best = tier;
        }

        return best;
    }

    /// <summary>
    ///     Whether an explosion that spreads over <paramref name="rings"/> rings of tiles sends out a shockwave.
    /// </summary>
    public bool SendsShockwave(int rings) => Shockwave && GetTier(rings) > KsExplosionTier.Tiny;

    /// <summary>
    ///     What an explosion of <paramref name="tier"/> throws out, with <see cref="StageChanges"/> made.
    /// </summary>
    public IEnumerable<KsExplosionStage> GetStages(KsExplosionTier tier)
    {
        List<KsExplosionStage>? stages = null;
        for (var listed = tier; stages == null && !Tiers.TryGetValue(listed, out stages); listed--)
        {
            if (listed == KsExplosionTier.Tiny)
                yield break;
        }

        foreach (var stage in stages)
        {
            var changed = StageChanges.TryGetValue(stage.Particles, out var change) ? stage.With(change) : stage;
            if (changed.Amount > 0f)
                yield return changed;
        }
    }
}

/// <summary>
///     The dust a shockwave raises as it goes, tinted and thinned by the ground it is raised from
///         (<see cref="KsExplosionMaterial.Dust"/>).
/// </summary>
[DataDefinition]
public sealed partial class KsShockwaveDust
{
    /// <summary>
    ///     A <see cref="KsParticleSpace.Local"/> effect that spawns nothing of its own. Its count is the most that one
    ///         wave raises at a time.
    /// </summary>
    [DataField(required: true)]
    public ProtoId<KsParticlesPrototype> Particles;

    /// <summary>
    ///     Particles for each square metre of floor the wave passes, at full strength.
    /// </summary>
    [DataField]
    public float FloorDensity = 0.7f;

    /// <summary>
    ///     Particles for each metre of wall it hits, at full strength.
    /// </summary>
    [DataField]
    public float WallDensity = 3f;

    /// <summary>
    ///     How fast the dust leaves: along the floor with the wave, and back off a wall. Metres a second.
    /// </summary>
    [DataField]
    public float Speed = 3f;
}

/// <summary>
///     How big an explosion is, for choosing its effects.
/// </summary>
public enum KsExplosionTier : byte
{
    Tiny,
    Small,
    Normal,
    Large,
}
