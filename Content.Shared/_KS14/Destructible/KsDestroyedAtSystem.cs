using Content.Shared._KS14.Prototypes;
using Content.Shared.Destructible;
using Content.Shared.Destructible.Thresholds.Behaviors;
using Content.Shared.Destructible.Thresholds.Triggers;
using Content.Shared.FixedPoint;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;

namespace Content.Shared._KS14.Destructible;

/// <summary>
///     How much damage destroys something, answered alike by both sides. A client has a thing's damage thresholds but not
///         what they do (<see cref="Content.Shared.Destructible.Thresholds.DamageThreshold.Behaviors"/> is read by the
///         server alone), so <see cref="SharedDestructibleSystem.DestroyedAt"/> tells it that nothing is ever destroyed.
///         Here it reads that from the prototype's YAML instead.
/// </summary>
public sealed partial class KsDestroyedAtSystem : EntitySystem
{
    private const string DestructibleName = "Destructible";
    private const string DoActsTag = "!type:" + nameof(DoActsBehavior);

    [Dependency] private INetManager _netManager = default!;
    [Dependency] private ISerializationManager _serializationManager = default!;
    [Dependency] private SharedDestructibleSystem _destructibleSystem = default!;

    /// <summary>
    ///     A client's answers so far, for each entity prototype.
    /// </summary>
    private readonly Dictionary<string, FixedPoint2> _byPrototype = new();

    /// <returns><see cref="FixedPoint2.MaxValue"/> if no amount does.</returns>
    public FixedPoint2 GetDestroyedAt(EntityUid uid)
    {
        if (_netManager.IsServer)
            return _destructibleSystem.DestroyedAt(uid);

        return MetaData(uid).EntityPrototype is { } prototype ? GetPrototypeDestroyedAt(prototype) : FixedPoint2.MaxValue;
    }

    /// <summary>
    ///     What <see cref="GetDestroyedAt"/> says on a client of anything of <paramref name="prototype"/>.
    /// </summary>
    public FixedPoint2 GetPrototypeDestroyedAt(EntityPrototype prototype)
    {
        if (_byPrototype.TryGetValue(prototype.ID, out var destroyedAt))
            return destroyedAt;

        return _byPrototype[prototype.ID] = ReadDestroyedAt(prototype);
    }

    private FixedPoint2 ReadDestroyedAt(EntityPrototype prototype)
    {
        var destroyedAt = FixedPoint2.MaxValue;
        if (!prototype.TryComp<DestructibleComponent>(out var destructibleComponent, Factory) ||
            !ProtoMan.KsTryGetRawComponent(prototype.ID, DestructibleName, out var componentMapping) ||
            !componentMapping.TryGet<SequenceDataNode>("thresholds", out var thresholdNodes))
            return destroyedAt;

        // The same thresholds, in the same order: what sets one off is read already, and what it does is in its node.
        for (var i = 0; i < Math.Min(thresholdNodes.Count, destructibleComponent.Thresholds.Count); i++)
        {
            if (destructibleComponent.Thresholds[i].Trigger is DamageTrigger trigger &&
                thresholdNodes[i] is MappingDataNode thresholdMapping &&
                Destroys(thresholdMapping))
                destroyedAt = FixedPoint2.Min(destroyedAt, trigger.Damage);
        }

        return destroyedAt;
    }

    private bool Destroys(MappingDataNode thresholdMapping)
    {
        if (!thresholdMapping.TryGet<SequenceDataNode>("behaviors", out var behaviorNodes))
            return false;

        foreach (var behaviorNode in behaviorNodes)
        {
            if (behaviorNode.Tag == DoActsTag &&
                _serializationManager.Read<DoActsBehavior>(behaviorNode, notNullableOverride: true).HasAct(ThresholdActs.Destruction | ThresholdActs.Breakage))
                return true;
        }

        return false;
    }

    [SubscribeLocalEvent]
    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EntityPrototype>())
            _byPrototype.Clear();
    }
}
