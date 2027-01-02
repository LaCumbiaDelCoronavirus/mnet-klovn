using Content.Shared._KS14.Impacts;
using Content.Shared.Mobs.Components;

namespace Content.Client.Effects;

// How strongly a hit that isn't a full flash tints, and what it tints.
public sealed partial class ColorFlashEffectSystem
{
    /// <summary>
    ///     How far towards the flash's colour a sprite goes at first. All the way, a mob under fire was a solid red shape.
    /// </summary>
    private const float KsTintStrength = 0.6f;

    /// <summary>
    ///     How long that lasts, in seconds. Any longer, and under steady fire it never clears.
    /// </summary>
    private const float KsTintLength = 0.2f;

    [Dependency] private EntityQuery<KsImpactSurfaceComponent> _ksImpactSurfaceQuery = default!;
    [Dependency] private EntityQuery<MobStateComponent> _ksMobStateQuery = default!;

    /// <summary>
    ///     Whether a hit tints <paramref name="uid"/>. Not a wall or the like: a whole tile turned dark red, and its debris
    ///         and marks show the hit already.
    /// </summary>
    private bool KsShowsTint(EntityUid uid)
    {
        return !_ksImpactSurfaceQuery.HasComp(uid) || _ksMobStateQuery.HasComp(uid);
    }

    private static float KsGetLength(bool full) => full ? AnimationLength : KsTintLength;

    private static Color KsGetTint(Color spriteColor, Color flashColor, bool full)
    {
        return full ? flashColor : Color.InterpolateBetween(spriteColor, flashColor, KsTintStrength);
    }
}
