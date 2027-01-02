#nullable enable
using System;
using System.Collections.Generic;
using System.Numerics;
using Content.Client._KS14.HitReaction;
using Content.Client._KS14.Weapons.Melee;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._KS14.CCVar;
using Content.Shared._KS14.HitReaction;
using Content.Shared._KS14.Particles;
using Content.Shared._KS14.Weapons.Melee;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using Content.Shared.CombatMode;
using Content.Shared.Effects;
using Content.Shared.Stealth.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._KS14.HitReaction;

/// <summary>
///     Whoever is hit jolts and flashes on clients, and a melee hit of a weapon with
///         <see cref="KsMeleeHitEffectsComponent"/> is also felt by both sides' cameras and seen where it lands, each once: the attacker from their own prediction, everyone else from the server.
/// </summary>
[TestOf(typeof(KsHitReactionSystem))]
public sealed class KsHitReactionTest : InteractionTest
{
    protected override string PlayerPrototype => "MobHuman";

    private const string Mob = "MobHuman";
    private const string BluntWeapon = "KsTestHitBluntWeapon";
    private const string OrdinaryWeapon = "KsTestHitOrdinaryWeapon";
    private const string SlashWeapon = "KsTestHitSlashWeapon";
    private const string Wall = "KsTestHitWall";

    private static readonly ProtoId<KsParticlesPrototype> HeavySparks = "KsMeleeHeavySparks";

    // The client-only effects the weapons above should leave behind, and the arc their light swing draws.
    private const string BurstEffect = "KsMeleeImpactBurst";
    private const string StreakEffect = "KsMeleeImpactStreak";
    private const string SwingArc = "WeaponArcThrust";

    // The animation keys of MeleeWeaponSystem.
    private const string ThrustKey = "melee-thrust";
    private const string FadeKey = "melee-fade";

    [TestPrototypes]
    private const string Prototypes = @$"
- type: entity
  id: {BluntWeapon}
  components:
  - type: Item
  - type: MeleeWeapon
    damage:
      types:
        Blunt: 5
  - type: KsMeleeHitEffects

- type: entity
  id: {OrdinaryWeapon}
  components:
  - type: Item
  - type: MeleeWeapon
    damage:
      types:
        Blunt: 5

- type: entity
  id: {SlashWeapon}
  components:
  - type: Item
  - type: MeleeWeapon
    damage:
      types:
        Slash: 5
  - type: KsMeleeHitEffects

- type: entity
  id: {Wall}
  components:
  - type: Sprite
  - type: KsImpactSurface
    material: Default
";

    [Test]
    public async Task HitJoltsAwayFromTheBlowFurtherTheMoreItDid()
    {
        await SpawnTarget(Mob);
        var direction = new Vector2(0f, 1f);

        var weak = await JoltPeak(direction, 1f);
        var strong = await JoltPeak(direction, 15f);

        Assert.Multiple(() =>
        {
            Assert.That(Vector2.Dot(weak.Normalized(), direction), Is.EqualTo(1f).Within(0.01f), "the jolt should go the way the blow did");
            Assert.That(strong.Length(), Is.GreaterThan(weak.Length()), "more damage should knock further");
        });

        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.ReducedMotion, true));
        Assert.That(await JoltPeak(direction, 15f), Is.EqualTo(Vector2.Zero), "reduced motion should stop the jolt");
    }

    [Test]
    public async Task FlashIsLimitedInRateAndCanBeTurnedOff()
    {
        await SpawnTarget(Mob);
        var targetUid = CTarget!.Value;

        await Client.WaitPost(() => Client.CfgMan.SetCVar(KsCCVars.HitFlash, false));
        await PlayClientHit(targetUid);
        Assert.That(CEntMan.HasComponent<KsHitFlashComponent>(targetUid), Is.False, "no flash with the cvar off");

        await Client.WaitPost(() => Client.CfgMan.SetCVar(KsCCVars.HitFlash, true));
        await RunSeconds(1f);
        await PlayClientHit(targetUid);
        Assert.That(CEntMan.TryGetComponent<KsHitFlashComponent>(targetUid, out var flashComponent), Is.True, "a hit should flash");
        Assert.That(flashComponent!.Shader, Is.Not.Null);

        for (var tick = 0; tick < 60 && flashComponent.Shader != null; tick++)
        {
            await RunTicks(1);
        }

        Assert.That(flashComponent.Shader, Is.Null, "the flash should end");
        await RunTicks(2); // a component the flash is done with is gone by now
        await PlayClientHit(targetUid);
        Assert.That(CEntMan.GetComponent<KsHitFlashComponent>(targetUid).Shader, Is.Null,
            "a hit right after a flash should not flash again");

        await RunSeconds(1f);
        await PlayClientHit(targetUid);
        Assert.That(CEntMan.TryGetComponent(targetUid, out flashComponent) && flashComponent.Shader != null, Is.True,
            "a later hit should flash again");

        await RunSeconds(1f);
        await Client.WaitPost(() => CEntMan.EnsureComponent<StealthComponent>(targetUid));
        await PlayClientHit(targetUid);
        Assert.That(CEntMan.HasComponent<KsHitFlashComponent>(targetUid), Is.False, "a hidden target should not flash");
    }

    /// <summary>
    ///     A hit tints a mob part of the way to the flash's colour, and however fast the hits come the sprite gets its own
    ///         colour back. A wall is not tinted.
    /// </summary>
    [Test]
    public async Task HitTintsMobsPartlyAndWallsNot()
    {
        await SpawnTarget(Mob);
        var mobUid = CTarget!.Value;
        var original = CEntMan.GetComponent<SpriteComponent>(mobUid).Color;
        var greenest = 1f;

        for (var hit = 0; hit < 3; hit++)
        {
            await Tint(mobUid);
            await RunClientTicks(2, () => greenest = MathF.Min(greenest, CEntMan.GetComponent<SpriteComponent>(mobUid).Color.G));
        }

        Assert.That(greenest, Is.InRange(0.2f, 0.9f), "a hit should tint a mob, but not make it solid red");
        await RunSeconds(1f);
        Assert.That(CEntMan.GetComponent<SpriteComponent>(mobUid).Color, Is.EqualTo(original), "the tint should clear");

        await SpawnTarget(Wall);
        var wallUid = CTarget!.Value;
        await Tint(wallUid);
        Assert.That(CEntMan.HasComponent<ColorFlashEffectComponent>(wallUid), Is.False, "a wall should not be tinted");
    }

    /// <summary>
    ///     A wide swing knocks its target further than a light attack of the same damage, and throws sparks.
    /// </summary>
    [Test]
    public async Task HeavyHitShowsMoreThanALightOne()
    {
        await SpawnTarget(Mob);

        var light = await ShowMelee(heavy: false);
        var heavy = await ShowMelee(heavy: true);

        Assert.Multiple(() =>
        {
            Assert.That(heavy.Jolt, Is.GreaterThan(light.Jolt), "a heavy hit should knock further");
            Assert.That(light.Sparks, Is.Zero, "a light hit should throw no sparks");
            Assert.That(heavy.Sparks, Is.EqualTo(1), "a heavy hit should throw one burst of sparks");
        });
    }

    [Test]
    public async Task HiddenTargetIsNeitherJoltedNorMarkedByABlow()
    {
        await SpawnTarget(Mob);
        var impacts = new HashSet<EntityUid>();
        var jolted = false;
        var sparks = 0;

        await Client.WaitPost(() =>
        {
            CEntMan.EnsureComponent<StealthComponent>(CTarget!.Value);

            var hit = new KsMeleeHit(CPlayer, [CTarget!.Value], 10f, true, KsMeleeImpact.Blunt, Effects: true);
            CEntMan.System<KsHitReactionSystem>().PlayMeleeHit(hit);
            CEntMan.System<KsMeleeContactSystem>().SpawnImpacts(hit);

            jolted = CEntMan.HasComponent<KsHitJoltComponent>(CTarget!.Value);
            Collect(BurstEffect, impacts);
            var query = CEntMan.AllEntityQueryEnumerator<KsParticlesComponent>();
            while (query.MoveNext(out var particlesComponent))
            {
                if (particlesComponent.Prototype == HeavySparks)
                    sparks++;
            }
        });

        Assert.Multiple(() =>
        {
            Assert.That(jolted, Is.False, "a hidden target should not jolt");
            Assert.That(impacts, Is.Empty, "a hidden target should get no impact");
            Assert.That(sparks, Is.Zero, "a hidden target should throw no sparks");
        });
    }

    [Test]
    public async Task ServerSentHitJoltsItsTarget()
    {
        await SpawnTarget(Mob);
        var jolted = false;

        await Server.WaitPost(() => SEntMan.System<Content.Server._KS14.HitReaction.KsHitReactionSystem>()
            .SendHit(STarget!.Value, Vector2.UnitY, 10f));
        await RunClientTicks(10, () => jolted |= CEntMan.HasComponent<KsHitJoltComponent>(CTarget!.Value));

        Assert.That(jolted, Is.True);
    }

    [TestCase(BluntWeapon, BurstEffect)]
    [TestCase(SlashWeapon, StreakEffect)]
    public async Task AttackerSeesTheirHitOnce(string weaponId, string effectId)
    {
        await SpawnTarget(Mob);
        var weaponNetEntity = await PlaceInHands(weaponId);
        await SetCombatMode(true);
        await RunSeconds(2f); // any attack cooldown

        var impacts = new HashSet<EntityUid>();
        var arcs = new HashSet<EntityUid>();
        var thrust = false;
        var faded = false;
        var jolts = 0;
        TimeSpan? lastElapsed = null;
        var kick = Vector2.Zero;

        await Attack(Target, weaponNetEntity);
        await RunClientTicks(30, () =>
        {
            Collect(effectId, impacts);
            Collect(SwingArc, arcs);

            thrust |= IsAnimating(arcs, ThrustKey);
            faded |= IsAnimating(arcs, FadeKey);

            // A jolt starting, or starting over.
            TimeSpan? elapsed = CEntMan.TryGetComponent<KsHitJoltComponent>(CTarget!.Value, out var joltComponent)
                ? joltComponent.Elapsed
                : null;
            if (elapsed != null && (lastElapsed == null || elapsed < lastElapsed))
                jolts++;
            lastElapsed = elapsed;

            kick = Longer(kick, CEntMan.GetComponent<CameraRecoilComponent>(CPlayer).CurrentKick);
        });

        var towardsTarget = WorldPosition(STarget!.Value) - WorldPosition(SPlayer);
        Assert.Multiple(() =>
        {
            Assert.That(jolts, Is.EqualTo(1), "the hit should be shown once: predicted, with no echo from the server");
            Assert.That(impacts, Has.Count.EqualTo(1), "one impact on the one target");
            // A swing that stops in what it hit fades within its own animation, not with the fade of a miss.
            Assert.That(thrust, Is.True, "the swing should be drawn");
            Assert.That(faded, Is.False, "the swing should stop in what it hit");
            Assert.That(Vector2.Dot(kick, towardsTarget), Is.GreaterThan(0f), "the attacker's camera should kick into the blow");
        });
    }

    /// <summary>
    ///     A weapon that doesn't ask for them has none of the effects above: its target is only tinted, as red as can be.
    /// </summary>
    [Test]
    public async Task OrdinaryWeaponOnlyTints()
    {
        await SpawnTarget(Mob);
        var weaponNetEntity = await PlaceInHands(OrdinaryWeapon);
        await SetCombatMode(true);
        await RunSeconds(2f);

        var impacts = new HashSet<EntityUid>();
        var arcs = new HashSet<EntityUid>();
        var faded = false;
        var jolted = false;
        var flashed = false;
        var greenest = 1f;
        var kick = Vector2.Zero;

        await Attack(Target, weaponNetEntity);
        await RunClientTicks(30, () =>
        {
            Collect(BurstEffect, impacts);
            Collect(SwingArc, arcs);
            faded |= IsAnimating(arcs, FadeKey);
            jolted |= CEntMan.HasComponent<KsHitJoltComponent>(CTarget!.Value);
            flashed |= CEntMan.HasComponent<KsHitFlashComponent>(CTarget!.Value);
            greenest = MathF.Min(greenest, CEntMan.GetComponent<SpriteComponent>(CTarget!.Value).Color.G);
            kick = Longer(kick, CEntMan.GetComponent<CameraRecoilComponent>(CPlayer).CurrentKick);
        });

        Assert.Multiple(() =>
        {
            Assert.That(greenest, Is.LessThan(0.2f), "the hit should tint its target solid red");
            Assert.That(impacts, Is.Empty, "no impact");
            Assert.That(jolted, Is.False, "no jolt");
            Assert.That(flashed, Is.False, "no flash");
            Assert.That(kick, Is.EqualTo(Vector2.Zero), "no camera kick");
            Assert.That(faded, Is.True, "the swing should go through, and fade as a miss does");
        });
    }

    [Test]
    public async Task MissHasNoImpact()
    {
        var weaponNetEntity = await PlaceInHands(BluntWeapon);
        await SetCombatMode(true);
        await RunSeconds(2f);

        var impacts = new HashSet<EntityUid>();
        var arcs = new HashSet<EntityUid>();
        var faded = false;
        var kick = Vector2.Zero;

        await Attack(null, weaponNetEntity);
        await RunClientTicks(30, () =>
        {
            Collect(BurstEffect, impacts);
            Collect(SwingArc, arcs);
            faded |= IsAnimating(arcs, FadeKey);
            kick = Longer(kick, CEntMan.GetComponent<CameraRecoilComponent>(CPlayer).CurrentKick);
        });

        Assert.Multiple(() =>
        {
            Assert.That(arcs, Is.Not.Empty, "the miss should still draw its swing");
            Assert.That(faded, Is.True, "a miss should fade out");
            Assert.That(impacts, Is.Empty);
            Assert.That(kick, Is.EqualTo(Vector2.Zero));
        });
    }

    [TestCase(1f)]
    [TestCase(0f)]
    public async Task VictimIsShownTheHitTheServerSends(float shakeIntensity)
    {
        await Client.WaitPost(() => Client.CfgMan.SetCVar(CCVars.ScreenShakeIntensity, shakeIntensity));
        await SpawnTarget(Mob);
        await RunSeconds(2f);

        var jolted = false;
        var kick = Vector2.Zero;

        await Server.WaitPost(() =>
        {
            var attackerUid = STarget!.Value;
            SEntMan.EnsureComponent<KsMeleeHitEffectsComponent>(attackerUid);
            SEntMan.System<SharedCombatModeSystem>().SetInCombatMode(attackerUid, true);
            var weaponComponent = SEntMan.GetComponent<MeleeWeaponComponent>(attackerUid);
            Assert.That(SEntMan.System<SharedMeleeWeaponSystem>().AttemptLightAttack(attackerUid, attackerUid, weaponComponent, SPlayer), Is.True);
        });
        await RunClientTicks(30, () =>
        {
            jolted |= CEntMan.HasComponent<KsHitJoltComponent>(CPlayer);
            kick = Longer(kick, CEntMan.GetComponent<CameraRecoilComponent>(CPlayer).CurrentKick);
        });

        var awayFromAttacker = WorldPosition(SPlayer) - WorldPosition(STarget!.Value);
        Assert.Multiple(() =>
        {
            Assert.That(jolted, Is.True, "the victim should jolt");
            if (shakeIntensity > 0f)
                Assert.That(Vector2.Dot(kick, awayFromAttacker), Is.GreaterThan(0f), "the victim's camera should kick away");
            else
                Assert.That(kick, Is.EqualTo(Vector2.Zero), "no kick with screen shake off");
        });
    }

    private async Task Attack(NetEntity? target, NetEntity weapon)
    {
        await Client.WaitPost(() => CEntMan.RaisePredictiveEvent(new LightAttackEvent(target, weapon, TargetCoords)));
    }

    private async Task Tint(EntityUid uid)
    {
        await Client.WaitPost(() => CEntMan.System<SharedColorFlashEffectSystem>().RaiseEffect(Color.Red, [uid], Filter.Local()));
    }

    private async Task<(float Jolt, int Sparks)> ShowMelee(bool heavy)
    {
        await RunSeconds(1f); // anything left of the last one

        var jolt = 0f;
        var sparks = 0;
        await Client.WaitPost(() =>
        {
            var hit = new KsMeleeHit(CPlayer, [CTarget!.Value], 10f, heavy, KsMeleeImpact.Blunt, Effects: true);
            CEntMan.System<KsHitReactionSystem>().PlayMeleeHit(hit);
            CEntMan.System<KsMeleeContactSystem>().SpawnImpacts(hit);

            var peak = CEntMan.GetComponent<KsHitJoltComponent>(CTarget!.Value).Peak;
            jolt = peak.Length();
            var query = CEntMan.AllEntityQueryEnumerator<KsParticlesComponent>();
            while (query.MoveNext(out var particlesComponent))
            {
                if (particlesComponent.Prototype == HeavySparks)
                    sparks++;
            }
        });

        return (jolt, sparks);
    }

    private async Task PlayClientHit(EntityUid targetUid)
    {
        await Client.WaitPost(() => CEntMan.System<KsHitReactionSystem>().PlayHit(targetUid, Vector2.UnitY, 5f));
    }

    /// <summary>
    ///     How far a fresh hit knocks the target, or zero if it does not jolt.
    /// </summary>
    private async Task<Vector2> JoltPeak(Vector2 direction, float damage)
    {
        await RunSeconds(1f); // any jolt before this one is over

        var peak = Vector2.Zero;
        await Client.WaitPost(() =>
        {
            CEntMan.System<KsHitReactionSystem>().PlayHit(CTarget!.Value, direction, damage);
            if (CEntMan.TryGetComponent<KsHitJoltComponent>(CTarget!.Value, out var joltComponent))
                peak = joltComponent.Peak;
        });

        return peak;
    }

    private async Task RunClientTicks(int ticks, Action sample)
    {
        for (var tick = 0; tick < ticks; tick++)
        {
            await RunTicks(1);
            await Client.WaitPost(sample);
        }
    }

    private void Collect(string prototypeId, HashSet<EntityUid> found)
    {
        var query = CEntMan.AllEntityQueryEnumerator<MetaDataComponent>();
        while (query.MoveNext(out var uid, out var metaDataComponent))
        {
            if (metaDataComponent.EntityPrototype?.ID == prototypeId)
                found.Add(uid);
        }
    }

    private bool IsAnimating(HashSet<EntityUid> uids, string key)
    {
        var animationSystem = CEntMan.System<AnimationPlayerSystem>();
        foreach (var uid in uids)
        {
            if (CEntMan.EntityExists(uid) && animationSystem.HasRunningAnimation(uid, key))
                return true;
        }

        return false;
    }

    private Vector2 WorldPosition(EntityUid serverUid)
    {
        return SEntMan.System<SharedTransformSystem>().GetWorldPosition(serverUid);
    }

    private static Vector2 Longer(Vector2 first, Vector2 second)
    {
        return second.LengthSquared() > first.LengthSquared() ? second : first;
    }
}
