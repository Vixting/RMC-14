using System.Numerics;
using Content.Shared._RMC14.Storage;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._RMC14.Storage;

public sealed class RMCReservedSlotControl : Control
{
    public readonly RMCStorageReservedSlot Slot;
    private readonly Vector2 _cellSize;

    public event Action<GUIBoundKeyEventArgs>? OnPressed;

    public RMCReservedSlotControl(RMCStorageReservedSlot slot, Vector2 cellSize)
    {
        Slot = slot;
        _cellSize = cellSize;
        MinSize = cellSize;
        MouseFilter = MouseFilterMode.Pass;
        ToolTip = slot.Name;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        var hovered = UserInterfaceManager.CurrentlyHovered == this;
        var baseColor = Slot.Hard ? new Color(1f, 0.25f, 0.25f) : Color.White;
        var fill = Color.ToSrgb(baseColor.WithAlpha(hovered ? 0.3f : 0.15f));
        var outline = Color.ToSrgb(baseColor.WithAlpha(hovered ? 0.9f : 0.4f));

        foreach (var box in Slot.Shape)
        {
            var rect = GetPixelRect(box);
            handle.DrawRect(rect, fill);
            handle.DrawRect(rect, outline, filled: false);
        }
    }

    protected override bool HasPoint(Vector2 point)
    {
        var pixel = point * UIScale;
        foreach (var box in Slot.Shape)
        {
            if (GetPixelRect(box).Contains(pixel))
                return true;
        }

        return false;
    }

    protected override void KeyBindDown(GUIBoundKeyEventArgs args)
    {
        base.KeyBindDown(args);
        OnPressed?.Invoke(args);
    }

    private UIBox2 GetPixelRect(Box2i box)
    {
        var cell = _cellSize * UIScale;
        var origin = Slot.Location.Position;
        var topLeft = new Vector2(box.Left - origin.X, box.Bottom - origin.Y) * cell;
        var bottomRight = new Vector2(box.Right - origin.X + 1, box.Top - origin.Y + 1) * cell;
        return new UIBox2(topLeft, bottomRight);
    }
}
