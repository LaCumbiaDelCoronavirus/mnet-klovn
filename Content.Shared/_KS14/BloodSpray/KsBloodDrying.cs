using Robust.Shared.Serialization;

namespace Content.Shared._KS14.BloodSpray;

/// <summary>
///     When a mark of blood was spilled, and when it is to have faded away. All that is ever sent about its drying:
///         each client works out from it, and the time, how the mark looks by now.
/// </summary>
[Serializable, NetSerializable]
public record struct KsBloodDrying(TimeSpan SpilledAt)
{
    /// <summary>
    ///     How long blood takes to dry.
    /// </summary>
    public static readonly TimeSpan DryTime = TimeSpan.FromMinutes(4);

    /// <summary>
    ///     How long a mark that is to go takes to fade away.
    /// </summary>
    public static readonly TimeSpan FadeTime = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     How much of its own brightness blood has when it is spilled: as much as makes a mark the shade of a puddle,
    ///         whose sprites are drawn that much darker than those of marks.
    /// </summary>
    private const float FreshBrightness = 0.77f;

    /// <summary>
    ///     How much of its own brightness dried blood keeps, and how far it has turned to <see cref="DriedBrown"/>: only
    ///         so far, for the blood of each species to stay told apart.
    /// </summary>
    private const float DriedBrightness = 0.45f;

    private const float DriedBrownShare = 0.35f;

    private static readonly Color DriedBrown = new(0.24f, 0.13f, 0.05f);

    /// <summary>
    ///     When the mark is gone. Null for one that stays.
    /// </summary>
    public TimeSpan? GoneAt;

    public readonly bool IsFading => GoneAt != null;

    public readonly bool IsGone(TimeSpan now) => GoneAt <= now;

    /// <summary>
    ///     The same mark, fading away from <paramref name="now"/> on.
    /// </summary>
    public readonly KsBloodDrying Fade(TimeSpan now) => this with { GoneAt = now + FadeTime };

    /// <summary>
    ///     The colour the mark has by <paramref name="now"/>, of blood of <paramref name="bloodColor"/>, whose alpha it
    ///         keeps until it fades.
    /// </summary>
    public readonly Color GetColor(Color bloodColor, TimeSpan now)
    {
        var color = GetColor(bloodColor, (float)((now - SpilledAt) / DryTime));
        if (GoneAt is { } goneAt)
            color.A *= Math.Clamp((float)((goneAt - now) / FadeTime), 0f, 1f);

        return color;
    }

    /// <summary>
    ///     The colour of blood of <paramref name="bloodColor"/> that is <paramref name="dryness"/> dry, from 0, just
    ///         spilled, to 1. Most of the change is early on.
    /// </summary>
    public static Color GetColor(Color bloodColor, float dryness)
    {
        var wetness = 1f - Math.Clamp(dryness, 0f, 1f);

        var fresh = Scale(bloodColor, FreshBrightness);
        var dried = Color.InterpolateBetween(Scale(bloodColor, DriedBrightness), DriedBrown, DriedBrownShare);
        return Color.InterpolateBetween(dried, fresh, wetness * wetness).WithAlpha(bloodColor.A);
    }

    private static Color Scale(Color color, float brightness) => new(color.R * brightness, color.G * brightness, color.B * brightness, color.A);
}
