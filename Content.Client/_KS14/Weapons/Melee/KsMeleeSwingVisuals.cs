using System.Numerics;
using Robust.Client.Animations;
using Robust.Client.GameObjects;
using Robust.Shared.Animations;

namespace Content.Client._KS14.Weapons.Melee;

/// <summary>
///     Where a swung weapon is drawn: its rotation, and its offset from whoever swings it.
/// </summary>
public readonly record struct KsMeleeSwingPose(Angle Rotation, Vector2 Offset);

/// <summary>
///     The swing of a weapon that hit something (in fast, a moment's stop in what it hit, then through and gone), and the
///         fade of one that didn't.
/// </summary>
/// <remarks>
///     The weapon arc is deleted when any of its animations ends. Each key frame's time counts from the one before it.
/// </remarks>
public static class KsMeleeSwingVisuals
{
    /// <summary>
    ///     How long the weapon takes to reach what it hits. Short, as the hit itself shows at once.
    /// </summary>
    private const float StrikeSeconds = 0.04f;

    private const float LightHoldSeconds = 0.07f;
    private const float HeavyHoldSeconds = 0.11f;

    /// <summary>
    ///     The most of the swing's usual length it may stop for, so that a fast weapon's next swing isn't drawn over it.
    /// </summary>
    private const float MaxHoldShare = 0.35f;

    private const float FollowThroughSeconds = 0.13f;

    private const float MissFadeSeconds = 0.12f;

    /// <summary>
    ///     When a slow weapon that missed starts to fade: it used to hang there for most of a second.
    /// </summary>
    private const float MaxMissShownSeconds = 0.2f;

    /// <param name="direction">Which way the attack goes: the sprite's rotation before any animation.</param>
    /// <param name="arc">Signed width of the swing, from <c>direction + arc / 2</c> to <c>direction - arc / 2</c>.</param>
    /// <param name="spriteRotation">The weapon's wide-swing sprite rotation.</param>
    /// <param name="length">How long the weapon's usual swing is, in seconds.</param>
    /// <param name="offset">How far out from the user the weapon is drawn.</param>
    public static Animation GetSlashContact(Angle direction, Angle arc, Angle spriteRotation, float length, float offset, bool heavy, Color color)
    {
        KsMeleeSwingPose GetPose(Angle angle, float distance)
        {
            return new KsMeleeSwingPose(angle + spriteRotation, angle.RotateVec(new Vector2(0f, -offset * distance)));
        }

        return GetContact(GetPose(direction + arc * 0.5, 0.9f), GetPose(direction, 1f), GetPose(direction - arc * 0.5, 0.9f), length, heavy, color);
    }

    /// <inheritdoc cref="GetSlashContact"/>
    public static Animation GetThrustContact(Angle direction, Angle spriteRotation, float length, float offset, bool heavy, Color color)
    {
        KsMeleeSwingPose GetPose(float distance)
        {
            return new KsMeleeSwingPose(direction + spriteRotation, direction.RotateVec(new Vector2(0f, -offset * distance)));
        }

        return GetContact(GetPose(0.2f), GetPose(0.95f), GetPose(0.5f), length, heavy, color);
    }

    /// <summary>
    ///     Fades a swing that hit nothing, once the weapon is all the way round, a quarter of <paramref name="length"/> in.
    /// </summary>
    public static Animation GetMissFade(float length, Color color)
    {
        var start = MathF.Min(length * 0.5f, MathF.Max(length * 0.25f, MaxMissShownSeconds));
        return new Animation
        {
            Length = TimeSpan.FromSeconds(start + MissFadeSeconds),
            AnimationTracks = { GetTrack(nameof(SpriteComponent.Color), (color, 0f), (color, start), (color.WithAlpha(0f), MissFadeSeconds)) },
        };
    }

    private static Animation GetContact(KsMeleeSwingPose start, KsMeleeSwingPose contact, KsMeleeSwingPose end, float length, bool heavy, Color color)
    {
        var hold = MathF.Min(heavy ? HeavyHoldSeconds : LightHoldSeconds, length * MaxHoldShare);

        AnimationTrackComponentProperty GetContactTrack(string property, object from, object at, object to)
        {
            return GetTrack(property, (from, 0f), (at, StrikeSeconds), (at, hold), (to, FollowThroughSeconds));
        }

        return new Animation
        {
            Length = TimeSpan.FromSeconds(StrikeSeconds + hold + FollowThroughSeconds),
            AnimationTracks =
            {
                GetContactTrack(nameof(SpriteComponent.Rotation), start.Rotation, contact.Rotation, end.Rotation),
                GetContactTrack(nameof(SpriteComponent.Offset), start.Offset, contact.Offset, end.Offset),
                GetContactTrack(nameof(SpriteComponent.Color), color, color, color.WithAlpha(0f)),
            },
        };
    }

    private static AnimationTrackComponentProperty GetTrack(string property, params (object Value, float Time)[] keys)
    {
        var track = new AnimationTrackComponentProperty
        {
            ComponentType = typeof(SpriteComponent),
            Property = property,
            InterpolationMode = AnimationInterpolationMode.Linear,
        };

        foreach (var (value, time) in keys)
        {
            track.KeyFrames.Add(new AnimationTrackProperty.KeyFrame(value, time));
        }

        return track;
    }
}
