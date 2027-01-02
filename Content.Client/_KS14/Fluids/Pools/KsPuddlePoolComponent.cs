using Robust.Client.Graphics;

namespace Content.Client._KS14.Fluids.Pools;

/// <summary>
///     On a puddle that has the layer of a pool, and how that is drawn.
/// </summary>
[RegisterComponent, Access(typeof(KsPuddlePoolSystem))]
public sealed partial class KsPuddlePoolComponent : Component
{
    /// <summary>
    ///     Which of the shapes it has. Stays the same for its tile.
    /// </summary>
    [ViewVariables]
    public int Shape;

    /// <summary>
    ///     How far it has spread, in stages. It is drawn at the nearest whole one.
    /// </summary>
    [ViewVariables]
    public float Stage;

    [ViewVariables]
    public int TargetStage;

    /// <summary>
    ///     How much of the puddle's own sprite is drawn with the pool, from 0 to 1: it spreads from where the pool is.
    /// </summary>
    [ViewVariables]
    public float Joining;

    /// <summary>
    ///     Whether the puddle has joined another.
    /// </summary>
    [ViewVariables]
    public bool Joined;

    /// <summary>
    ///     False until it is first drawn, which is as it should be at once: it may have been lying there for long.
    /// </summary>
    [ViewVariables]
    public bool Shown;

    /// <summary>
    ///     How it was last drawn with the ones around it, read through <see cref="KsPuddlePoolSystem.TryGetMerged"/>.
    /// </summary>
    internal KsMergedPool Merged;
}

/// <summary>
///     The part of the merged liquid of a grid that one puddle has a share in.
/// </summary>
/// <param name="Pass">The pass it was drawn in. The texture holds something else after that.</param>
/// <param name="Texture">Opaque where there is liquid.</param>
/// <param name="Box">Around the puddle's position, in the grid's frame.</param>
/// <param name="Region">The same in the texture.</param>
internal readonly record struct KsMergedPool(int Pass, Texture Texture, Box2 Box, UIBox2 Region);
