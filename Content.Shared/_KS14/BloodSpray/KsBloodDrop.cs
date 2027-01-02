using System.Numerics;

namespace Content.Shared._KS14.BloodSpray;

/// <summary>
///     How the blood of a hit falls, by what dealt it.
/// </summary>
public enum KsBloodPatternShape : byte
{
    /// <summary>
    ///     A narrow fan of fine drops thrown out behind the victim: a bullet, a stab.
    /// </summary>
    Fan,

    /// <summary>
    ///     A curved line of cast-off drops, along the swing: a blade.
    /// </summary>
    Arc,

    /// <summary>
    ///     A blot under the victim, if anything: a fist, a club.
    /// </summary>
    Blot,

    /// <summary>
    ///     A few fine drops thrown a little way back at the attacker, out of the entry wound: a bullet that stayed in.
    /// </summary>
    BackSpatter,
}

public enum KsBloodDropKind : byte
{
    /// <summary>
    ///     A few specks.
    /// </summary>
    Fine,

    /// <summary>
    ///     One round drop.
    /// </summary>
    Drop,

    /// <summary>
    ///     A drop with a tail, pointing the way it flew.
    /// </summary>
    Streak,

    /// <summary>
    ///     A soaked patch.
    /// </summary>
    Blot,
}

/// <summary>
///     One mark of a <see cref="KsBloodPatterns">pattern</see>.
/// </summary>
/// <param name="Position">Where it is from the victim, in metres: x the way the blood flies, y to the left of it.</param>
/// <param name="Rotation">Its turn from the way the blood flies.</param>
/// <param name="Alpha">How thick the blood is, from 0 to 1.</param>
public readonly record struct KsBloodDrop(KsBloodDropKind Kind, Vector2 Position, Angle Rotation, float Alpha);
