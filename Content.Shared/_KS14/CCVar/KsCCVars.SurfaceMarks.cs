using Robust.Shared.Configuration;

namespace Content.Shared._KS14.CCVar;

public sealed partial class KsCCVars
{
    /// <summary>
    ///     The most bullet holes, scorches and slashes this client keeps on walls and other surfaces. Past it the oldest
    ///         go. 0 turns them off.
    /// </summary>
    public static readonly CVarDef<int> SurfaceMarksMax =
        CVarDef.Create("klovn.surface_marks.max", 400, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     How long, in seconds, a mark on a surface lasts. It fades out over the last quarter of that.
    /// </summary>
    public static readonly CVarDef<float> SurfaceMarksLifetime =
        CVarDef.Create("klovn.surface_marks.lifetime", 240f, CVar.CLIENTONLY | CVar.ARCHIVE);
}
