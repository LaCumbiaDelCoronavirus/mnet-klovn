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

    [ViewVariables]
    public float Opacity;

    /// <summary>
    ///     Whether the puddle has joined another, and the pool gives way to it.
    /// </summary>
    [ViewVariables]
    public bool Joined;

    /// <summary>
    ///     False until it is first drawn, which is as it should be at once: it may have been lying there for long.
    /// </summary>
    [ViewVariables]
    public bool Shown;
}
