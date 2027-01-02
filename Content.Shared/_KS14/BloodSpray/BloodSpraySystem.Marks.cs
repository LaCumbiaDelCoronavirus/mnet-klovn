using System.Numerics;
using Content.Shared._KS14.OverlayStains;
using Content.Shared._KS14.Random.Helpers;
using Content.Shared.Decals;
using Content.Shared.Physics;
using Robust.Shared.Map;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Shared._KS14.BloodSpray;

/// <summary>
///     The marks a hit's blood leaves, on the floor and on the wall that stops it.
/// </summary>
public sealed partial class BloodSpraySystem
{
    [Dependency] private KsSharedBloodMarksSystem _bloodMarksSystem = default!;
    [Dependency] private StainSystem _stainSystem = default!;
    [Dependency] private EntityLookupSystem _lookupSystem = default!;
    [Dependency] private RayCastSystem _rayCastSystem = default!;

    private static readonly QueryFilter StaticQueryFilter = new() { LayerBits = 0L, Flags = QueryFlags.Static, MaskBits = (long)CollisionGroup.Impassable };

    private static readonly ProtoId<DecalPrototype>[] FineDecals = ["KsBloodFine0", "KsBloodFine1", "KsBloodFine2", "KsBloodFine3", "KsBloodFine4", "KsBloodFine5"];
    private static readonly ProtoId<DecalPrototype>[] DropDecals = ["KsBloodDrop0", "KsBloodDrop1", "KsBloodDrop2", "KsBloodDrop3"];
    private static readonly ProtoId<DecalPrototype>[] StreakDecals = ["KsBloodStreak0", "KsBloodStreak1", "KsBloodStreak2", "KsBloodStreak3", "KsBloodStreak4"];
    private static readonly ProtoId<DecalPrototype>[] BlotDecals = ["KsBloodBlot0", "KsBloodBlot1", "KsBloodBlot2", "KsBloodBlot3"];

    private static readonly ResPath DropsRsi = new("/Textures/_KS14/Decals/blood_drops.rsi");

    /// <summary>
    ///     Mostly small, of the same drops as on the floor, and now and then a splatter as wide as the wall.
    /// </summary>
    private static readonly SpriteSpecifier.Rsi[] WallTextures =
    [
        new(DropsRsi, "fine-3"),
        new(DropsRsi, "fine-4"),
        new(DropsRsi, "fine-5"),
        new(DropsRsi, "drop-2"),
        new(DropsRsi, "drop-3"),
        new(DropsRsi, "blot-0"),
        new(DropsRsi, "blot-1"),
        new(DropsRsi, "blot-3"),
        new(new ResPath("/Textures/Fluids/splatter.rsi"), "splatter-1"),
    ];


    /// <summary>
    ///     How far the hardest hit throws blood, in metres.
    /// </summary>
    private const float MaxReach = 1.75f;

    /// <summary>
    ///     As <see cref="MaxReach"/>, for what is thrown back out of the entry wound.
    /// </summary>
    private const float MaxBackSpatterReach = 0.7f;

    /// <summary>
    ///     How fast a hit's <see cref="GetStrength"/> nears 1 with the blood lost to it.
    /// </summary>
    private const float StrengthBloodloss = 7.8f;

    /// <summary>
    ///     A blunt hit of less damage than this leaves no blood; from there, the chance that it does rises to certain
    ///         over <see cref="BlotDamageRange"/> more.
    /// </summary>
    private const float MinBlotDamage = 8f;
    private const float BlotDamageRange = 25f;

    /// <summary>
    ///     Marks the floor with the blood of a hit, and the wall it reaches, if any.
    /// </summary>
    /// <param name="origin">Where the blood comes from, in the frame of its grid, or of the map in space.</param>
    /// <param name="localDirection">A unit vector in that frame, the way the blood flies. Zero if it just falls.</param>
    private void LayMarks(EntityUid targetUid, EntityCoordinates origin, Vector2 localDirection, Color bloodColor, KsBloodPatternShape shape, float strength, int shotOrdinal)
    {
        // The same rolls on the client that predicts the hit and on the server. By the tick, for what both run on the same
        //      one (a predicted swing or hitscan shot). A bullet's hit lands on different ticks on each, and is seeded by
        //      its shot instead (BeginHit), or the stains the shooter saw changed when the server's arrived.
        var predictedRandom = KsSharedRandomExtensions.RandomWithHashCodeCombinedSeed(HitSeed, KsSharedRandomExtensions.GetNetId(targetUid, EntityManager), shotOrdinal);

        // The pellets of a blast make one pattern between them, each after the first adding less to it.
        var share = 1f / (1f + shotOrdinal);
        var reach = strength * (shape == KsBloodPatternShape.BackSpatter ? MaxBackSpatterReach : MaxReach);
        var wallDistance = float.PositiveInfinity;

        // Rolled whether or not a wall is there: the two sides may differ on that, and what is rolled after must not.
        var stainsWall = predictedRandom.NextFloat() < share;
        var stainAlpha = predictedRandom.NextFloat(0.5f, 0.8f);

        if (shape != KsBloodPatternShape.Blot &&
            TryFindWall(origin, localDirection * reach, out var wallCoordinates))
        {
            wallDistance = Vector2.Distance(wallCoordinates.Position, origin.Position);
            if (stainsWall && shape != KsBloodPatternShape.BackSpatter) // too little of it
                StainWalls(targetUid, wallCoordinates, bloodColor.WithAlpha(bloodColor.A * stainAlpha));
        }

        var drops = new List<KsBloodDrop>();
        KsBloodPatterns.Layout(drops, shape, predictedRandom, strength, reach, share);

        var direction = localDirection.ToAngle();
        foreach (var drop in drops)
        {
            var position = drop.Position;
            // What a wall stops falls at its foot, on this side.
            if (position.X > wallDistance)
                position.X = MathF.Max(0f, 2f * wallDistance - position.X);

            _bloodMarksSystem.AddMark(
                predictedRandom.Pick(GetDecals(drop.Kind)),
                origin.Offset(direction.RotateVec(position)),
                bloodColor.WithAlpha(bloodColor.A * drop.Alpha),
                direction + drop.Rotation,
                kept: _hit.Kept);
        }
    }

    private static ProtoId<DecalPrototype>[] GetDecals(KsBloodDropKind kind) => kind switch
    {
        KsBloodDropKind.Fine => FineDecals,
        KsBloodDropKind.Drop => DropDecals,
        KsBloodDropKind.Streak => StreakDecals,
        _ => BlotDecals,
    };

    /// <summary>
    ///     How hard a hit throws blood, from 0 to 1.
    /// </summary>
    private static float GetStrength(KsBloodPatternShape shape, float bloodloss, float damage)
    {
        return shape == KsBloodPatternShape.Blot
            ? Math.Clamp((damage - MinBlotDamage) / BlotDamageRange, 0f, 1f)
            : 1f - MathF.Exp(-bloodloss / StrengthBloodloss);
    }

    private bool TryFindWall(EntityCoordinates origin, Vector2 localTranslation, out EntityCoordinates wallCoordinates)
    {
        // Casting against one broadphase takes and returns positions local to that broadphase.
        RayResult rayResult = new();
        _rayCastSystem.CastRayClosest(origin.EntityId, ref rayResult, origin.Position, localTranslation, StaticQueryFilter);

        wallCoordinates = rayResult.Hit ? origin.WithPosition(rayResult.Results[0].Point) : default;
        return rayResult.Hit;
    }

    /// <summary>
    ///     Stains every wall at <paramref name="coordinates"/>, where the spray of the hit on <paramref name="targetUid"/>
    ///         stopped.
    /// </summary>
    private void StainWalls(EntityUid targetUid, in EntityCoordinates coordinates, Color bloodColor)
    {
        var targetNetId = KsSharedRandomExtensions.GetNetId(targetUid, EntityManager);
        var drying = new KsBloodDrying(_gameTiming.CurTime);
        foreach (var wallUid in _lookupSystem.GetEntitiesInRange(coordinates, 0.1f, LookupFlags.Static))
        {
            // Each wall has rolls of its own: the client and the server need not find the same walls, or in the same order.
            var predictedRandom = KsSharedRandomExtensions.RandomWithHashCodeCombinedSeed(HitSeed, targetNetId, KsSharedRandomExtensions.GetNetId(wallUid, EntityManager));
            var rotationScale = predictedRandom.NextFloat();
            var coefficient = predictedRandom.NextFloat(0.35f, 0.5f);
            var texture = predictedRandom.Pick(WallTextures);

            // Kept apart from the networked stains for a kept copy's hit, as its decals are.
            if (_hit.Kept)
                _stainSystem.PredictKeptStain(wallUid, coordinates, bloodColor, rotationScale, coefficient, texture, drying);
            else
                _stainSystem.ApplyStain(wallUid, coordinates, bloodColor, rotationScale: rotationScale, coefficient: coefficient, texture: texture, drying: drying);
        }
    }
}
