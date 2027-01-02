using System.Numerics;
using Robust.Shared.Serialization;

namespace Content.Shared._KS14.HitReaction;

/// <summary>
///     What a melee hit looks like where it lands.
/// </summary>
[Serializable, NetSerializable]
public enum KsMeleeImpact : byte
{
    Blunt,
    Slash,
    Pierce,
}

/// <summary>
///     One melee attack that did damage, for <see cref="KsSharedHitReactionSystem.PlayMeleeHit"/>.
/// </summary>
/// <param name="Damage">The damage dealt to each target, on average.</param>
/// <param name="Heavy">Whether it was a wide swing.</param>
/// <param name="Effects">Whether the weapon has <see cref="Weapons.Melee.KsMeleeHitEffectsComponent"/>. Without it, a hit only marks surfaces.</param>
public readonly record struct KsMeleeHit(EntityUid Attacker, List<EntityUid> Targets, float Damage, bool Heavy, KsMeleeImpact Impact, bool Effects);

/// <summary>
///     Tells a client to show a <see cref="KsMeleeHit"/> it did not predict.
/// </summary>
[Serializable, NetSerializable]
public sealed class KsMeleeHitReactionEvent : EntityEventArgs
{
    public NetEntity Attacker;
    public List<NetEntity> Targets = new();
    public float Damage;
    public bool Heavy;
    public KsMeleeImpact Impact;
    public bool Effects;
}

/// <summary>
///     Tells a client to show a hit that came from a direction rather than from an attacker.
/// </summary>
[Serializable, NetSerializable]
public sealed class KsHitReactionEvent : EntityEventArgs
{
    public NetEntity Target;

    /// <summary>
    ///     Which way the hit was going, in the world. Not normalised.
    /// </summary>
    public Vector2 Direction;

    public float Damage;
}
