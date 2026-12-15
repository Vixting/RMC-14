using System.Numerics;
using System.Text;
using Content.Client._RMC14.UserInterface;
using Content.Client.Storage;
using Content.Shared._RMC14.Storage;
using Content.Shared.Storage;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Shared.GameStates;

namespace Content.Client._RMC14.Storage;

public sealed partial class RMCStorageReservedSlotsSystem : EntitySystem
{
    [Dependency] private IResourceCache _resourceCache = default!;
    [Dependency] private RMCStorageSystem _rmcStorage = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;

    private static readonly Rune LockRune = new(RMCIcons.Lock[0]);
    private static readonly Rune LockOpenRune = new(RMCIcons.LockOpen[0]);

    private Font? _lockFont;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RMCStorageReservedSlotsComponent, AfterAutoHandleStateEvent>(OnAfterHandleState);
    }

    private void OnAfterHandleState(Entity<RMCStorageReservedSlotsComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        try
        {
            if (_ui.TryGetOpenUi<StorageBoundUserInterface>(ent.Owner, StorageComponent.StorageUiKey.Key, out var bui))
                bui.Refresh();
        }
        catch (Exception e)
        {
            Log.Error($"Error refreshing {nameof(StorageBoundUserInterface)}\n{e}");
        }
    }

    public bool TryGetSlotAt(EntityUid storage, ItemStorageLocation location, out RMCStorageReservedSlot slot)
    {
        slot = default;
        if (!TryComp(storage, out RMCStorageReservedSlotsComponent? reserved))
            return false;

        foreach (var reservedSlot in reserved.Slots)
        {
            if (reservedSlot.Location != location)
                continue;

            slot = reservedSlot;
            return true;
        }

        return false;
    }

    public bool TryGetPlacedSlot(EntityUid storage, EntityUid item, ItemStorageLocation location, out bool hard)
    {
        hard = false;
        if (!TryComp(storage, out RMCStorageReservedSlotsComponent? reserved))
            return false;

        foreach (var slot in reserved.Slots)
        {
            if (slot.Location != location || !_rmcStorage.SlotMatches(slot, item))
                continue;

            hard = slot.Hard;
            return true;
        }

        return false;
    }

    public void DrawLock(DrawingHandleScreen handle, Vector2 topRight, bool hard, float uiScale)
    {
        _lockFont ??= new VectorFont(_resourceCache.GetResource<FontResource>(RMCIcons.FontPath), 7);

        var rune = hard ? LockRune : LockOpenRune;
        var width = _lockFont.TryGetCharMetrics(rune, uiScale, out var metrics) ? metrics.Advance : 0;
        var baseline = new Vector2(
            topRight.X - width - 3 * uiScale,
            topRight.Y + 2 * uiScale + _lockFont.GetAscent(uiScale));

        var color = hard ? new Color(1f, 0.35f, 0.35f) : Color.White.WithAlpha(0.85f);
        _lockFont.DrawCharOutline(handle, rune, baseline, uiScale, TextOutline.Default);
        _lockFont.DrawChar(handle, rune, baseline, uiScale, color);
    }
}
