namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     When each ring of an explosion's fire appears, how fast it swells, and how long it burns. Fire appears with the
///         damage, all of it at once if that is how the damage was done: a broken floor must never be seen before the fire
///         that broke it. That it spreads outwards shows in the swelling alone, which takes longer further out.
/// </summary>
public sealed class KsExplosionFireReveal(int rings, float durationScale)
{
    /// <summary>
    ///     How long a fireball lives at the centre and in the outermost ring, in seconds.
    /// </summary>
    private const float CentreLife = 0.95f;

    private const float EdgeLife = 0.55f;

    /// <summary>
    ///     How long a fireball takes to reach its full size at the centre and in the outermost ring, in seconds.
    /// </summary>
    private const float CentreSwellTime = 0.05f;

    private const float EdgeSwellTime = 0.15f;

    private readonly float[] _starts = new float[rings];

    /// <summary>
    ///     How many rings, from the centre out, have fire.
    /// </summary>
    public int Revealed { get; private set; }

    public bool Finished => Revealed >= rings;

    /// <summary>
    ///     Lights every ring out to ring <paramref name="limit"/>, the last that has taken damage, that wasn't yet.
    /// </summary>
    public void Advance(float age, int limit)
    {
        // What is there from the beginning began with the effect, which the first frame is already some way into.
        var start = Revealed == 0 ? 0f : age;
        while (!Finished && Revealed <= limit)
            _starts[Revealed++] = start;
    }

    /// <summary>
    ///     When ring <paramref name="ring"/> caught fire. Only meaningful once revealed.
    /// </summary>
    public float GetStart(int ring) => _starts[ring];

    /// <summary>
    ///     How long the fireballs of ring <paramref name="ring"/> live, in seconds.
    /// </summary>
    public float GetLife(int ring) => MathHelper.Lerp(CentreLife, EdgeLife, GetOutwards(ring)) * durationScale;

    /// <summary>
    ///     How long the fireballs of ring <paramref name="ring"/> take to reach their full size, in seconds.
    /// </summary>
    public float GetSwellTime(int ring) => MathHelper.Lerp(CentreSwellTime, EdgeSwellTime, GetOutwards(ring));

    private float GetOutwards(int ring) => rings > 1 ? ring / (rings - 1f) : 0f;
}
