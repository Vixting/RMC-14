using System.Numerics;
using Content.Client._RMC14.Storage;
using Content.Client.Resources;
using Content.Client.Storage.Systems;
using Content.Shared._RMC14.Storage;
using Content.Shared.Input;
using Content.Shared.Item;
using Content.Shared.Storage;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;

// ReSharper disable CheckNamespace

namespace Content.Client.UserInterface.Systems.Storage.Controls;

public sealed partial class StorageWindow
{
    [Dependency] private IResourceCache _resourceCache = default!;

    private const string SaveLayoutTexturePath = "/Textures/Interface/NavMap/beveled_star.png";
    private static readonly Color SaveLayoutIdleColor = Color.FromHex("#a8a8a8");
    private static readonly Color SaveLayoutSavedColor = Color.FromHex("#f0c850");

    private TextureButton? _saveLayoutButton;

    private (Box2i Grid, EntityUid[] Contained, Dictionary<EntityUid, ItemStorageLocation> Stored) _lastUpdate =
        (default, Array.Empty<EntityUid>(), new Dictionary<EntityUid, ItemStorageLocation>());

    // faded placeholders shown at slots reserved for items currently held/taken out
    private readonly Dictionary<ItemStorageLocation, Control> _ghosts = new();
    private readonly HashSet<ItemStorageLocation> _keptGhosts = new();
    private readonly List<ItemStorageLocation> _removedGhosts = new();
    private EntityUid? _ghostsStorage;

    private PanelContainer? WrapBorders(Control control, int? fixedSizeX, int x, int right)
    {
        if (fixedSizeX != null &&
            x != 0 &&
            (x != right || x % fixedSizeX == 0))
        {
            var thickness = x % fixedSizeX == 0
                ? new Thickness(1, 0, 0, 0)
                : new Thickness(0, 0, 1, 0);
            var panel = new PanelContainer();
            panel.PanelOverride = new StyleBoxFlat
            {
                BackgroundColor = Color.Transparent,
                BorderColor = Color.Black,
                BorderThickness = thickness
            };
            panel.AddChild(control);
            return panel;
        }

        return null;
    }

    private bool IsNestedStorage()
    {
        if (!_entity.System<StorageSystem>().NestedStorage || StorageEntity is not { } storage)
            return false;

        return _entity.System<SharedContainerSystem>().TryGetContainingContainer(storage, out var parentContainer) &&
               _entity.TryGetComponent(parentContainer.Owner, out StorageComponent? parentStorage) &&
               parentStorage.Container.Contains(storage);
    }

    private Control CreateSaveLayoutContainer(int rows)
    {
        var saveLayoutButton = new TextureButton
        {
            Name = "SaveLayoutButton",
            TextureNormal = _resourceCache.GetTexture(SaveLayoutTexturePath),
            Scale = new Vector2(0.8f, 0.8f),
            Modulate = HasSavedLayout() ? SaveLayoutSavedColor : SaveLayoutIdleColor,
            ToolTip = Loc.GetString("rmc-ui-storage-save-layout"),
        };
        _saveLayoutButton = saveLayoutButton;
        saveLayoutButton.OnPressed += _ =>
        {
            if (StorageEntity is { } storageEntity)
                _entity.RaisePredictiveEvent(new RMCStorageSaveLayoutEvent(_entity.GetNetEntity(storageEntity)));
        };
        saveLayoutButton.OnKeyBindDown += args =>
        {
            if (StorageEntity is not { } storageEntity)
                return;

            var netStorage = _entity.GetNetEntity(storageEntity);
            if (args.Function == ContentKeyFunctions.RotateStoredItem)
                _entity.RaisePredictiveEvent(new RMCStorageSaveLayoutEvent(netStorage, hard: true));
            else if (args.Function == ContentKeyFunctions.AltActivateItemInWorld)
                _entity.RaisePredictiveEvent(new RMCStorageClearLayoutEvent(netStorage));
            else
                return;

            args.Handle();
        };

        return new BoxContainer
        {
            Name = "SaveLayoutContainer",
            Children =
            {
                new TextureRect
                {
                    Texture = rows > 2 ? _sidebarMiddleTexture : _sidebarBottomTexture,
                    TextureScale = new Vector2(2, 2),
                    Children =
                    {
                        saveLayoutButton,
                    }
                }
            }
        };
    }

    private void UpdateReservedGhosts(StorageComponent storageComp, Box2i boundingGrid, Vector2 size)
    {
        if (_saveLayoutButton != null)
            _saveLayoutButton.Modulate = HasSavedLayout() ? SaveLayoutSavedColor : SaveLayoutIdleColor;

        if (_ghostsStorage != StorageEntity)
        {
            foreach (var ghost in _ghosts.Values)
            {
                ghost.Orphan();
            }

            _ghosts.Clear();
            _ghostsStorage = StorageEntity;
        }

        if (StorageEntity is { } storageEntity &&
            _entity.TryGetComponent(storageEntity, out RMCStorageReservedSlotsComponent? reserved))
        {
            var storageSystem = _entity.System<StorageSystem>();
            foreach (var slot in reserved.Slots)
            {
                var controlIndex = slot.Location.Position.X + slot.Location.Position.Y * (boundingGrid.Width + 1);
                if (controlIndex < 0 || controlIndex >= _controlGrid.Count)
                    continue;

                if (!IsSlotFree(storageSystem, (storageEntity, storageComp), slot))
                    continue;

                var boundItem = GetBoundItem(reserved, slot.Location);
                if (boundItem != null && storageComp.StoredItems.ContainsKey(boundItem.Value))
                    continue;

                Entity<ItemComponent>? pieceItem = null;
                if (boundItem is { } item && _entity.TryGetComponent(item, out ItemComponent? itemComp))
                    pieceItem = (item, itemComp);

                var cell = _controlGrid[controlIndex];
                _keptGhosts.Add(slot.Location);
                if (_ghosts.TryGetValue(slot.Location, out var existing))
                {
                    if (existing.Parent == cell && IsSameGhost(existing, slot, pieceItem))
                        continue;

                    existing.Orphan();
                }

                var ghost = CreateGhost(storageEntity, storageComp, slot, pieceItem, size);
                cell.AddChild(ghost);
                _ghosts[slot.Location] = ghost;
            }
        }

        foreach (var (location, ghost) in _ghosts)
        {
            if (_keptGhosts.Contains(location))
                continue;

            ghost.Orphan();
            _removedGhosts.Add(location);
        }

        foreach (var location in _removedGhosts)
        {
            _ghosts.Remove(location);
        }

        _keptGhosts.Clear();
        _removedGhosts.Clear();
    }

    private Control CreateGhost(
        EntityUid storage,
        StorageComponent storageComp,
        RMCStorageReservedSlot slot,
        Entity<ItemComponent>? pieceItem,
        Vector2 size)
    {
        var location = slot.Location;
        if (pieceItem is { } item)
        {
            var ghostPiece = new ItemGridPiece(item, location, _entity, (storage, storageComp))
            {
                MinSize = size,
            };
            ghostPiece.OnPiecePressed += (args, _) => OnReservedSlotPressed(args, storage, location);
            return ghostPiece;
        }

        var icon = slot.Prototype is { } prototype
            ? _entity.System<SpriteSystem>().GetPrototypeIcon(prototype).Default
            : null;
        var slotControl = new RMCReservedSlotControl(storage, slot, size, icon);
        slotControl.OnPressed += args => OnReservedSlotPressed(args, storage, location);
        return slotControl;
    }

    private static bool IsSameGhost(Control ghost, RMCStorageReservedSlot slot, Entity<ItemComponent>? pieceItem)
    {
        return ghost switch
        {
            ItemGridPiece piece => pieceItem?.Owner == piece.Entity,
            RMCReservedSlotControl control => pieceItem == null &&
                                              control.Slot.Name == slot.Name &&
                                              control.Slot.Prototype == slot.Prototype,
            _ => false,
        };
    }

    private bool IsSlotFree(StorageSystem storageSystem, Entity<StorageComponent?> storage, RMCStorageReservedSlot slot)
    {
        foreach (var box in slot.Shape)
        {
            for (var y = box.Bottom; y <= box.Top; y++)
            {
                for (var x = box.Left; x <= box.Right; x++)
                {
                    if (!storageSystem.IsGridSpaceEmpty(EntityUid.Invalid, storage, (x, y)))
                        return false;
                }
            }
        }

        return true;
    }

    private EntityUid? GetBoundItem(RMCStorageReservedSlotsComponent reserved, ItemStorageLocation location)
    {
        foreach (var (item, itemLocation) in reserved.Bound)
        {
            if (itemLocation == location && _entity.EntityExists(item))
                return item;
        }

        return null;
    }

    private bool HasSavedLayout()
    {
        return StorageEntity is { } storage &&
               _entity.TryGetComponent(storage, out RMCStorageReservedSlotsComponent? reserved) &&
               reserved.Slots.Count > 0;
    }

    private void OnReservedSlotPressed(GUIBoundKeyEventArgs args, EntityUid storage, ItemStorageLocation location)
    {
        if (!_entity.System<RMCStorageReservedSlotsSystem>().TryGetSlotAt(storage, location, out var slot))
            return;

        var netStorage = _entity.GetNetEntity(storage);
        if (args.Function == ContentKeyFunctions.RotateStoredItem)
        {
            _entity.RaisePredictiveEvent(new RMCStorageToggleHardReservedEvent(netStorage, slot.Location));
        }
        else if (args.Function == ContentKeyFunctions.AltActivateItemInWorld)
        {
            _entity.RaisePredictiveEvent(new RMCStorageClearReservedSlotEvent(netStorage, slot.Location));
        }
        else
        {
            return;
        }

        args.Handle();
    }
}
