using Content.Shared.Body.Components;

namespace Content.Shared._KS14.BloodSpray;

/// <summary>
///     Broadcast when how badly <paramref name="Entity"/> bleeds (<see cref="BloodstreamComponent.BleedAmount"/>) has
///         changed.
/// </summary>
[ByRefEvent]
public readonly record struct KsBleedAmountChangedEvent(Entity<BloodstreamComponent> Entity);
