using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared._KS14.SurfaceMarks;

/// <summary>
///     A mark a hit leaves on a wall or another hard surface: a bullet hole, a scorch, a slash. Clients alone keep and
///         draw them. A surface's <see cref="Impacts.KsImpactMaterialPrototype"/> says which it gets.
/// </summary>
[Prototype]
public sealed partial class KsSurfaceMarkPrototype : IPrototype
{
    [IdDataField]
    public string ID { get; private set; } = default!;

    /// <summary>
    ///     What it can look like, one picked at random for each mark.
    /// </summary>
    [DataField(required: true)]
    public List<SpriteSpecifier.Rsi> Sprites = new();

    [DataField]
    public KsSurfaceMarkOrientation Orientation = KsSurfaceMarkOrientation.Upright;

    /// <summary>
    ///     How far in from the face that was hit it can be, in metres, so that marks don't line up along the edge.
    /// </summary>
    [DataField]
    public float MaxDepth = 0.3f;

    /// <summary>
    ///     How far to either side of the hit it can be, in metres.
    /// </summary>
    [DataField]
    public float Scatter = 0.04f;

    /// <summary>
    ///     How far its middle stays from the surface's edges, in metres: about half its own size.
    /// </summary>
    [DataField]
    public float Margin = 0.1f;
}

public enum KsSurfaceMarkOrientation : byte
{
    /// <summary>
    ///     As it is drawn.
    /// </summary>
    Upright,

    /// <summary>
    ///     Turned by any number of quarter turns.
    /// </summary>
    Random,

    /// <summary>
    ///     The sprite's x axis runs across the blow, to the nearest quarter turn, so that its pixels stay square to the
    ///         surface's. Any lean is drawn in.
    /// </summary>
    AcrossBlow,
}
