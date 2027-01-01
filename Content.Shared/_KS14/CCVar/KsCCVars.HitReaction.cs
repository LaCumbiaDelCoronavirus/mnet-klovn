using Robust.Shared.Configuration;

namespace Content.Shared._KS14.CCVar;

public sealed partial class KsCCVars
{
    /// <summary>
    ///     Whether a mob that is hit flashes white for a moment.
    /// </summary>
    public static readonly CVarDef<bool> HitFlash =
        CVarDef.Create("klovn.hit_reaction.flash", true, CVar.CLIENTONLY | CVar.ARCHIVE);
}
