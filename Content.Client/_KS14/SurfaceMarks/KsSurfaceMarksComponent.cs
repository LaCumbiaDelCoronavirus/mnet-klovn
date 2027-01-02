namespace Content.Client._KS14.SurfaceMarks;

/// <summary>
///     The bullet holes and other marks on this surface. Client-only, and there only while it has any.
/// </summary>
[RegisterComponent, Access(typeof(KsSurfaceMarksSystem))]
public sealed partial class KsSurfaceMarksComponent : Component
{
    /// <summary>
    ///     Oldest first.
    /// </summary>
    [ViewVariables]
    public readonly List<KsSurfaceMark> Marks = new();

    /// <summary>
    ///     Goes into the layer key of the next mark, so that no two share one.
    /// </summary>
    [ViewVariables]
    public int NextKey;

    /// <summary>
    ///     Whether the marks are hidden for now: those on a door that isn't shut.
    /// </summary>
    [ViewVariables]
    public bool Hidden;
}

/// <param name="LayerKey">The key of the sprite layer that draws it.</param>
/// <param name="Time">When it was made.</param>
/// <param name="Face">Which way the face it is on looks, in the surface's own frame. Zero is south.</param>
public readonly record struct KsSurfaceMark(string LayerKey, TimeSpan Time, Angle Face);
