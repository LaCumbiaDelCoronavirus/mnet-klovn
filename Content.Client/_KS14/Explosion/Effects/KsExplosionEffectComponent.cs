using Content.Client._KS14.Explosion.Shockwave;
using Content.Shared._KS14.Explosion.Visuals;
using Robust.Shared.Audio;
using Robust.Shared.Map;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     What an explosion looks like on this client. Lives on an entity of its own at the epicentre, parented to the
///         grid there: the server deletes the explosion's visuals entity almost at once, long before the fire, light and
///         smoke are over.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(
    typeof(KsExplosionEffectSystem),
    typeof(KsExplosionStageSystem),
    typeof(KsExplosionFireSystem),
    typeof(KsExplosionLightSystem),
    typeof(KsExplosionSoundSystem),
    typeof(KsShockwaveSystem))]
public sealed partial class KsExplosionEffectComponent : Component
{
    /// <summary>
    ///     Where it was last seen on a map, to carry on from if the grid it is on goes away.
    /// </summary>
    public MapCoordinates LastPosition;

    [ViewVariables]
    public KsExplosionVisualsPrototype Visuals = default!;

    /// <summary>
    ///     The server's visuals entity this came from. May be gone.
    /// </summary>
    [ViewVariables]
    public EntityUid Source;

    /// <summary>
    ///     Seconds since it started, counted up by frames. Not an end time in game time: the explosion arrives while a
    ///         server state is applied, when the clock reads the server's past tick, and the effect would start part-way
    ///         through its flash.
    /// </summary>
    [ViewVariables]
    public float Age;

    /// <summary>
    ///     The <see cref="Age"/> everything is over at. Pushed back by whatever turns out to last longer.
    /// </summary>
    [ViewVariables]
    public float EndAge;

    /// <summary>
    ///     How many rings of tiles the explosion spreads over. In a corridor this is far more than <see cref="Radius"/>.
    /// </summary>
    [ViewVariables]
    public int Rings;

    /// <summary>
    ///     The radius of a disc with as many tiles as the explosion covers, in tiles.
    /// </summary>
    [ViewVariables]
    public float Radius;

    [ViewVariables]
    public KsExplosionTier Tier;

    /// <summary>
    ///     How many other explosions had just gone off close by when this one did.
    /// </summary>
    [ViewVariables]
    public int Crowd;

    /// <summary>
    ///     Whether there was a floor under the epicentre.
    /// </summary>
    [ViewVariables]
    public bool OnGround;

    /// <summary>
    ///     The colour of what gets blown out of that floor.
    /// </summary>
    [ViewVariables]
    public Color FloorTint = Color.White;

    /// <summary>
    ///     The stages that haven't played yet, in no order.
    /// </summary>
    [ViewVariables]
    public List<KsExplosionStage> PendingStages = [];

    /// <summary>
    ///     The sounds that haven't played yet, in no order, and the <see cref="Age"/> each is due at.
    /// </summary>
    [ViewVariables]
    public List<(SoundSpecifier Sound, float Age)> PendingSounds = [];

    /// <summary>
    ///     The explosion's light, until it has burnt out.
    /// </summary>
    [ViewVariables]
    public EntityUid? LightUid;

    /// <summary>
    ///     Keeps the effect alive until at least <paramref name="age"/>.
    /// </summary>
    public void LastUntil(float age)
    {
        EndAge = MathF.Max(EndAge, age);
    }
}
