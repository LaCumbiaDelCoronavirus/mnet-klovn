namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     When each ring of an explosion's fire appears, and how long it burns. Fire runs outwards at its own pace, but
///         never ahead of the damage.
/// </summary>
public sealed class KsExplosionFireReveal(int rings, float durationScale)
{
    /// <summary>
    ///     The slowest the fire spreads, in rings a second, and the longest it takes to reach the last ring, in seconds.
    /// </summary>
    private const float MinSpeed = 45f;

    private const float MaxSpreadTime = 0.25f;

    /// <summary>
    ///     How long a fireball lives at the centre and in the outermost ring, in seconds.
    /// </summary>
    private const float CentreLife = 0.9f;

    private const float EdgeLife = 0.45f;

    private readonly float[] _starts = new float[rings];
    private readonly float _speed = MathF.Max(MinSpeed, rings / MaxSpreadTime);

    /// <summary>
    ///     The last ring damage had reached at the last <see cref="Advance"/>, and when that last rose.
    /// </summary>
    private int _limit = -1;

    private float _limitRaisedAge;

    /// <summary>
    ///     How many rings, from the centre out, have fire.
    /// </summary>
    public int Revealed { get; private set; }

    public bool Finished => Revealed >= rings;

    /// <summary>
    ///     Lights every ring that is due at <paramref name="age"/>, out to ring <paramref name="limit"/>.
    /// </summary>
    public void Advance(float age, int limit)
    {
        if (limit > _limit)
        {
            _limitRaisedAge = _limit < 0 ? 0f : age;
            _limit = limit;
        }

        while (!Finished && Revealed <= _limit)
        {
            var start = MathF.Max(Revealed / _speed, _limitRaisedAge);
            if (start > age)
                return;

            _starts[Revealed++] = start;
        }
    }

    /// <summary>
    ///     When ring <paramref name="ring"/> caught fire. Only meaningful once revealed.
    /// </summary>
    public float GetStart(int ring) => _starts[ring];

    /// <summary>
    ///     How long the fireballs of ring <paramref name="ring"/> live, in seconds.
    /// </summary>
    public float GetLife(int ring)
    {
        var outwards = rings > 1 ? ring / (rings - 1f) : 0f;
        return MathHelper.Lerp(CentreLife, EdgeLife, outwards) * durationScale;
    }
}
