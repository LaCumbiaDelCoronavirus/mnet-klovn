using Robust.Shared.Player;

namespace Content.Shared.Effects;

public abstract partial class SharedColorFlashEffectSystem : EntitySystem
{
    /// <param name="ksFull">KS14: whether to go all the way to the colour, on anything, as a melee hit does. Otherwise it is a passing tint of mobs, for hits that come fast.</param>
    public abstract void RaiseEffect(Color color, List<EntityUid> entities, Filter filter, bool ksFull = false /* KS14: added param */);
}
