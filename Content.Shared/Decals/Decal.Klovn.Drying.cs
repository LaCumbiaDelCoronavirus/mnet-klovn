namespace Content.Shared.Decals;

public sealed partial class Decal
{
    /// <summary>
    ///     For a mark of blood, when it was spilled, which is what it is drawn by. Null for anything else, and for blood
    ///         off a saved map, which is long dry. Not saved.
    /// </summary>
    public Content.Shared._KS14.BloodSpray.KsBloodDrying? KsDrying;
}
