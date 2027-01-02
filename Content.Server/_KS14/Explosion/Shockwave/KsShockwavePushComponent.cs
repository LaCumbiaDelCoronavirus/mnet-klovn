using Content.Shared._KS14.Explosion.Shockwave;
using Robust.Shared.Map;

namespace Content.Server._KS14.Explosion.Shockwave;

/// <summary>
///     The shockwave of an explosion on its way out, pushing what it passes. On an entity of its own, off every map,
///         as the explosion's visuals may be deleted before the wave has died away.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(KsShockwavePushSystem))]
public sealed partial class KsShockwavePushComponent : Component
{
    [ViewVariables]
    public KsShockwaveCurve Curve;

    /// <summary>
    ///     On the grid it went off on, if any, so that the wave goes along with that.
    /// </summary>
    [ViewVariables]
    public EntityCoordinates Epicenter;

    [ViewVariables]
    public TimeSpan StartTime;

    /// <summary>
    ///     What the blast itself reaches.
    /// </summary>
    public KsBlastArea BlastArea = default!;

    /// <summary>
    ///     How far out it was when it last pushed things.
    /// </summary>
    [ViewVariables]
    public float PushedRadius;

    /// <summary>
    ///     Where walls stop it. Null until the tick after the blast, which may have taken walls away.
    /// </summary>
    public KsShockwaveReach? Reach;

    /// <summary>
    ///     What it may push, found along with <see cref="Reach"/>.
    /// </summary>
    [ViewVariables]
    public List<EntityUid> Bystanders = [];
}
