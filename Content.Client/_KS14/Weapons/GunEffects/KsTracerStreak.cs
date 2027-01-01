using System.Numerics;
using Content.Shared._KS14.Weapons.GunEffects;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     The streak behind one projectile. It outlives the projectile, fading where it is.
/// </summary>
public sealed class KsTracerStreak(EntityUid projectile, KsTracerComponent tracer)
{
    public readonly Color Color = tracer.Color;
    public readonly float Width = tracer.Width;

    private readonly float _duration = (float)tracer.Duration.TotalSeconds;
    private readonly List<(Vector2 Position, float Age)> _points = new();

    /// <summary>
    ///     What draws the streak out. Null once it no longer does, and the streak only fades.
    /// </summary>
    public EntityUid? Projectile = projectile;

    /// <summary>
    ///     The grid or map the points are on, so that they move with it.
    /// </summary>
    public EntityUid Frame;

    /// <summary>
    ///     Where the projectile has been, oldest first and in <see cref="Frame"/>'s own coordinates, and how many seconds ago.
    /// </summary>
    public IReadOnlyList<(Vector2 Position, float Age)> Points => _points;

    /// <summary>
    ///     How strong the streak is at a point of some age, from 1 at the projectile to 0 at the tail.
    /// </summary>
    public float GetStrength(float age) => Math.Clamp(1f - age / _duration, 0f, 1f);

    /// <summary>
    ///     Draws the streak out to where the projectile is now. One that has not moved keeps its head bright.
    /// </summary>
    public void Extend(Vector2 position)
    {
        if (_points.Count > 1 && _points[^1].Position == position)
            _points.RemoveAt(_points.Count - 1);

        _points.Add((position, 0f));
    }

    public void Fade(float seconds)
    {
        for (var i = 0; i < _points.Count; i++)
        {
            _points[i] = _points[i] with { Age = _points[i].Age + seconds };
        }

        // The newest of the faded points stays as the end of the tail, or the tail would be cut off at the next one
        var faded = _points.FindLastIndex(point => point.Age >= _duration);
        if (faded == _points.Count - 1)
            _points.Clear();
        else if (faded > 0)
            _points.RemoveRange(0, faded);
    }

    /// <summary>
    ///     Moves every point, for a change of <see cref="Frame"/>.
    /// </summary>
    public void Transform(Matrix3x2 matrix)
    {
        for (var i = 0; i < _points.Count; i++)
        {
            _points[i] = _points[i] with { Position = Vector2.Transform(_points[i].Position, matrix) };
        }
    }

    public void Clear() => _points.Clear();
}
