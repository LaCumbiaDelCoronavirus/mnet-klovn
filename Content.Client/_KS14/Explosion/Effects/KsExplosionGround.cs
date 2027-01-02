using Content.Shared._KS14.Explosion.Visuals;
using Robust.Shared.Maths;

namespace Content.Client._KS14.Explosion.Effects;

/// <summary>
///     What was under an explosion's centre as it went off.
/// </summary>
/// <param name="Exists">False where there is no floor: over space and lattice, whether or not there is gravity.</param>
/// <param name="Layers">From the top down: a puddle, then the tile under it.</param>
public readonly record struct KsExplosionGround(bool Exists, IReadOnlyList<KsExplosionGroundLayer> Layers)
{
    /// <summary>
    ///     How particles of <paramref name="material"/> differ over this ground: every layer has its say.
    /// </summary>
    public (Color Tint, float Amount) GetMaterial(KsExplosionMaterial material)
    {
        var tint = Color.White;
        var amount = 1f;
        foreach (var layer in Layers)
        {
            if (!layer.Surface.Materials.TryGetValue(material, out var change))
                continue;

            tint *= change.Tint;
            amount *= change.Amount;
        }

        return (tint, amount);
    }
}

/// <param name="Tint">The colour of this particular one, such as what a puddle is made of.</param>
public readonly record struct KsExplosionGroundLayer(KsExplosionSurfacePrototype Surface, Color Tint);
