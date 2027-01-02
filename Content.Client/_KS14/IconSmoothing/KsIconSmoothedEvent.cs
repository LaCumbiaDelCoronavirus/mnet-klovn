using Content.Client.IconSmoothing;

namespace Content.Client._KS14.IconSmoothing;

/// <summary>
///     Raised on an entity that smooths in <see cref="IconSmoothingMode.CardinalFlags"/> when its sprite has been matched
///         to what is next to it, which is whenever something there may have changed.
/// </summary>
[ByRefEvent]
public readonly record struct KsIconSmoothedEvent;
