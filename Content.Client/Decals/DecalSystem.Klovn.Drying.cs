using Content.Shared._KS14.BloodSpray;
using Content.Shared.Decals;

namespace Content.Client.Decals;

public sealed partial class DecalSystem
{
    /// <summary>
    ///     The colour to draw <paramref name="decal"/> in by now: blood (<paramref name="dries"/>, from its prototype)
    ///         darkens as it dries, and may be fading away.
    /// </summary>
    public Color? KsGetDrawnColor(Decal decal, bool dries)
    {
        if (!dries)
            return decal.Color;

        var bloodColor = decal.Color ?? Color.White;
        return decal.KsDrying is { } drying
            ? drying.GetColor(bloodColor, _ksGameTiming.CurTime)
            : KsBloodDrying.GetColor(bloodColor, dryness: 1f);
    }
}
