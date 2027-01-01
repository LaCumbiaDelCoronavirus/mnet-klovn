using Robust.Shared.Configuration;

namespace Content.Shared._KS14.CCVar;

public sealed partial class KsCCVars
{
    /// <summary>
    ///     Whether explosions flash: the white-hot core and the spike of light in the first instant. Off, the light eases
    ///         in, and stays much dimmer.
    /// </summary>
    public static readonly CVarDef<bool> ExplosionFlash =
        CVarDef.Create("klovn.explosion.flash", true, CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     The style explosions are drawn in: the id of a <c>ksExplosionLook</c> prototype. Changes the next explosion, unless its type or what
    ///         exploded names one.
    /// </summary>
    public static readonly CVarDef<string> ExplosionLook =
        CVarDef.Create("klovn.explosion.look", "Dust", CVar.CLIENTONLY | CVar.ARCHIVE);

    /// <summary>
    ///     Whether explosions leave scorch marks on the floor.
    /// </summary>
    public static readonly CVarDef<bool> ExplosionScorch =
        CVarDef.Create("klovn.explosion.scorch", true, CVar.SERVERONLY);

    /// <summary>
    ///     Whether an explosion's particles and fire are made only near what was drawn last frame. Off, they are made
    ///         everywhere: for a headless client, which draws nothing.
    /// </summary>
    public static readonly CVarDef<bool> ExplosionParticleCull =
        CVarDef.Create("klovn.explosion.particle_cull", true, CVar.CLIENTONLY);
}
