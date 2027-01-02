using Robust.Shared.Configuration;

namespace Content.Shared._KS14.CCVar;

public sealed partial class KsCCVars
{
    /// <summary>
    ///     The most marks of blood that hits leave on each 16 by 16 tile chunk of floor. Past it the oldest fade away.
    /// </summary>
    public static readonly CVarDef<int> BloodMarksMax =
        CVarDef.Create("klovn.blood.max_marks", 200, CVar.SERVERONLY);
}
