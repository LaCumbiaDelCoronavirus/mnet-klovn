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
    ///     Whether an explosion's shockwave nudges the loose items it passes outside the blast.
    /// </summary>
    public static readonly CVarDef<bool> ExplosionShockwavePush =
        CVarDef.Create("klovn.explosion.shockwave_push", true, CVar.SERVERONLY);

    /// <summary>
    ///     How fast a shockwave sends an item off at full strength, in m/s. It weakens on its way out, to nothing at
    ///         <see cref="ExplosionShockwavePushReach"/>.
    /// </summary>
    public static readonly CVarDef<float> ExplosionShockwavePushSpeed =
        CVarDef.Create("klovn.explosion.shockwave_push_speed", 6f, CVar.SERVERONLY);

    /// <summary>
    ///     How much of the way a shockwave goes it can still nudge items and jolt mobs, from 0 to 1. In the open the blast
    ///         itself takes up the first third or so.
    /// </summary>
    public static readonly CVarDef<float> ExplosionShockwavePushReach =
        CVarDef.Create("klovn.explosion.shockwave_push_reach", 0.6f, CVar.SERVER | CVar.REPLICATED);

    /// <summary>
    ///     Whether an explosion's particles and fire are made only near what was drawn last frame. Off, they are made
    ///         everywhere: for a headless client, which draws nothing.
    /// </summary>
    public static readonly CVarDef<bool> ExplosionParticleCull =
        CVarDef.Create("klovn.explosion.particle_cull", true, CVar.CLIENTONLY);
}
