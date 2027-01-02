using System.Numerics;
using Content.Shared._KS14.Particles;
using Content.Shared._KS14.Projectiles;
using Content.Shared.Body.Components;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Shared._KS14.BloodSpray;

/// <summary>
///     The particles of blood: a hit's spray, a gibbing's burst, a lost limb's.
/// </summary>
public sealed partial class BloodSpraySystem
{
    [Dependency] private KsSharedParticlesSystem _particlesSystem = default!;

    private static readonly ProtoId<KsParticlesPrototype> SplatterMistParticles = "KsBloodSplatterMist";
    private static readonly ProtoId<KsParticlesPrototype> BackSpatterMistParticles = "KsBackSpatterMist";
    private static readonly ProtoId<KsParticlesPrototype> ArmorWoundMistParticles = "KsArmorWoundMist";
    private static readonly ProtoId<KsParticlesPrototype> SplatterSpriteParticles = "KsBloodSplatterSprite";
    private static readonly ProtoId<KsParticlesPrototype> GibExplosionParticles = "KsBloodExplosion";
    private static readonly ProtoId<KsParticlesPrototype> GibSplatterParticles = "KsGibSplatter";
    private static readonly ProtoId<KsParticlesPrototype> DismemberExplosionParticles = "KsDismemberBloodExplosion";
    private static readonly ProtoId<KsParticlesPrototype> DismemberSplatterParticles = "KsDismemberGibSplatter";
    private static readonly ProtoId<KsParticlesPrototype> HeavyHitExplosionParticles = "KsHeavyHitBloodExplosion";
    private static readonly ProtoId<KsParticlesPrototype> HeavyHitSplatterParticles = "KsHeavyHitGibSplatter";

    /// <summary>
    ///     The limb throw speed, in metres per second, at which a dismemberment's burst flies at its prototype's own
    ///         speed. Faster throws spray faster, up to <see cref="MaxDismemberSpeedMultiplier"/> times.
    /// </summary>
    public const float DismemberReferenceThrowSpeed = 10f;

    public const float MinDismemberSpeedMultiplier = 0.5f;
    public const float MaxDismemberSpeedMultiplier = 2f;

    /// <summary>
    ///     The damage of a hit whose spray is the prototypes' own size. A hit of twice this sprays twice the mist,
    ///         between <see cref="MinSprayAmount"/> and <see cref="MaxSprayAmount"/> times.
    /// </summary>
    public const float ReferenceSprayDamage = 15f;

    public const float MinSprayAmount = 0.3f;
    public const float MaxSprayAmount = 3f;

    /// <summary>
    ///     A hit of at least this much damage is a heavy one: its mist flies out faster, and the exit wound throws
    ///         a few puffs of blood and bits of gore after it, more the harder the hit. A pistol round is under it.
    /// </summary>
    public const float HeavyHitDamage = 38f;

    /// <summary>
    ///     How much faster a heavy hit's mist flies per damage past <see cref="HeavyHitDamage"/>, up to
    ///         <see cref="MaxHeavySpraySpeed"/>.
    /// </summary>
    public const float HeavySpraySpeedPerDamage = 1f / 40f;

    public const float MaxHeavySpraySpeed = 1.8f;

    /// <summary>
    ///     How much of the back-spatter of a round that stays in comes out of the entry wound of one that goes through.
    /// </summary>
    public const float EntryWoundAmount = 0.4f;

    /// <summary>
    ///     How much bigger than any other hit's the splatter out of a round's exit wound is.
    /// </summary>
    public const float ExitSplatterScale = 1.35f;

    /// <summary>
    ///     A heavy hit's gore burst (<c>KsHeavyHitBloodExplosion</c>, <c>KsHeavyHitGibSplatter</c>), as a share of the
    ///         lost limb's it is made from: this much per damage, between the min and the max. Their own prototypes,
    ///         so a hit that also takes a limb off in the same tick still shows both (predicted effects are told apart
    ///         by prototype, source and tick).
    /// </summary>
    public const float HeavyGorePerDamage = 1f / 300f;

    public const float MinHeavyGoreAmount = 0.1f;
    public const float MaxHeavyGoreAmount = 0.3f;

    /// <summary>
    ///     A hit's blood in the air, for a hit along <paramref name="localDeltaUnit"/>: a round that stays in the victim
    ///         only spatters a little back, one that goes through a little less than that, and out of the far side the
    ///         spray any other hit gives, with a bigger splatter.
    /// </summary>
    private void SpawnHitParticles(EntityUid uid, EntityCoordinates coordinates, Color bloodColor, Vector2 localDeltaUnit, float amount, float damage)
    {
        var outcome = HitOutcome;
        if (outcome != KsRoundOutcome.None)
        {
            var entryAmount = outcome == KsRoundOutcome.Exited ? amount * EntryWoundAmount : amount;
            SpawnBloodParticles(BackSpatterMistParticles, uid, coordinates, bloodColor, Angle.FromWorldVec(-localDeltaUnit), speed: 1f, amount: entryAmount);
        }

        if (outcome != KsRoundOutcome.Embedded)
            SpawnSplatterParticles(uid, coordinates, bloodColor, localDeltaUnit, amount, damage, splatterScale: outcome == KsRoundOutcome.Exited ? ExitSplatterScale : 1f);
    }

    /// <summary>
    ///     A hit's spray of blood, TGMC's bloodsplatter: a puff of mist and a splatter at <paramref name="coordinates"/>,
    ///         both flying out along <paramref name="localDeltaUnit"/>, a direction in the frame of the coordinates'
    ///         parent. Predicted: the client that predicted the hit shows its own at once. <paramref name="amount"/>
    ///         multiplies the mist; the single splatter grows with its square root, and <paramref name="splatterScale"/>. A hit of
    ///         <see cref="HeavyHitDamage"/> or more (<paramref name="damage"/>) sprays faster and throws gore too.
    /// </summary>
    private void SpawnSplatterParticles(EntityUid uid, EntityCoordinates coordinates, Color bloodColor, Vector2 localDeltaUnit, float amount, float damage, float splatterScale)
    {
        // The prototypes spray along their emitter's -y, which FromWorldVec turns onto the direction.
        var localRotation = Angle.FromWorldVec(localDeltaUnit);
        var mistSpeed = damage >= HeavyHitDamage
            ? Math.Min(1f + (damage - HeavyHitDamage) * HeavySpraySpeedPerDamage, MaxHeavySpraySpeed)
            : 1f;
        SpawnBloodParticles(SplatterMistParticles, uid, coordinates, bloodColor, localRotation, speed: mistSpeed, amount: amount);
        SpawnBloodParticles(SplatterSpriteParticles, uid, coordinates, bloodColor, localRotation, speed: 1f, scale: MathF.Sqrt(amount) * splatterScale);

        if (damage < HeavyHitDamage)
            return;

        // A heavy hit punches gore out of the exit wound: a slice of a lost limb's burst, thrown the same way.
        var goreAmount = Math.Clamp(damage * HeavyGorePerDamage, MinHeavyGoreAmount, MaxHeavyGoreAmount);
        SpawnBloodParticles(HeavyHitExplosionParticles, uid, coordinates, bloodColor, localRotation, speed: mistSpeed, amount: goreAmount);
        SpawnBloodParticles(HeavyHitSplatterParticles, uid, coordinates, bloodColor, localRotation, speed: mistSpeed, amount: goreAmount);
    }

    /// <summary>
    ///     A burst of blood and gore, TGMC's gib_particles, at <paramref name="entity"/> in its blood colour, every way
    ///         at once: for a gibbing. Does nothing for something without blood.
    /// </summary>
    public void SpawnGibParticles(Entity<BloodstreamComponent?> entity)
    {
        if (!TryGetBloodColor(entity, out var bloodColor))
            return;

        var coordinates = Transform(entity.Owner).Coordinates;
        SpawnBloodParticles(GibExplosionParticles, entity.Owner, coordinates, bloodColor, localRotation: null, speed: 1f);
        SpawnBloodParticles(GibSplatterParticles, entity.Owner, coordinates, bloodColor, localRotation: null, speed: 1f);
    }

    /// <summary>
    ///     A small puff of blood mist out of the entry wound of a hit <paramref name="entity"/>'s armour mostly stopped,
    ///         back against <paramref name="worldDirection"/>, the way the shot flew: nothing armour soaks comes out of the
    ///         far side.
    /// </summary>
    public void SpawnArmorWoundMist(Entity<BloodstreamComponent?> entity, Vector2 worldDirection)
    {
        if (worldDirection.LengthSquared() <= float.Epsilon || !TryGetBloodColor(entity, out var bloodColor))
            return;

        var transformComponent = Transform(entity.Owner);
        var parentRotation = transformComponent.ParentUid.IsValid() ? _transformSystem.GetWorldRotation(transformComponent.ParentUid) : Angle.Zero;
        var localRotation = Angle.FromWorldVec(-Vector2.Normalize(worldDirection)) - parentRotation;
        // Its own prototype: the hit's own spray may be a back-spatter from this mob this tick, and a predicted effect is
        //      told apart by those three, so the same one would be dropped as a re-prediction of the other.
        SpawnBloodParticles(ArmorWoundMistParticles, entity.Owner, transformComponent.Coordinates, bloodColor, localRotation, speed: 1f, amount: MinSprayAmount);
    }

    /// <summary>
    ///     The gib burst for a lost limb: thrown after the limb, along <paramref name="worldDirection"/>, faster the
    ///         harder it was thrown (<paramref name="throwSpeed"/>, metres per second), within limits.
    /// </summary>
    public void SpawnDismemberParticles(Entity<BloodstreamComponent?> entity, Vector2 worldDirection, float throwSpeed)
    {
        if (worldDirection.LengthSquared() <= float.Epsilon)
        {
            SpawnGibParticles(entity);
            return;
        }

        if (!TryGetBloodColor(entity, out var bloodColor))
            return;

        var transformComponent = Transform(entity.Owner);
        // The emitter goes on the mob's parent (its grid), so the throw is turned into that frame.
        var parentRotation = transformComponent.ParentUid.IsValid() ? _transformSystem.GetWorldRotation(transformComponent.ParentUid) : Angle.Zero;
        var localRotation = Angle.FromWorldVec(Vector2.Normalize(worldDirection)) - parentRotation;
        var speed = Math.Clamp(throwSpeed / DismemberReferenceThrowSpeed, MinDismemberSpeedMultiplier, MaxDismemberSpeedMultiplier);
        SpawnBloodParticles(DismemberExplosionParticles, entity.Owner, transformComponent.Coordinates, bloodColor, localRotation, speed);
        SpawnBloodParticles(DismemberSplatterParticles, entity.Owner, transformComponent.Coordinates, bloodColor, localRotation, speed);
    }

    /// <summary>
    ///     The colour of what is in <paramref name="entity"/>'s veins. Transparent if nothing is left in them.
    /// </summary>
    public bool TryGetBloodColor(Entity<BloodstreamComponent?> entity, out Color bloodColor)
    {
        bloodColor = default;
        if (!Resolve(entity, ref entity.Comp, logMissing: false) ||
            !_solutionContainerSystem.ResolveSolution(entity.Owner, entity.Comp.BloodSolutionName, ref entity.Comp.BloodSolution, out var bloodSolution))
            return false;

        bloodColor = bloodSolution.GetColor(ProtoMan);
        return true;
    }

    /// <summary>
    ///     Spawns a one-shot emitter at <paramref name="coordinates"/>, on the ground rather than on the mob, so it
    ///         stays behind when the mob moves or is deleted, as TGMC's temp_visuals do. <paramref name="localRotation"/>
    ///         aims the prototype's -y in the frame of the coordinates' parent; <paramref name="speed"/> multiplies its
    ///         velocities, <paramref name="amount"/> how many particles spawn and <paramref name="scale"/> the whole
    ///         effect. <paramref name="sourceUid"/> is the mob it is about, which tells a predicted spawn's
    ///         re-predictions apart from a second spawn.
    /// </summary>
    private void SpawnBloodParticles(ProtoId<KsParticlesPrototype> prototype, EntityUid sourceUid, EntityCoordinates coordinates, Color bloodColor, Angle? localRotation, float speed, float amount = 1f, float scale = 1f)
    {
        // A kept copy's hit is run once, so each is a spray of its own: every pellet of a shot hits on the one tick.
        if (_particlesSystem.SpawnPredictedEffect(prototype, coordinates, sourceUid, once: _hit.Kept) is not { } emitterUid)
            return;

        _particlesSystem.SetColor(emitterUid, bloodColor);
        _particlesSystem.SetSpeed(emitterUid, speed);
        _particlesSystem.SetAmount(emitterUid, amount);
        _particlesSystem.SetScale(emitterUid, scale);
        if (localRotation is not { } rotation)
            return;

        // The emitter is square to its grid (the prototypes leave followRotation off). Its parent is that grid, or
        //      the map in space, so a rotation in the parent's frame is already in the emitter's.
        _particlesSystem.SetRotation(emitterUid, rotation);
    }
}
