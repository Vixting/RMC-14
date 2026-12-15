using System.Numerics;
using Content.Shared._RMC14.Storage;
using Robust.Client.Graphics;
using Robust.Client.UserInterface;

namespace Content.Client._RMC14.Storage;

public sealed partial class RMCReservedSlotControl : Control
{
    [Dependency] private IEntityManager _entity = default!;

    public RMCStorageReservedSlot Slot;
    private readonly EntityUid _storage;
    private readonly Vector2 _cellSize;
    private readonly Texture? _icon;

    public event Action<GUIBoundKeyEventArgs>? OnPressed;

    public RMCReservedSlotControl(EntityUid storage, RMCStorageReservedSlot slot, Vector2 cellSize, Texture? icon)
    {
        IoCManager.InjectDependencies(this);

        _storage = storage;
        Slot = slot;
        _cellSize = cellSize;
        _icon = icon;
        MinSize = cellSize;
        MouseFilter = MouseFilterMode.Pass;
        ToolTip = slot.Name;
    }

    protected override void Draw(DrawingHandleScreen handle)
    {
        base.Draw(handle);

        if (_entity.System<RMCStorageReservedSlotsSystem>().TryGetSlotAt(_storage, Slot.Location, out var liveSlot))
            Slot = liveSlot;

        var hovered = UserInterfaceManager.CurrentlyHovered == this;
        var baseColor = Slot.Hard ? new Color(1f, 0.25f, 0.25f) : Color.White;
        var fill = Color.ToSrgb(baseColor.WithAlpha(hovered ? 0.3f : 0.15f));
        var outline = Color.ToSrgb(baseColor.WithAlpha(hovered ? 0.9f : 0.4f));

        UIBox2? bounds = null;
        foreach (var box in Slot.Shape)
        {
            var rect = GetPixelRect(box);
            handle.DrawRect(rect, fill);
            handle.DrawRect(rect, outline, filled: false);
            bounds = bounds is { } current
                ? new UIBox2(Vector2.Min(current.TopLeft, rect.TopLeft), Vector2.Max(current.BottomRight, rect.BottomRight))
                : rect;
        }

        if (bounds is not { } area)
            return;

        if (_icon != null)
        {
            var scale = MathF.Min(area.Width / _icon.Width, area.Height / _icon.Height);
            scale = MathF.Min(scale, 2 * UIScale);
            var iconSize = _icon.Size * scale;
            var topLeft = area.Center - iconSize / 2;
            handle.DrawTextureRect(_icon, new UIBox2(topLeft, topLeft + iconSize), baseColor.WithAlpha(hovered ? 0.65f : 0.35f));
        }

        _entity.System<RMCStorageReservedSlotsSystem>().DrawLock(handle, area.TopRight, Slot.Hard, UIScale);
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
