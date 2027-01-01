using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Explosion.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.Explosion.EntitySystems;

// The look an entity gives its own explosions.
public sealed partial class ExplosionSystem
{
    [Dependency] private EntityQuery<KsExplosionLookComponent> _ksExplosionLookQuery = default!;

    /// <summary>
    ///     The look <paramref name="causeUid"/> names for its explosions. Read when the explosion is queued, as the
    ///         entity is usually deleted before it goes off.
    /// </summary>
    private ProtoId<KsExplosionLookPrototype>? KsGetExplosionLook(EntityUid? causeUid)
    {
        return _ksExplosionLookQuery.TryComp(causeUid, out var lookComponent) ? lookComponent.Look : default(ProtoId<KsExplosionLookPrototype>?);
    }

    private void KsSetExplosionLook(EntityUid visualUid, ProtoId<KsExplosionLookPrototype>? look)
    {
        if (look == null)
            return;

        var visualsComponent = Comp<ExplosionVisualsComponent>(visualUid);
        visualsComponent.KsLook = look;
        Dirty(visualUid, visualsComponent);
    }
}
