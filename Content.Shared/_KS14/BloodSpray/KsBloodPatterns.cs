using System.Numerics;
using Content.Shared.Damage;
using Content.Shared.Damage.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared._KS14.BloodSpray;

/// <summary>
///     Lays out the blood a hit leaves on the floor. Nothing but rolls: the same random and hit give the same drops.
/// </summary>
public static class KsBloodPatterns
{
    private static readonly ProtoId<DamageTypePrototype> PiercingDamage = "Piercing";
    private static readonly ProtoId<DamageTypePrototype> SlashDamage = "Slash";
    private static readonly ProtoId<DamageTypePrototype> BluntDamage = "Blunt";

    /// <summary>
    ///     How many drops the weakest and the strongest hit leave, on average.
    /// </summary>
    private const float MinFanDrops = 1.2f;
    private const float MaxFanDrops = 4f;
    private const float MinArcDrops = 1.8f;
    private const float MaxArcDrops = 5f;
    private const float MinBackSpatterDrops = 0.8f;
    private const float MaxBackSpatterDrops = 2f;

    /// <summary>
    ///     How far behind the victim a fan begins, in metres.
    /// </summary>
    private const float FanStart = 0.35f;

    /// <summary>
    ///     How far off the hit's direction most of a fan's drops stay (one standard deviation).
    /// </summary>
    private static readonly Angle FanSpread = Angle.FromDegrees(8);

    /// <summary>
    ///     As <see cref="FanSpread"/>, for a back-spatter: wider, as little is behind it.
    /// </summary>
    private static readonly Angle BackSpatterSpread = Angle.FromDegrees(18);

    private const float MinArcRadius = 0.6f;
    private const float MaxArcRadius = 1f;

    /// <summary>
    ///     How much of a circle round the victim an arc covers.
    /// </summary>
    private static readonly Angle MinArcSweep = Angle.FromDegrees(50);
    private static readonly Angle MaxArcSweep = Angle.FromDegrees(110);

    /// <summary>
    ///     How much of a circle the gap between two of an arc's drops differs by, from even.
    /// </summary>
    private const float ArcGapJitter = 0.8f;

    /// <summary>
    ///     The shape of the blood of a hit that dealt <paramref name="damage"/>, by what most of it was.
    /// </summary>
    public static KsBloodPatternShape GetShape(DamageSpecifier damage)
    {
        var piercing = damage.DamageDict.GetValueOrDefault(PiercingDamage);
        var slash = damage.DamageDict.GetValueOrDefault(SlashDamage);
        var blunt = damage.DamageDict.GetValueOrDefault(BluntDamage);

        if (blunt > piercing && blunt > slash)
            return KsBloodPatternShape.Blot;

        return slash > piercing ? KsBloodPatternShape.Arc : KsBloodPatternShape.Fan;
    }

    /// <summary>
    ///     Adds the drops of a hit to <paramref name="drops"/>.
    /// </summary>
    /// <param name="strength">How hard the hit was, from 0 to 1. A blot's chance to be there at all.</param>
    /// <param name="reach">How far from the victim the blood may be thrown, in metres.</param>
    /// <param name="share">
    ///     How much of a whole pattern this hit adds, for one of many that make one together (a blast of pellets). Under
    ///         1 it may add nothing.
    /// </param>
    public static void Layout(List<KsBloodDrop> drops, KsBloodPatternShape shape, System.Random random, float strength, float reach, float share)
    {
        switch (shape)
        {
            case KsBloodPatternShape.Arc:
                LayoutArc(drops, random, RollCount(random, MathHelper.Lerp(MinArcDrops, MaxArcDrops, strength), share), reach);
                break;
            case KsBloodPatternShape.Blot:
                LayoutBlot(drops, random, strength * share);
                break;
            case KsBloodPatternShape.BackSpatter:
                LayoutBackSpatter(drops, random, RollCount(random, MathHelper.Lerp(MinBackSpatterDrops, MaxBackSpatterDrops, strength), share), reach);
                break;
            default:
                LayoutFan(drops, random, RollCount(random, MathHelper.Lerp(MinFanDrops, MaxFanDrops, strength), share), reach);
                break;
        }
    }

    /// <summary>
    ///     A whole number that comes to <paramref name="average"/> times <paramref name="share"/> over many hits, from
    ///         well under it to well over. At least one for a pattern of a hit's own.
    /// </summary>
    private static int RollCount(System.Random random, float average, float share)
    {
        var count = (int)(average * share * random.NextFloat(0.5f, 1.5f) + random.NextFloat());
        return share >= 1f ? Math.Max(count, 1) : count;
    }

    private static void LayoutFan(List<KsBloodDrop> drops, System.Random random, int count, float reach)
    {
        for (var i = 0; i < count; i++)
        {
            // Thickest close by, thinning out the further it is thrown.
            var thrown = random.NextFloat();
            var distance = MathHelper.Lerp(FanStart, MathF.Max(reach, FanStart), thrown * MathF.Sqrt(thrown));
            Angle bearing = random.NextGaussian(0d, FanSpread.Theta);
            var kind = random.NextFloat() switch
            {
                < 0.55f => KsBloodDropKind.Fine,
                < 0.8f => KsBloodDropKind.Drop,
                _ => KsBloodDropKind.Streak,
            };

            drops.Add(new KsBloodDrop(kind, bearing.ToVec() * distance, bearing, MathHelper.Lerp(1f, 0.85f, thrown) * random.NextFloat(0.85f, 1f)));
        }
    }

    private static void LayoutBackSpatter(List<KsBloodDrop> drops, System.Random random, int count, float reach)
    {
        for (var i = 0; i < count; i++)
        {
            var thrown = random.NextFloat();
            Angle bearing = random.NextGaussian(0d, BackSpatterSpread.Theta);
            var kind = random.NextFloat() < 0.75f ? KsBloodDropKind.Fine : KsBloodDropKind.Drop;

            drops.Add(new KsBloodDrop(kind, bearing.ToVec() * MathHelper.Lerp(FanStart, MathF.Max(reach, FanStart), thrown), bearing, random.NextFloat(0.7f, 0.95f)));
        }
    }

    private static void LayoutArc(List<KsBloodDrop> drops, System.Random random, int count, float reach)
    {
        var radius = MathF.Min(random.NextFloat(MinArcRadius, MaxArcRadius), MathF.Max(reach, FanStart));
        var sweep = random.NextFloat((float)MinArcSweep.Theta, (float)MaxArcSweep.Theta);
        // Swung from either side.
        var side = random.NextFloat() < 0.5f ? -1f : 1f;
        var turn = random.NextFloat(-0.25f, 0.25f);

        for (var i = 0; i < count; i++)
        {
            var along = (i + 0.5f + random.NextFloat(-0.5f, 0.5f) * ArcGapJitter) / count;
            Angle bearing = side * (along - 0.5f) * sweep + turn;
            // The blade slings its blood further out as the swing goes on.
            var position = bearing.ToVec() * (radius * (0.85f + 0.3f * along) + random.NextFloat(-0.06f, 0.06f));
            var kind = random.NextFloat() switch
            {
                < 0.5f => KsBloodDropKind.Streak,
                < 0.7f => KsBloodDropKind.Drop,
                _ => KsBloodDropKind.Fine,
            };

            // Its tail lies along the swing, leaning outwards.
            var heading = bearing + side * Angle.FromDegrees(random.NextFloat(60f, 85f));
            drops.Add(new KsBloodDrop(kind, position, heading, random.NextFloat(0.8f, 1f)));
        }
    }

    private static void LayoutBlot(List<KsBloodDrop> drops, System.Random random, float chance)
    {
        if (random.NextFloat() >= chance)
            return;

        drops.Add(new KsBloodDrop(
            random.NextFloat() < 0.6f ? KsBloodDropKind.Blot : KsBloodDropKind.Drop,
            random.NextAngle().ToVec() * random.NextFloat(0f, 0.25f),
            random.NextAngle(),
            random.NextFloat(0.8f, 1f)));

        // And now and then a few specks out of it.
        if (random.NextFloat() < 0.5f)
            drops.Add(new KsBloodDrop(KsBloodDropKind.Fine, random.NextAngle().ToVec() * random.NextFloat(0.3f, 0.6f), random.NextAngle(), random.NextFloat(0.75f, 1f)));
    }
}
