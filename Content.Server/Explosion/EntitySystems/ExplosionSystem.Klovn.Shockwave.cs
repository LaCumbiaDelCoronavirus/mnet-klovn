using Content.Server._KS14.Explosion.Shockwave;

namespace Content.Server.Explosion.EntitySystems;

// The shockwave that pushes things beyond the blast.
public sealed partial class ExplosionSystem
{
    [Dependency] private KsShockwavePushSystem _ksShockwavePushSystem = default!;
}
