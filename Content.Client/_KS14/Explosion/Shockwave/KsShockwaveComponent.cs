using Content.Shared._KS14.Explosion.Shockwave;
using Robust.Shared.Analyzers;

namespace Content.Client._KS14.Explosion.Shockwave;

/// <summary>
///     The wave of pressed air running out from an explosion. On the explosion's effect entity, which keeps the time, until
///         the wave has died away.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(KsShockwaveSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class KsShockwaveComponent : Component
{
    [ViewVariables]
    public KsShockwaveCurve Curve;

    /// <summary>
    ///     Where walls stop it. Null until its first frame: the blast may take walls away in the tick it arrives.
    /// </summary>
    public KsShockwaveReach? Reach;

    /// <summary>
    ///     What the blast itself reaches. Read at the start, as the server soon deletes the explosion.
    /// </summary>
    public KsBlastArea BlastArea = default!;

    /// <summary>
    ///     The mobs it may jolt, found along with <see cref="Reach"/>.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Mobs = [];

    /// <summary>
    ///     How far out it was when it last pushed things.
    /// </summary>
    [ViewVariables]
    public float PushedRadius;

    /// <summary>
    ///     The emitter of the dust it raises, once it has raised some.
    /// </summary>
    [ViewVariables]
    public EntityUid? DustUid;

    /// <summary>
    ///     Tells this wave from the others.
    /// </summary>
    [ViewVariables]
    public int Serial;

    /// <summary>
    ///     Whether it bends the view. Not for a player who asked for less motion.
    /// </summary>
    [ViewVariables]
    public bool Distorts;
}
