using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Content.Shared.FixedPoint;
using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.HitReaction;

/// <summary>
///     Shows hits: whoever is hit jolts away from the blow and flashes, and a melee hit is also felt by both sides'
///         cameras and seen where it lands, if its weapon has <see cref="Weapons.Melee.KsMeleeHitEffectsComponent"/>. All of it is cosmetic and on clients only; the server just passes on the hits
///         a client can't have shown itself.
/// </summary>
public abstract partial class KsSharedHitReactionSystem : EntitySystem
{
    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";
    private static readonly ProtoId<DamageTypePrototype> PiercingDamage = "Piercing";
    private static readonly ProtoId<DamageTypePrototype> StructuralDamage = "Structural";

    /// <summary>
    ///     Shows a melee hit, from code the attacker's client predicts: that client shows it at once, and the server
    ///         sends it to everyone else who can see it.
    /// </summary>
    public abstract void PlayMeleeHit(KsMeleeHit hit);

    /// <summary>
    ///     Shows a hit on this client only, for something that already reaches every client once (a projectile's or a
    ///         hitscan's impact). Does nothing on the server.
    /// </summary>
    /// <param name="direction">Which way the hit was going, in the world. Needn't be normalised.</param>
    public virtual void PlayHit(EntityUid target, Vector2 direction, float damage)
    {
    }

    /// <summary>
    ///     Shows a hit no client predicts to everyone who can see it. Does nothing on a client.
    /// </summary>
    /// <inheritdoc cref="PlayHit"/>
    public virtual void SendHit(EntityUid target, Vector2 direction, float damage)
    {
    }

    /// <summary>
    ///     What a melee hit of <paramref name="damage"/> looks like: by whichever of slash, pierce and everything else it
    ///         did most of. Structural damage looks like nothing in particular: a fire axe still cuts.
    /// </summary>
    public static KsMeleeImpact GetImpact(DamageSpecifier damage)
    {
        var slash = damage.DamageDict.GetValueOrDefault(SlashDamage);
        var pierce = damage.DamageDict.GetValueOrDefault(PiercingDamage);
        var other = damage.GetTotal() - slash - pierce - damage.DamageDict.GetValueOrDefault(StructuralDamage);

        if (slash > FixedPoint2.Zero && slash >= pierce && slash >= other)
            return KsMeleeImpact.Slash;

        return pierce > FixedPoint2.Zero && pierce >= other ? KsMeleeImpact.Pierce : KsMeleeImpact.Blunt;
    }
}
