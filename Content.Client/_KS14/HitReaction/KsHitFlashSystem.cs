using Content.Client._KS14.Graphics;
using Content.Shared._KS14.CCVar;
using Content.Shared.Stealth.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;

namespace Content.Client._KS14.HitReaction;

/// <summary>
///     Flashes a hit sprite white for a moment, over the red tint of <c>ColorFlashEffectSystem</c>, which shows as the
///         white fades. Off with <see cref="KsCCVars.HitFlash"/>.
/// </summary>
public sealed partial class KsHitFlashSystem : EntitySystem
{
    private static readonly ProtoId<ShaderPrototype> FlashShader = "KsHitFlash";

    private static readonly TimeSpan HoldDuration = TimeSpan.FromSeconds(0.05);
    private static readonly TimeSpan FadeDuration = TimeSpan.FromSeconds(0.09);

    /// <summary>
    ///     The least time from one flash to the next: an automatic weapon would otherwise strobe whoever it hits, and
    ///         more than about three flashes a second can set off a seizure.
    /// </summary>
    private static readonly TimeSpan MinInterval = TimeSpan.FromSeconds(0.35);

    [Dependency] private IConfigurationManager _configurationManager = default!;
    [Dependency] private SpriteSystem _spriteSystem = default!;
    [Dependency] private EntityQuery<KsHitFlashComponent> _flashQuery = default!;
    [Dependency] private EntityQuery<SpriteComponent> _spriteQuery = default!;
    [Dependency] private EntityQuery<StealthComponent> _stealthQuery = default!;

    private bool _enabled;

    public override void Initialize()
    {
        base.Initialize();

        Subs.CVar(_configurationManager, KsCCVars.HitFlash, value => _enabled = value, invokeImmediately: true);
    }

    public void Flash(EntityUid uid)
    {
        if (!_enabled
            || _flashQuery.HasComp(uid)
            || !_spriteQuery.TryComp(uid, out var spriteComponent)
            // It would give away whoever is hidden.
            || _stealthQuery.TryComp(uid, out var stealthComponent) && stealthComponent.Enabled)
            return;

        var shader = ProtoMan.Index(FlashShader).InstanceUnique();
        shader.SetParameter("strength", 1f);
        AddComp<KsHitFlashComponent>(uid).Shader = shader;

        _spriteSystem.SetPostShader((uid, spriteComponent), new SpriteComponent.PostShaderArgs(KsPostShaderIds.HitFlash, shader)
        {
            Before = KsPostShaderIds.BeforeOutlines,
        });
    }

    public override void FrameUpdate(float frameTime)
    {
        var enumerator = AllEntityQuery<KsHitFlashComponent>();
        while (enumerator.MoveNext(out var uid, out var flashComponent))
        {
            if (flashComponent.LifeStage > ComponentLifeStage.Running)
                continue;

            flashComponent.Elapsed += TimeSpan.FromSeconds(frameTime);

            if (flashComponent.Elapsed >= MinInterval)
                RemCompDeferred(uid, flashComponent);
            else if (flashComponent.Elapsed >= HoldDuration + FadeDuration)
                EndFlash((uid, flashComponent));
            else
                flashComponent.Shader?.SetParameter("strength", GetStrength(flashComponent.Elapsed));
        }
    }

    private static float GetStrength(TimeSpan elapsed)
    {
        return 1f - (float)Math.Clamp((elapsed - HoldDuration) / FadeDuration, 0d, 1d);
    }

    [SubscribeLocalEvent]
    private void OnFlashShutdown(Entity<KsHitFlashComponent> entity, ref ComponentShutdown args)
    {
        EndFlash(entity);
    }

    private void EndFlash(Entity<KsHitFlashComponent> entity)
    {
        if (entity.Comp.Shader == null)
            return;

        if (!TerminatingOrDeleted(entity) && _spriteQuery.TryComp(entity, out var spriteComponent))
            _spriteSystem.RemovePostShader((entity.Owner, spriteComponent), KsPostShaderIds.HitFlash);

        entity.Comp.Shader.Dispose();
        entity.Comp.Shader = null;
    }
}
