namespace Content.Shared.Decals;

public sealed partial class DecalPrototype
{
    /// <summary>
    ///     Whether this is a mark of blood, which darkens as it dries (<see cref="Decal.KsDrying"/>).
    /// </summary>
    [DataField]
    public bool KsDries { get; private set; }
}
