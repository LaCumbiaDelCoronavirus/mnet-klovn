using Content.Shared.Chemistry.Reagent;
using Robust.Shared.Utility;

namespace Content.Shared._KS14.Fluids.Pools;

/// <summary>
///     How a puddle is drawn for as long as it is mostly of what pools (<see cref="ReagentPrototype.KsPools"/>): as a pool
///         that widens with what is in it and runs together with the ones around it. Clients do all of it, by what the
///         puddle holds and where it started (<see cref="KsPuddleOriginComponent"/>).
/// </summary>
[RegisterComponent]
public sealed partial class KsPuddlePoolVisualsComponent : Component
{
    /// <summary>
    ///     Has a state <c>pool-(shape)-(stage)</c> for every shape and stage.
    /// </summary>
    [DataField(required: true)]
    public ResPath Sprite;

    /// <summary>
    ///     How many shapes there are to choose from. Each can also be turned, by right angles.
    /// </summary>
    [DataField(required: true)]
    public int Shapes;

    /// <summary>
    ///     In how many steps a pool spreads, evenly in width, from a drop to a puddle about to overflow.
    /// </summary>
    [DataField(required: true)]
    public int Stages;

    /// <summary>
    ///     How many stages it spreads or shrinks in a second, when what is in it changes at once.
    /// </summary>
    [DataField]
    public float StagesPerSecond = 8f;

    /// <summary>
    ///     How long the pool takes to spread over the puddle's own sprite once that has joined another, and to draw back.
    /// </summary>
    [DataField]
    public TimeSpan JoinTime = TimeSpan.FromSeconds(0.6);
}
