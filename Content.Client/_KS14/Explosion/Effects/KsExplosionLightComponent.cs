namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     The light of a <see cref="KsExplosionEffectComponent"/>, an entity parented to the effect's.
/// </summary>
[RegisterComponent, UnsavedComponent]
[Access(typeof(KsExplosionLightSystem))]
public sealed partial class KsExplosionLightComponent : Component
{
    [ViewVariables]
    public KsExplosionLightCurve Curve;
}
