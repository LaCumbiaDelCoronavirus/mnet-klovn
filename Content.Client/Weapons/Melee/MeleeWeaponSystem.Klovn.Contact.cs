using Content.Client._KS14.Weapons.Melee;
using Content.Client.Animations;
using Content.Client.Weapons.Melee.Components;
using Robust.Client.GameObjects;

namespace Content.Client.Weapons.Melee;

// Swings that stop in what they hit.
public sealed partial class MeleeWeaponSystem
{
    [Dependency] private KsMeleeContactSystem _ksMeleeContactSystem = default!;

    /// <summary>
    ///     Shows the impacts of the hit <paramref name="user"/>'s swing landed, if it landed one, and draws the swing
    ///         stopping there instead of passing through.
    /// </summary>
    /// <returns>False if the swing is still to be drawn as usual.</returns>
    private bool KsTryPlayContactSwing(EntityUid user, Entity<SpriteComponent> arcEntity, WeaponArcAnimation arcAnimation, bool sweep, Angle angle, Angle spriteRotation, float length, float offset)
    {
        // A bite or a punch is drawn on its target as it is.
        if (!_ksMeleeContactSystem.TryTake(user, out var hit) || arcAnimation == WeaponArcAnimation.None)
            return false;

        _ksMeleeContactSystem.SpawnImpacts(hit.Value);

        // A held sweep goes on through everything in its way.
        if (sweep)
            return false;

        var (arcUid, spriteComponent) = arcEntity;
        var slash = arcAnimation == WeaponArcAnimation.Slash;
        var animation = slash
            ? KsMeleeSwingVisuals.GetSlashContact(spriteComponent.Rotation, angle, spriteRotation, length, offset, hit.Value.Heavy, spriteComponent.Color)
            : KsMeleeSwingVisuals.GetThrustContact(spriteComponent.Rotation, spriteRotation, length, offset, hit.Value.Heavy, spriteComponent.Color);

        EnsureComp<TrackUserComponent>(arcUid).User = user;
        _animation.Play(arcUid, animation, slash ? SlashAnimationKey : ThrustAnimationKey);
        return true;
    }
}
