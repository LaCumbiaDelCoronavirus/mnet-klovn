using Robust.Shared.Analyzers;

namespace Content.Client._KS14.Explosion.Shockwave;

/// <summary>
///     The wave of distorted air running out from an explosion. On the explosion's effect entity, which keeps the time,
///         until the wave has died away.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(KsShockwaveSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class KsShockwaveComponent : Component
{
    [ViewVariables]
    public KsShockwaveCurve Curve;
}
