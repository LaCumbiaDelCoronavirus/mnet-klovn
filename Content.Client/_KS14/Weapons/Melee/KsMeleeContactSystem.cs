using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._KS14.HitReaction;
using Content.Shared._KS14.Particles;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Client._KS14.Weapons.Melee;

/// <summary>
///     Ties a melee swing to the hit it landed: remembers the hit until the swing is drawn, and draws an impact on
///         everything it struck.
/// </summary>
public sealed partial class KsMeleeContactSystem : EntitySystem
{
    private static readonly EntProtoId BurstEffect = "KsMeleeImpactBurst";
    private static readonly EntProtoId StreakEffect = "KsMeleeImpactStreak";

    /// <summary>
    ///     Thrown on past whatever a wide swing hit, along with the impact.
    /// </summary>
    private static readonly ProtoId<KsParticlesPrototype> HeavySparks = "KsMeleeHeavySparks";

    /// <summary>
    ///     How old a hit may be for a swing to be its.
    /// </summary>
    private static readonly TimeSpan MaxAge = TimeSpan.FromSeconds(0.1);

    /// <summary>
    ///     How far in front of its target's middle an impact is drawn, towards the attacker, in metres.
    /// </summary>
    private const float ImpactDistance = 0.2f;

    private const float LightImpactScale = 0.8f;
    private const float HeavyImpactScale = 1.9f;

    /// <summary>
    ///     Which way the streak is drawn in its texture.
    /// </summary>
    private static readonly Angle StreakTextureAngle = Angle.FromDegrees(45);

    /// <summary>
    ///     How far off square to the blow a slash's streak may be, either way.
    /// </summary>
    private static readonly Angle MaxSlashTilt = Angle.FromDegrees(35);

    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private KsSharedParticlesSystem _particlesSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<KsMeleeContactComponent> _contactQuery = default!;
    [Dependency] private EntityQuery<StealthComponent> _stealthQuery = default!;

    public void Record(KsMeleeHit hit)
    {
        var contactComponent = EnsureComp<KsMeleeContactComponent>(hit.Attacker);
        contactComponent.Hit = hit;
        contactComponent.Time = _gameTiming.RealTime;
    }

    /// <summary>
    ///     Takes the hit landed by the swing <paramref name="attackerUid"/> is now drawn making, if it landed one.
    /// </summary>
    public bool TryTake(EntityUid attackerUid, [NotNullWhen(true)] out KsMeleeHit? hit)
    {
        hit = null;
        if (!_contactQuery.TryComp(attackerUid, out var contactComponent))
            return false;

        if (_gameTiming.RealTime - contactComponent.Time <= MaxAge)
            hit = contactComponent.Hit;

        RemComp(attackerUid, contactComponent);
        return hit != null;
    }

    public void SpawnImpacts(KsMeleeHit hit)
    {
        var attackerCoordinates = _transformSystem.GetMapCoordinates(hit.Attacker);
        foreach (var targetUid in hit.Targets)
        {
            if (TerminatingOrDeleted(targetUid) ||
                // It would give away whoever is hidden.
                _stealthQuery.TryComp(targetUid, out var stealthComponent) && stealthComponent.Enabled)
                continue;

            var targetCoordinates = _transformSystem.GetMapCoordinates(targetUid);
            if (targetCoordinates.MapId != MapId.Nullspace && targetCoordinates.MapId == attackerCoordinates.MapId)
                SpawnImpact(hit, targetCoordinates, targetCoordinates.Position - attackerCoordinates.Position);
        }
    }

    private void SpawnImpact(KsMeleeHit hit, MapCoordinates coordinates, Vector2 blow)
    {
        var direction = blow.LengthSquared() > 0.0001f ? blow.Normalized() : Vector2.Zero;
        var impactCoordinates = coordinates.Offset(-direction * ImpactDistance);
        var effectUid = Spawn(hit.Impact == KsMeleeImpact.Blunt ? BurstEffect : StreakEffect, impactCoordinates);

        _transformSystem.SetWorldRotationNoLerp(effectUid, GetImpactRotation(hit.Impact, direction.ToAngle()));
        _spriteSystem.SetScale(effectUid, new Vector2(hit.Heavy ? HeavyImpactScale : LightImpactScale));

        // Once: a swing is drawn once, whatever tick it is on.
        if (hit.Heavy && _particlesSystem.SpawnLocal(HeavySparks, _transformSystem.ToCoordinates(impactCoordinates), once: true) is { } sparksUid)
            _particlesSystem.AimAlong(sparksUid, direction);
    }

    /// <summary>
    ///     A stab's streak runs along the blow, a slash's across it, and a burst is turned at random.
    /// </summary>
    private Angle GetImpactRotation(KsMeleeImpact impact, Angle blow)
    {
        return impact switch
        {
            KsMeleeImpact.Pierce => blow - StreakTextureAngle,
            KsMeleeImpact.Slash => blow + Angle.FromDegrees(90) + MaxSlashTilt * _random.NextFloat(-1f, 1f) - StreakTextureAngle,
            _ => _random.NextAngle(),
        };
    }
}
