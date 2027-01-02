using Robust.Client.Graphics;
using Robust.Shared.Graphics.RSI;

namespace Content.Client.Clickable;

internal sealed partial class ClickMapManager
{
    public bool IsOpaque(Texture texture, Vector2i pixel)
    {
        return _textureMaps.TryGetValue(texture, out var clickMap) &&
               IsInside(pixel, clickMap.Size) &&
               clickMap.IsOccluded(pixel);
    }

    public bool IsOpaque(RSI rsi, RSI.StateId state, RsiDirection direction, int frame, Vector2i pixel)
    {
        return IsInside(pixel, rsi.Size) &&
               _rsiMaps.TryGetValue(rsi, out var rsiData) &&
               rsiData.Offsets.TryGetValue(state, out var directions) &&
               directions.Length > (int)direction &&
               directions[(int)direction].Length > frame &&
               rsiData.ClickMap.IsOccluded(pixel + directions[(int)direction][frame]);
    }

    private static bool IsInside(Vector2i pixel, Vector2i size)
    {
        return pixel.X >= 0 && pixel.Y >= 0 && pixel.X < size.X && pixel.Y < size.Y;
    }
}

public partial interface IClickMapManager
{
    /// <summary>
    ///     Whether one pixel of a texture can be seen, counted from its top left. Exactly that one, where a click counts
    ///         near one too (<see cref="IsOccluding(Texture, Vector2i)"/>).
    /// </summary>
    bool IsOpaque(Texture texture, Vector2i pixel);

    /// <inheritdoc cref="IsOpaque(Texture, Vector2i)"/>
    bool IsOpaque(RSI rsi, RSI.StateId state, RsiDirection direction, int frame, Vector2i pixel);
}
