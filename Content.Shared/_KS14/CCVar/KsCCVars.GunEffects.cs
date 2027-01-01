using Robust.Shared.Configuration;

namespace Content.Shared._KS14.CCVar;

public sealed partial class KsCCVars
{
    /// <summary>
    ///     Whether muzzle flashes and laser beams light up their surroundings. Off, only their sprites show.
    /// </summary>
    public static readonly CVarDef<bool> GunFlashLights =
        CVarDef.Create("klovn.gun_effects.flash_lights", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     The most flash lights shining at once on this client. Past it new ones are not made; the ones along a beam stop
    ///         sooner, leaving room for muzzles and impacts.
    /// </summary>
    public static readonly CVarDef<int> GunFlashLightsMax =
        CVarDef.Create("klovn.gun_effects.flash_lights_max", 48, CVar.CLIENTONLY | CVar.ARCHIVE);
}
