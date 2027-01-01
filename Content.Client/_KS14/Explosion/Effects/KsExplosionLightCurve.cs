namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     An explosion light's brightness, radius and colour over time: a spike, a fall to a fire's glow, and, for the
///         bigger ones, a dying ember.
/// </summary>
/// <param name="Rings">How many rings of tiles the explosion spreads over.</param>
/// <param name="HasEmber">Whether an ember is left glowing, rather than the light falling to nothing.</param>
/// <param name="Flash">Whether it spikes. Off, it eases in and stays dim.</param>
/// <param name="DurationScale">Multiplies how long the fall and the ember take.</param>
public readonly record struct KsExplosionLightCurve(
    int Rings,
    bool HasEmber,
    bool Flash,
    Color FlashColor,
    Color FireColor,
    Color EmberColor,
    float DurationScale = 1f)
{
    /// <summary>
    ///     The brightest the light ever is, and the brightest it is for a player who turned flashes off.
    /// </summary>
    public const float MaxEnergy = 12f;

    public const float MaxEnergyWithoutFlash = 3f;

    private const float MaxRadius = 24f;
    private const float FlashTime = 0.06f;
    private const float EaseInTime = 0.15f;
    private const float EmberTime = 1.2f;
    private const float EmberEnergy = 1f;
    private const float EmberRadius = 2f;

    /// <summary>
    ///     How much of the flash's colour there is over the fire's.
    /// </summary>
    private const float FlashColorShare = 0.7f;

    private const float FlickerDepth = 0.15f;
    private const float FlickerFrequency = 12f;

    public float PeakEnergy => MathF.Min(3f + 0.6f * Rings, Flash ? MaxEnergy : MaxEnergyWithoutFlash);

    private float PeakTime => Flash ? FlashTime : EaseInTime;

    private float FallTime => MathF.Min(0.35f + 0.04f * Rings, 0.9f) * DurationScale;

    private float ScaledEmberTime => EmberTime * DurationScale;

    /// <summary>
    ///     When the light is out, in seconds.
    /// </summary>
    public float Duration => PeakTime + FallTime + (HasEmber ? ScaledEmberTime : 0f);

    public Sample Evaluate(float age)
    {
        var peakRadius = MathF.Min(1.5f * Rings + 3f, MaxRadius);
        var fireRadius = MathF.Min(Rings + 1f, peakRadius);
        var peakColor = Flash ? Color.InterpolateBetween(FireColor, FlashColor, FlashColorShare) : FireColor;

        if (age < PeakTime)
        {
            var easeIn = Flash ? 1f : age / PeakTime;
            return new Sample(PeakEnergy * easeIn, peakRadius, peakColor);
        }

        var restEnergy = HasEmber ? EmberEnergy : 0f;
        var fall = (age - PeakTime) / FallTime;
        if (fall < 1f)
        {
            var left = (1f - fall) * (1f - fall);
            return new Sample(
                MathHelper.Lerp(restEnergy, PeakEnergy, left),
                MathHelper.Lerp(peakRadius, fireRadius, fall),
                Color.InterpolateBetween(peakColor, FireColor, fall));
        }

        var dying = Math.Clamp((age - PeakTime - FallTime) / ScaledEmberTime, 0f, 1f);
        var flicker = 1f + FlickerDepth * MathF.Sin(age * FlickerFrequency * MathF.Tau);
        return new Sample(
            restEnergy * (1f - dying) * flicker,
            MathHelper.Lerp(fireRadius, EmberRadius, dying),
            Color.InterpolateBetween(FireColor, EmberColor, dying));
    }

    public readonly record struct Sample(float Energy, float Radius, Color Color);
}
