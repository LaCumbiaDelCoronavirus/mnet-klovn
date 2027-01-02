using Content.Shared._KS14.Explosion.Visuals;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Swaps an explosion's visuals for those of its style: the one the exploding entity names, or its explosion type,
///         or else the default one (<see cref="KsExplosionLookPrototype.Default"/>).
/// </summary>
public sealed partial class KsExplosionLookSystem : EntitySystem
{
    /// <summary>
    ///     What an explosion that spreads over <paramref name="rings"/> rings of tiles has instead of
    ///         <paramref name="visuals"/>, which is often just those.
    /// </summary>
    /// <param name="named">
    ///     The look that content asks for, by the exploding entity or else the explosion type. It is used however big the
    ///         explosion is: <see cref="KsExplosionLookPrototype.MaxTier"/> only limits the default look.
    /// </param>
    public KsExplosionVisualsPrototype Apply(
        KsExplosionVisualsPrototype visuals,
        int rings,
        ProtoId<KsExplosionLookPrototype>? named = null)
    {
        KsExplosionLookPrototype? look;
        if (named != null)
            ProtoMan.TryIndex(named, out look);
        else
            look = GetDefaultLook();

        if (look != null &&
            (named != null || visuals.GetTier(rings) <= look.MaxTier) &&
            look.Visuals.TryGetValue(visuals.ID, out var replacement))
            return ProtoMan.Index(replacement);

        return visuals;
    }

    // Not cached: there are a handful of looks, and this is asked once per explosion.
    private KsExplosionLookPrototype? GetDefaultLook()
    {
        foreach (var look in ProtoMan.EnumeratePrototypes<KsExplosionLookPrototype>())
        {
            if (look.Default)
                return look;
        }

        return null;
    }
}
