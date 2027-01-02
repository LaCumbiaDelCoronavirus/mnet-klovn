using System.Numerics;
using Robust.Client.Graphics;

namespace Content.Client._KS14.Fluids.Pools;

/// <summary>
///     The textures <see cref="KsPuddlePoolOverlay"/> draws through. They grow to what has been needed, and all viewports use
///         the same ones, one after the other.
/// </summary>
public sealed class KsPuddlePoolTargets : IDisposable
{
    private const int MaxSize = 2048;
    private const int SizeStep = 128;

    /// <summary>
    ///     Where there is liquid and of what colour, and the rest of what is known there.
    /// </summary>
    public IRenderTexture? Colour { get; private set; }

    /// <inheritdoc cref="Colour"/>
    public IRenderTexture? Detail { get; private set; }

    /// <summary>
    ///     The joined liquid, of each grid in view: it is reflected in after all of them are drawn.
    /// </summary>
    public readonly List<IRenderTexture> Merged = [];

    /// <summary>
    ///     Makes sure there are targets to draw <paramref name="size"/> metres of the grid with this index in.
    /// </summary>
    /// <returns>Their height in pixels, and how many of those a metre gets.</returns>
    public (int Height, int Density) Ensure(IClyde clyde, Vector2 size, int gridIndex)
    {
        // Zoomed far out a pixel of the sprites is less than one on screen.
        var density = EyeManager.PixelsPerMeter;
        while (MathF.Max(size.X, size.Y) * density > MaxSize && density > 1)
            density /= 2;

        var needed = (Vector2i)(size * density / SizeStep).Ceiled() * SizeStep;
        needed = Vector2i.ComponentMax(needed, Colour?.Size ?? Vector2i.Zero);
        if (Colour?.Size != needed)
        {
            Colour?.Dispose();
            Detail?.Dispose();
            Colour = Create(clyde, needed);
            Detail = Create(clyde, needed);
        }

        if (gridIndex == Merged.Count)
        {
            Merged.Add(Create(clyde, needed));
        }
        else if (Merged[gridIndex].Size != needed)
        {
            Merged[gridIndex].Dispose();
            Merged[gridIndex] = Create(clyde, needed);
        }

        return (needed.Y, density);
    }

    private static IRenderTexture Create(IClyde clyde, Vector2i size)
        => clyde.CreateRenderTarget(size, new RenderTargetFormatParameters(RenderTargetColorFormat.Rgba8Srgb), name: "ks-puddle-pools");

    public void Dispose()
    {
        Colour?.Dispose();
        Detail?.Dispose();
        foreach (var target in Merged)
            target.Dispose();

        Colour = null;
        Detail = null;
        Merged.Clear();
    }
}

/// <summary>
///     Where on a grid <see cref="KsPuddlePoolTargets"/> lie: their bottom left corner is that of <paramref name="Box"/>.
/// </summary>
/// <param name="Box">In the grid's frame.</param>
/// <param name="Height">Of the targets, in pixels.</param>
/// <param name="Density">Pixels per metre.</param>
public readonly record struct KsPuddlePoolFrame(Box2 Box, int Height, int Density)
{
    public static KsPuddlePoolFrame Around(Box2 box, (int Height, int Density) target) => new(box, target.Height, target.Density);

    /// <summary>
    ///     From the grid's frame to the pixels of a target, which count from the top.
    /// </summary>
    public Matrix3x2 ToTarget => new(Density, 0f, 0f, -Density, -Box.Left * Density, Height + Box.Bottom * Density);

    /// <summary>
    ///     The part of a target's texture that shows <paramref name="box"/>.
    /// </summary>
    public UIBox2 GetRegion(Box2 box) => new(
        (box.Left - Box.Left) * Density,
        Height - (box.Top - Box.Bottom) * Density,
        (box.Right - Box.Left) * Density,
        Height - (box.Bottom - Box.Bottom) * Density);
}
