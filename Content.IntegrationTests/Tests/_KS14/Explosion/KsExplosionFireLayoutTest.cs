#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Client._KS14.Explosion.Effects;
using NUnit.Framework;
using Robust.Shared.Maths;
using Robust.Shared.Random;

namespace Content.IntegrationTests.Tests._KS14.Explosion;

/// <summary>
///     Where an explosion's fireballs go (<see cref="KsExplosionFireLayout"/>): over every tile of the blast, and not past
///         the walls around it.
/// </summary>
[TestFixture]
[TestOf(typeof(KsExplosionFireLayout))]
public sealed class KsExplosionFireLayoutTest
{
    /// <summary>
    ///     How far past a wall's face a fireball may lick, in tiles.
    /// </summary>
    private const float MaxPastFace = 0.5f;

    private const int Seeds = 20;

    /// <summary>
    ///     A blast of <paramref name="radius"/> tiles, cut short on one side by a wall one tile thick.
    /// </summary>
    private static (Dictionary<Vector2i, int> Open, HashSet<Vector2i> Walls) MakeBlast(int radius)
    {
        var open = new Dictionary<Vector2i, int>();
        var walls = new HashSet<Vector2i>();
        var wallColumn = radius / 2;
        for (var x = -radius; x <= radius; x++)
        {
            for (var y = -radius; y <= radius; y++)
            {
                var tile = new Vector2i(x, y);
                var distance = (int)MathF.Round(new Vector2(x, y).Length());
                if (distance > radius || x > wallColumn)
                    continue;

                if (x == wallColumn)
                    walls.Add(tile);
                else
                    open.Add(tile, distance);
            }
        }

        return (open, walls);
    }

    private static IEnumerable<(List<KsExplosionFireball> Fireballs, int Seed)> Fill(
        Dictionary<Vector2i, int> open,
        HashSet<Vector2i> walls,
        int radius)
    {
        for (var seed = 0; seed < Seeds; seed++)
        {
            var random = new RobustRandom();
            random.SetSeed(seed);
            yield return (KsExplosionFireLayout.Fill(open, walls, radius, random), seed);
        }
    }

    [TestCase(2)]
    [TestCase(5)]
    [TestCase(12)]
    public void EveryTileIsUnderFireAsSoonAsItIsHit(int radius)
    {
        var (open, walls) = MakeBlast(radius);
        foreach (var (fireballs, seed) in Fill(open, walls, radius))
        {
            var bare = open.Where(tile => !fireballs.Any(fireball =>
                    fireball.Ring <= tile.Value &&
                    Vector2.Distance(fireball.Position, tile.Key + Vector2Helpers.Half) <= fireball.Radius + 1e-3f))
                .Select(tile => tile.Key);

            Assert.That(bare, Is.Empty, $"Tiles without fire in time, seed {seed}.");
        }
    }

    [TestCase(2)]
    [TestCase(5)]
    [TestCase(12)]
    public void FireStopsAtAWall(int radius)
    {
        var (open, walls) = MakeBlast(radius);
        foreach (var (fireballs, seed) in Fill(open, walls, radius))
        {
            foreach (var fireball in fireballs)
            {
                var pastFace = walls.Max(wall => fireball.Radius - DistanceToTile(fireball.Position, wall));
                Assert.That(pastFace, Is.LessThanOrEqualTo(MaxPastFace + 1e-3f),
                    $"A fireball at {fireball.Position} of radius {fireball.Radius} shows through the wall, seed {seed}.");
            }
        }
    }

    public static float DistanceToTile(Vector2 position, Vector2i tile)
    {
        var closest = Vector2.Clamp(position, tile, tile + Vector2i.One);
        return Vector2.Distance(position, closest);
    }
}
