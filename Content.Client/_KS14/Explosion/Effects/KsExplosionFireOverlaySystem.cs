using Content.Client._KS14.Graphics;
using Content.Shared._KS14.IoC;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Puts the <see cref="KsExplosionFireOverlay"/> into the overlay manager, and takes it out again.
/// </summary>
public sealed partial class KsExplosionFireOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private SystemCollectionHookManager _systemCollectionHookManager = default!;

    private static readonly ProtoId<ShaderPrototype> UnshadedShader = "unshaded";
    private static readonly ProtoId<ShaderPrototype> AdditiveShader = "KsParticleAdditive";

    public override void Initialize()
    {
        base.Initialize();
        _systemCollectionHookManager.HookAction(OnDependenciesReady);
    }

    private void OnDependenciesReady(IDependencyCollection dependencyCollection)
    {
        var overlay = new KsExplosionFireOverlay(ProtoMan.Index(UnshadedShader).Instance(), ProtoMan.Index(AdditiveShader).Instance())
        {
            ZIndex = KsExplosionFireOverlay.ContentZIndex,
        };
        dependencyCollection.InjectDependencies(overlay, oneOff: true);
        _overlayManager.AddOverlay(overlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayManager.KsRemoveAndDisposeOverlay<KsExplosionFireOverlay>();
    }
}
