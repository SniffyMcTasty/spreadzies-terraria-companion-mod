namespace SpreadziesTerrariaCompanion;

// All coordinates are in Terraria's scaled UI space. Keeping this separate from
// the connection lets a panel reopen in place without saving any session data.
internal sealed class PanelPosition
{
    private (int X, int Y)? chosen;
    private (int X, int Y)? grab;
    internal bool Dragging => grab.HasValue;

    internal void Begin(int mouseX, int mouseY, int left, int top) =>
        grab = (mouseX - left, mouseY - top);

    internal void Stop() => grab = null;

    internal (int X, int Y) Place(int screenWidth, int screenHeight, int width, int height,
        int inventoryBottom, int mouseX, int mouseY)
    {
        int top = Math.Max((int)(screenHeight * 0.24f), inventoryBottom + 12);
        var (x, y) = chosen ?? ((screenWidth - width) / 2, top);
        if (grab is { } offset)
        {
            x = mouseX - offset.X;
            y = mouseY - offset.Y;
        }

        // Recheck after UI scale, resolution or pairing state changes.
        x = Math.Clamp(x, 0, Math.Max(0, screenWidth - width));
        y = Math.Clamp(y, 0, Math.Max(0, screenHeight - height));
        if (Dragging) chosen = (x, y);
        return (x, y);
    }
}
