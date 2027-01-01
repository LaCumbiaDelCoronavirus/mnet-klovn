using System.Numerics;
using Content.Shared.Explosion.Components;
using Robust.Client.Graphics;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     The fireballs of a <see cref="KsExplosionEffectComponent"/>, worked out once, when it is first seen.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(KsExplosionFireSystem), typeof(KsExplosionFireOverlay))]
public sealed partial class KsExplosionFireComponent : Component
{
    /// <summary>
    ///     The explosion, until its fireballs are laid out. That waits for the first frame: the explosion arrives half-way
    ///         through a server state, when the walls that the blast broke may still be standing here. An explosion far from
    ///         every view waits until one comes near.
    /// </summary>
    public ExplosionVisualsComponent? Unlaid;

    [ViewVariables]
    public KsExplosionFireReveal Reveal = default!;

    /// <summary>
    ///     The fireballs, one list for each grid the explosion covers and one for open space.
    /// </summary>
    public List<KsExplosionFireGroup> Groups = [];

    /// <summary>
    ///     The fireball's animation, played once over its life.
    /// </summary>
    public Texture[] Frames = [];
}

/// <summary>
///     Fireballs in one frame of reference: a grid's, which may be moving, or the fixed one of tiles in open space.
/// </summary>
/// <param name="GridUid">The grid, or null for space.</param>
/// <param name="SpaceMatrix">Where space tiles sit on the map. Unused with a grid.</param>
/// <param name="TileSize">The metres to a tile.</param>
/// <param name="Fireballs">In the order they are drawn in.</param>
public readonly record struct KsExplosionFireGroup(
    EntityUid? GridUid,
    Matrix3x2 SpaceMatrix,
    float TileSize,
    KsExplosionFireball[] Fireballs);

/// <summary>
///     One fireball, with its variation already rolled. Lengths are in tiles.
/// </summary>
/// <param name="Position">Its centre, in the group's frame.</param>
/// <param name="Ring">The ring of the explosion it appears with.</param>
/// <param name="Radius">The ball itself, without the glow around it.</param>
/// <param name="LifeScale">Multiplies its ring's life.</param>
/// <param name="HeadStart">The share of its animation that it skips.</param>
public readonly record struct KsExplosionFireball(
    Vector2 Position,
    int Ring,
    float Radius,
    Angle Rotation,
    float LifeScale,
    float HeadStart);
