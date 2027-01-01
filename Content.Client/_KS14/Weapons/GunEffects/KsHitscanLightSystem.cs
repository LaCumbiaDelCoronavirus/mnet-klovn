using Content.Shared._KS14.Weapons.GunEffects;
using Content.Shared.Weapons.Ranged.Systems;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.Weapons.GunEffects;

/// <summary>
///     Lights the room along a hitscan beam, from the <see cref="KsHitscanLightsComponent"/> of what was fired.
/// </summary>
public sealed partial class KsHitscanLightSystem : EntitySystem
{
    [Dependency] private KsFlashLightSystem _flashLightSystem = default!;

    /// <summary>
    ///     How far the end lights are kept in from the ends of the beam, in tiles. The end of one that hit a wall is in the
    ///         wall's face, and a light inside a wall does not shine.
    /// </summary>
    private const float EndInset = 0.3f;

    [EventSubscription]
    private void OnHitscan(SharedGunSystem.HitscanEvent args)
    {
        if (args.KsBeam is not { } beam ||
            !ProtoMan.TryIndex(beam.Hitscan, out var hitscanPrototype) ||
            !hitscanPrototype.TryComp<KsHitscanLightsComponent>(out var component, Factory))
            return;

        var from = GetCoordinates(beam.From);
        if (!from.IsValid(EntityManager))
            return;

        var inset = Math.Min(EndInset, beam.Distance / 2f);
        SpawnLight(component.Impact, beam.Distance - inset);
        SpawnLight(component.Muzzle, inset);

        var count = GetBeamLightCount(beam.Distance, component);
        for (var i = 1; i <= count; i++)
        {
            SpawnLight(component.Beam, beam.Distance * i / (count + 1), minor: true);
        }

        void SpawnLight(KsFlashLight? light, float distance, bool minor = false)
        {
            if (light != null)
                _flashLightSystem.SpawnAt(from.Offset(beam.Angle.ToVec() * distance), light, minor);
        }
    }

    /// <summary>
    ///     How many lights go along a beam between the two at its ends.
    /// </summary>
    private static int GetBeamLightCount(float distance, KsHitscanLightsComponent component)
    {
        var spaces = (int)MathF.Ceiling(distance / component.BeamLightSpacing);
        return Math.Clamp(spaces - 1, 0, component.MaxBeamLights);
    }
}
