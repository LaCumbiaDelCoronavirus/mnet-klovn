using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.Explosion.Visuals;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Swaps an explosion's visuals for those of its style: the one the exploding entity names, or its explosion type,
///         or else the one the player chose (<see cref="KsCCVars.ExplosionLook"/>).
/// </summary>
public sealed partial class KsExplosionLookSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;

    private ProtoId<KsExplosionLookPrototype> _look;

    public override void Initialize()
    {
        base.Initialize();
        Subs.CVar(_configurationManager, KsCCVars.ExplosionLook, OnLookChanged, true);
    }

    private void OnLookChanged(string look)
    {
        _look = look;
        if (!ProtoMan.HasIndex(_look))
            Log.Warning($"There is no explosion look '{look}', so explosions look as usual.");
    }

    /// <summary>
    ///     What an explosion that spreads over <paramref name="rings"/> rings of tiles has instead of
    ///         <paramref name="visuals"/>, which is often just those.
    /// </summary>
    /// <param name="named">
    ///     The look that content asks for, by the exploding entity or else the explosion type. It is used however big the
    ///         explosion is: <see cref="KsExplosionLookPrototype.MaxTier"/> only limits the player's own choice.
    /// </param>
    public KsExplosionVisualsPrototype Apply(
        KsExplosionVisualsPrototype visuals,
        int rings,
        ProtoId<KsExplosionLookPrototype>? named = null)
    {
        if (ProtoMan.TryIndex(named ?? _look, out var look) &&
            (named != null || visuals.GetTier(rings) <= look.MaxTier) &&
            look.Visuals.TryGetValue(visuals.ID, out var replacement))
            return ProtoMan.Index(replacement);

        return visuals;
    }
}
