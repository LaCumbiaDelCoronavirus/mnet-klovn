using Content.Client._KS14.Graphics;
using Content.Shared._KS14.IoC;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Explosion.Shockwave;

public sealed partial class KsShockwaveOverlaySystem : EntitySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private SystemCollectionHookManager _systemCollectionHookManager = default!;

    private static readonly ProtoId<ShaderPrototype> ShaderPrototype = "KsShockwave";

    public override void Initialize()
    {
        base.Initialize();
        _systemCollectionHookManager.HookAction(OnDependenciesReady);
    }

    private void OnDependenciesReady(IDependencyCollection dependencyCollection)
    {
        var shaderPrototype = ProtoMan.Index(ShaderPrototype);
        var shaders = new ShaderInstance[KsShockwaveSystem.MaxShockwaves];
        for (var i = 0; i < shaders.Length; i++)
            shaders[i] = shaderPrototype.InstanceUnique();

        var shockwaveOverlay = new KsShockwaveOverlay(shaders);
        dependencyCollection.InjectDependencies(shockwaveOverlay, oneOff: true);

        _overlayManager.AddOverlay(shockwaveOverlay);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overlayManager.KsRemoveAndDisposeOverlay<KsShockwaveOverlay>();
    }
}
