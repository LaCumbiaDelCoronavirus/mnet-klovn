using Robust.Client.Graphics;

namespace Content.Client._KS14.HitReaction;

/// <summary>
///     On a sprite that was hit, from its white flash until it may flash again. Client-only.
/// </summary>
[RegisterComponent, Access(typeof(KsHitFlashSystem))]
public sealed partial class KsHitFlashComponent : Component
{
    /// <summary>
    ///     The flash's shader, or null once it is over.
    /// </summary>
    [ViewVariables]
    public ShaderInstance? Shader;

    [ViewVariables(VVAccess.ReadOnly)]
    public TimeSpan Elapsed;
}
