using System.Numerics;
using Content.Shared._KS14.Weapons.GunEffects;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Random;
using DrawDepth = Content.Shared.DrawDepth.DrawDepth;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     Finishes a muzzle flash as it appears, from its <see cref="KsMuzzleFlashComponent"/>: no two quite the same size or
///         angle, drawn on the right side of whoever fired, and lighting the room.
/// </summary>
public sealed partial class KsMuzzleFlashSystem : EntitySystem
{
    [Dependency] private IEyeManager _eyeManager = default!;
    [Dependency] private IRobustRandom _robustRandom = default!;
    [Dependency] private KsFlashLightSystem _flashLightSystem = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private SharedTransformSystem _transformSystem = default!;
    [Dependency] private EntityQuery<KsMuzzleFlashComponent> _muzzleFlashQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;

    /// <summary>
    ///     Where the light is from the flash, which is half a tile in front of the gun: back towards the shooter, so that
    ///         firing right up against a wall does not put the light inside it, where it would not shine.
    /// </summary>
    private static readonly Vector2 LightOffset = new(-0.25f, 0f);

    /// <param name="flashUid">The flash, a client-side effect already placed and turned to face along the shot.</param>
    /// <param name="worldAngle">Which way the shot went.</param>
    public void Apply(EntityUid flashUid, Angle worldAngle)
    {
        if (!_muzzleFlashQuery.TryComp(flashUid, out var component))
            return;

        _transformSystem.SetWorldRotationNoLerp(flashUid, worldAngle + component.AngleVariation * _robustRandom.NextDouble(-1, 1));

        if (_spriteQuery.TryComp(flashUid, out var spriteComponent))
        {
            var size = 1f + component.SizeVariation * _robustRandom.NextFloat(-1f, 1f);
            _spriteSystem.SetScale((flashUid, spriteComponent), spriteComponent.Scale * size);
            _spriteSystem.SetDrawDepth((flashUid, spriteComponent), (int)GetDrawDepth(worldAngle + _eyeManager.CurrentEye.Rotation));
        }

        if (component.Light is { } light)
            _flashLightSystem.AddTo(flashUid, light, LightOffset);
    }

    /// <summary>
    ///     A flash goes over mobs, or the shooter's own body and whoever stands right in front of them hide it. Someone firing
    ///         up the screen has their back to it, with the gun on the far side of them, so there it goes under.
    /// </summary>
    /// <param name="screenAngle">Which way the shot goes on the screen.</param>
    public static DrawDepth GetDrawDepth(Angle screenAngle)
    {
        return screenAngle.ToVec().ToWorldAngle().GetCardinalDir() == Direction.North
            ? DrawDepth.BelowMobs
            : DrawDepth.OverMobs;
    }
}
