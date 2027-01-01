using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     The fireballs of a <see cref="KsExplosionEffectComponent"/>, worked out once when it starts.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(KsExplosionFireSystem), typeof(KsExplosionFireOverlay))]
public sealed partial class KsExplosionFireComponent : Component
{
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

    /// <summary>
    ///     A fireball's width before its own variation, in metres.
    /// </summary>
    [ViewVariables]
    public float Size;
}

/// <summary>
///     Fireballs in one frame of reference: a grid's, which may be moving, or the fixed one of tiles in open space.
/// </summary>
/// <param name="GridUid">The grid, or null for space.</param>
/// <param name="SpaceMatrix">Where space tiles sit on the map. Unused with a grid.</param>
public readonly record struct KsExplosionFireGroup(EntityUid? GridUid, Matrix3x2 SpaceMatrix, KsExplosionFireball[] Fireballs);

/// <summary>
///     One tile's fireball, with its variation already rolled.
/// </summary>
/// <param name="Position">Its centre, in the group's frame.</param>
/// <param name="Ring">The ring of the explosion its tile is in.</param>
/// <param name="Delay">How long after its ring it appears, in seconds.</param>
public readonly record struct KsExplosionFireball(Vector2 Position, int Ring, float Delay, float Scale, Angle Rotation);
