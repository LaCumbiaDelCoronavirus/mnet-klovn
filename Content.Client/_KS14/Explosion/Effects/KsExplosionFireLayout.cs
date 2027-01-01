using System.Numerics;
using Robust.Shared.Random;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     Fills the tiles an explosion covers with as few fireballs as it can: large ones where there is room, smaller ones
///         along walls and at the edge. Together they read as one fire, which still has the shape of the room it is in.
/// </summary>
public static class KsExplosionFireLayout
{
    /// <summary>
    ///     The most room, in tiles, that one fireball takes up, and its share of the explosion's radius below that.
    /// </summary>
    private const float MaxRoom = 3f;

    private const float RoomPerRadius = 0.45f;

    /// <summary>
    ///     How far a fireball reaches past its room, so that it licks at walls and meets its neighbours, in tiles.
    /// </summary>
    private const float Overreach = 0.35f;

    /// <summary>
    ///     How much further the fire may go where it ends in the open rather than at a wall, in tiles.
    /// </summary>
    private const float OpenSlack = 0.55f;

    /// <summary>
    ///     The share of a fireball's radius in which no other is needed, and how far off its tile's centre it may be
    ///         moved. Together no more than one, or there would be gaps.
    /// </summary>
    private const float CoverShare = 0.8f;

    private const float OffsetShare = 0.2f;

    /// <summary>
    ///     How far a fireball without any room to spare may still be off its tile's centre, in tiles.
    /// </summary>
    private const float MinOffset = 0.15f;

    /// <summary>
    ///     The least of its room that a fireball takes, as a share.
    /// </summary>
    private const float MinRoomShare = 0.8f;

    /// <summary>
    ///     How much fireballs vary in how long they live, and in how far into their animation they start.
    /// </summary>
    private const float MinLifeScale = 0.75f;

    public const float MaxLifeScale = 1.1f;
    private const float MaxHeadStart = 0.1f;

    /// <param name="openTiles">The tiles to fill, and the ring of the explosion each is in.</param>
    /// <param name="walls">The tiles in and around those that fire must not go past.</param>
    /// <param name="radius">The explosion's radius, in tiles.</param>
    /// <returns>Fireballs from the largest to the smallest, in tiles.</returns>
    public static List<KsExplosionFireball> Fill(
        Dictionary<Vector2i, int> openTiles,
        HashSet<Vector2i> walls,
        float radius,
        IRobustRandom random)
    {
        var maxRoom = Math.Clamp(radius * RoomPerRadius, 1f, MaxRoom);

        var places = new List<(Vector2i Tile, float Room)>(openTiles.Count);
        foreach (var tile in openTiles.Keys)
            places.Add((tile, GetRoom(tile, openTiles, walls, maxRoom)));

        // Shuffled first, as most of the middle has the same room, and would be filled in rows.
        random.Shuffle(places);
        places.Sort(static (a, b) => b.Room.CompareTo(a.Room));

        var fireballs = new List<KsExplosionFireball>();
        var covered = new HashSet<Vector2i>();
        foreach (var (tile, room) in places)
        {
            if (covered.Contains(tile))
                continue;

            var usedRoom = room * random.NextFloat(MinRoomShare, 1f);
            var ballRadius = usedRoom + Overreach;
            var maxOffset = MathF.Min(ballRadius * OffsetShare, MathF.Max(MinOffset, room - usedRoom));
            fireballs.Add(new KsExplosionFireball(
                tile + Vector2Helpers.Half + random.NextVector2(maxOffset),
                Cover(tile, ballRadius * CoverShare, openTiles, covered),
                ballRadius,
                Rotation: random.NextAngle(),
                LifeScale: random.NextFloat(MinLifeScale, MaxLifeScale),
                HeadStart: random.NextFloat(MaxHeadStart)));
        }

        return fireballs;
    }

    /// <summary>
    ///     How far it is from the centre of <paramref name="tile"/> to the nearest place fire can't be.
    /// </summary>
    private static float GetRoom(Vector2i tile, Dictionary<Vector2i, int> openTiles, HashSet<Vector2i> walls, float maxRoom)
    {
        var room = maxRoom;
        var range = (int)MathF.Ceiling(maxRoom);
        for (var x = -range; x <= range; x++)
        {
            for (var y = -range; y <= range; y++)
            {
                var other = tile + new Vector2i(x, y);
                if (openTiles.ContainsKey(other))
                    continue;

                var toEdge = new Vector2(MathF.Max(Math.Abs(x) - 0.5f, 0f), MathF.Max(Math.Abs(y) - 0.5f, 0f)).Length();
                room = MathF.Min(room, walls.Contains(other) ? toEdge : toEdge + OpenSlack);
            }
        }

        return room;
    }

    /// <summary>
    ///     Marks the tiles within <paramref name="range"/> of <paramref name="centre"/> as covered.
    /// </summary>
    /// <returns>The innermost ring among those it newly covers: when the fireball over them is due.</returns>
    private static int Cover(Vector2i centre, float range, Dictionary<Vector2i, int> openTiles, HashSet<Vector2i> covered)
    {
        var ring = openTiles[centre];
        var tileRange = (int)range;
        for (var x = -tileRange; x <= tileRange; x++)
        {
            for (var y = -tileRange; y <= tileRange; y++)
            {
                var tile = centre + new Vector2i(x, y);
                if (x * x + y * y <= range * range && openTiles.TryGetValue(tile, out var tileRing) && covered.Add(tile))
                    ring = Math.Min(ring, tileRing);
            }
        }

        return ring;
    }
}
