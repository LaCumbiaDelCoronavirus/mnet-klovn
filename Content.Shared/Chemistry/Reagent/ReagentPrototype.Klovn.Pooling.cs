namespace Content.Shared.Chemistry.Reagent;

public sealed partial class ReagentPrototype
{
    /// <summary>
    ///     Whether a puddle of this lies in a round pool that widens as it fills, as blood does, until it joins the
    ///         puddles next to it. Only looks.
    /// </summary>
    /// <seealso cref="Content.Shared._KS14.Fluids.Pools.KsPuddlePoolVisualsComponent"/>
    [DataField("ksPools")]
    public bool KsPools;
}
