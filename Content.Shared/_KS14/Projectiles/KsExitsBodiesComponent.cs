namespace Content.Shared._KS14.Projectiles;

/// <summary>
///     A round that looks as if it goes through whoever it hits: its blood flies out behind them. One without this looks as
///         if it stays in them. Only the blood differs: whether a round really goes on is its penetration's to say.
/// </summary>
[RegisterComponent]
public sealed partial class KsExitsBodiesComponent : Component;
