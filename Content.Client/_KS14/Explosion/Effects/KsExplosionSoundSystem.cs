using Content.Shared._KS14.Explosion.Visuals;
using Content.Shared.Station.Components;
using Robust.Client.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Player;
using Robust.Shared.Random;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     What is heard after an explosion: debris coming down, and the hull settling. The blast itself is the server's to
///         play.
/// </summary>
public sealed partial class KsExplosionSoundSystem : EntitySystem
{
    [Dependency] private IRobustRandom _robustRandom = default!;
    [Dependency] private AudioSystem _audioSystem = default!;
    [Dependency] private EntityQuery<StationMemberComponent> _stationMemberQuery = default!;

    /// <summary>
    ///     How long after the blast the debris comes down, and the hull creaks, in seconds.
    /// </summary>
    private const float DebrisDelay = 0.6f;

    private const float MinCreakDelay = 2f;
    private const float MaxCreakDelay = 4f;

    /// <summary>
    ///     Only the first of several explosions together has these sounds, and only one with a floor under it, which
    ///         <see cref="KsExplosionStageSystem.Start"/> finds out.
    /// </summary>
    public void Start(Entity<KsExplosionEffectComponent> effect)
    {
        if (!effect.Comp.OnGround || effect.Comp.Crowd > 0)
            return;

        if (effect.Comp.Tier >= KsExplosionTier.Normal)
            Schedule(effect, effect.Comp.Visuals.DebrisSound, DebrisDelay);

        if (effect.Comp.Tier >= KsExplosionTier.Large && _stationMemberQuery.HasComp(Transform(effect.Owner).GridUid))
            Schedule(effect, effect.Comp.Visuals.CreakSound, _robustRandom.NextFloat(MinCreakDelay, MaxCreakDelay));
    }

    private static void Schedule(Entity<KsExplosionEffectComponent> effect, SoundSpecifier? sound, float age)
    {
        if (sound == null)
            return;

        effect.Comp.PendingSounds.Add((sound, age));
        effect.Comp.LastUntil(age);
    }

    /// <summary>
    ///     Plays every sound that is due.
    /// </summary>
    public void Advance(Entity<KsExplosionEffectComponent> effect)
    {
        var pendingSounds = effect.Comp.PendingSounds;
        for (var i = pendingSounds.Count - 1; i >= 0; i--)
        {
            var (sound, age) = pendingSounds[i];
            if (age > effect.Comp.Age)
                continue;

            pendingSounds.RemoveAt(i);

            // On the floor rather than the effect, which may be over before the sound is. A replay makes its own.
            _audioSystem.PlayStatic(sound, Filter.Local(), Transform(effect.Owner).Coordinates, recordReplay: false);
        }
    }
}
