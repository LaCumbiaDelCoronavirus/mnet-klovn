using System.Numerics;
using Content.Shared.Camera;
using Content.Shared.CCVar;
using Robust.Client.Player;
using Robust.Shared.Configuration;

namespace Content.Client._KS14.Camera;

/// <summary>
///     Shakes the local player's camera: a rumble that several blasts add to, up to a limit, and that dies away by
///         itself. For one push in a direction, use <see cref="SharedCameraRecoilSystem.KickCamera"/>.
/// </summary>
/// <remarks>
///     <c>ContentEyeSystem</c> raises <see cref="GetEyeOffsetEvent"/> every frame, so the eye follows with nothing else
///         to call.
/// </remarks>
public sealed partial class KsScreenShakeSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private IPlayerManager _playerManager = default!;

    /// <summary>
    ///     How far the camera is thrown on each axis at full trauma, in tiles.
    /// </summary>
    public const float MaxOffset = 0.25f;

    /// <summary>
    ///     How much trauma drains in a second.
    /// </summary>
    public const float TraumaDrain = 1.1f;

    /// <summary>
    ///     How many times a second the camera is thrown somewhere else.
    /// </summary>
    private const float Frequency = 18f;

    private const float ReducedMotionScale = 0.5f;

    private float _intensity;
    private bool _reducedMotion;

    private float Scale => _intensity * (_reducedMotion ? ReducedMotionScale : 1f);

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, CCVars.ScreenShakeIntensity, value => _intensity = value, true);
        Subs.CVar(_configurationManager, CCVars.ReducedMotion, value => _reducedMotion = value, true);
    }

    /// <summary>
    ///     Shakes the local player's camera by <paramref name="amount"/> more, 1 being as hard as it ever shakes.
    /// </summary>
    public void AddTrauma(float amount)
    {
        if (amount <= 0f || Scale <= 0f || _playerManager.LocalEntity is not { } playerUid)
            return;

        var component = EnsureComp<KsScreenShakeComponent>(playerUid);
        component.Trauma = MathF.Min(1f, component.Trauma + amount);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        var query = AllEntityQuery<KsScreenShakeComponent>();
        while (query.MoveNext(out var uid, out var component))
        {
            component.Age += frameTime;
            component.Trauma = MathF.Max(0f, component.Trauma - TraumaDrain * frameTime);
            if (component.Trauma <= 0f)
                RemCompDeferred(uid, component);
        }
    }

    [SubscribeLocalEvent]
    private void OnGetEyeOffset(Entity<KsScreenShakeComponent> entity, ref GetEyeOffsetEvent args)
    {
        args.Offset += GetOffset(entity.Comp.Trauma, entity.Comp.Age) * Scale;
    }

    private static Vector2 GetOffset(float trauma, float age)
    {
        var position = age * Frequency;
        return new Vector2(GetNoise(position, axis: 0), GetNoise(position, axis: 1)) * (MaxOffset * trauma * trauma);
    }

    /// <summary>
    ///     Smooth noise from -1 to 1: a fixed random value at every whole <paramref name="position"/>, eased between.
    /// </summary>
    private static float GetNoise(float position, int axis)
    {
        var step = (int)MathF.Floor(position);
        var between = position - step;
        between = between * between * (3f - 2f * between);
        return MathHelper.Lerp(GetNoiseValue(step, axis), GetNoiseValue(step + 1, axis), between);
    }

    private static float GetNoiseValue(int step, int axis)
    {
        unchecked
        {
            var hash = (uint)(step * 2 + axis) * 2654435761u;
            hash ^= hash >> 15;
            hash *= 2246822519u;
            hash ^= hash >> 13;
            return hash / (float)uint.MaxValue * 2f - 1f;
        }
    }
}
