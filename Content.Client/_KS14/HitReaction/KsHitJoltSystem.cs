using System.Numerics;
using Content.Client._KS14.Sprite;
using Content.Shared.CCVar;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;

namespace Content.Client._KS14.HitReaction;

/// <summary>
///     Knocks a hit sprite away from the blow and lets it settle back, further the more damage it did. Only what is
///         drawn moves. Off with <see cref="CCVars.ReducedMotion"/>.
/// </summary>
public sealed partial class KsHitJoltSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private KsSpriteFrameOffsetSystem _frameOffsetSystem = default!;
    [Dependency] private EntityQuery<StealthComponent> _stealthQuery = default!;

    private const float MinPixels = 1.5f;
    private const float PixelsPerDamage = 0.2f;
    private const float MaxPixels = 7f;

    private static readonly TimeSpan OutDuration = TimeSpan.FromSeconds(0.05);
    private static readonly TimeSpan BackDuration = TimeSpan.FromSeconds(0.17);

    private bool _reducedMotion;

    public override void Initialize()
    {
        base.Initialize();

        UpdatesBefore.Add(typeof(KsSpriteFrameOffsetApplySystem));
        Subs.CVar(_configurationManager, CCVars.ReducedMotion, value => _reducedMotion = value, invokeImmediately: true);
    }

    /// <param name="direction">Which way to knock it, in the world. Needn't be normalised; zero does nothing.</param>
    /// <param name="scale">Multiplies how far <see cref="GetDistance"/> says.</param>
    public void Jolt(EntityUid uid, Vector2 direction, float damage, float scale = 1f)
    {
        if (_reducedMotion
            || direction.LengthSquared() <= 0.0001f
            || !HasComp<SpriteComponent>(uid)
            // It would give away whoever is hidden.
            || _stealthQuery.TryComp(uid, out var stealthComponent) && stealthComponent.Enabled)
            return;

        // One already in progress carries on from where it is, so that quick hits don't snap it back first.
        var joltComponent = EnsureComp<KsHitJoltComponent>(uid);
        joltComponent.Start = joltComponent.Current;
        joltComponent.Peak = direction.Normalized() * GetDistance(damage) * scale;
        joltComponent.Elapsed = TimeSpan.Zero;
    }

    /// <summary>
    ///     How far a hit of <paramref name="damage"/> knocks a sprite, in metres.
    /// </summary>
    public static float GetDistance(float damage)
    {
        return MathF.Min(MinPixels + damage * PixelsPerDamage, MaxPixels) / EyeManager.PixelsPerMeter;
    }

    public override void FrameUpdate(float frameTime)
    {
        var eyeRotation = _eyeManager.CurrentEye.Rotation;

        var enumerator = AllEntityQuery<KsHitJoltComponent, SpriteComponent, TransformComponent>();
        while (enumerator.MoveNext(out var uid, out var joltComponent, out var spriteComponent, out var transformComponent))
        {
            if (joltComponent.LifeStage > ComponentLifeStage.Running)
                continue;

            joltComponent.Elapsed += TimeSpan.FromSeconds(frameTime);
            if (joltComponent.Elapsed >= OutDuration + BackDuration)
            {
                RemCompDeferred(uid, joltComponent);
                continue;
            }

            joltComponent.Current = GetDisplacement(joltComponent);
            var offset = _frameOffsetSystem.GetScreenOffset((uid, spriteComponent, transformComponent),
                eyeRotation.RotateVec(joltComponent.Current),
                eyeRotation);
            _frameOffsetSystem.SetContribution(uid, KsSpriteFrameOffset.HitJolt, offset);
        }
    }

    /// <summary>
    ///     Out fast and slowing, then gently back.
    /// </summary>
    private static Vector2 GetDisplacement(KsHitJoltComponent joltComponent)
    {
        if (joltComponent.Elapsed < OutDuration)
        {
            var left = 1f - (float)(joltComponent.Elapsed / OutDuration);
            return Vector2.Lerp(joltComponent.Start, joltComponent.Peak, 1f - left * left);
        }

        var back = (float)((joltComponent.Elapsed - OutDuration) / BackDuration);
        return Vector2.Lerp(joltComponent.Peak, Vector2.Zero, back * back * (3f - 2f * back));
    }

    [SubscribeLocalEvent]
    private void OnJoltShutdown(Entity<KsHitJoltComponent> entity, ref ComponentShutdown args)
    {
        _frameOffsetSystem.SetContribution(entity.Owner, KsSpriteFrameOffset.HitJolt, Vector2.Zero);
    }
}
