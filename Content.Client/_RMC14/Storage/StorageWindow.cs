using System.Numerics;
using Content.Client._RMC14.Storage;
using Content.Client.Hands.Systems;
using Content.Client.Resources;
using Content.Client.Storage.Systems;
using Content.Shared._RMC14.Storage;
using Content.Shared.Input;
using Content.Shared.Item;
using Content.Shared.Storage;
using Robust.Client.Graphics;
using Robust.Client.ResourceManagement;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Containers;

// ReSharper disable CheckNamespace

namespace Content.Client.UserInterface.Systems.Storage.Controls;

public sealed partial class StorageWindow
{
    [Dependency] private readonly IResourceCache _resourceCache = default!;

    private const string SaveLayoutTexturePath = "/Textures/Interface/NavMap/beveled_star.png";

    private (Box2i Grid, EntityUid[] Contained, Dictionary<EntityUid, ItemStorageLocation> Stored) _lastUpdate =
        (default, Array.Empty<EntityUid>(), new Dictionary<EntityUid, ItemStorageLocation>());

    // faded placeholders shown at slots reserved for items currently held/taken out
    private readonly List<Control> _ghostPieces = new();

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
            Modulate = Color.FromHex("#a8a8a8"),
            ToolTip = Loc.GetString("rmc-ui-storage-save-layout"),
        };
        saveLayoutButton.OnPressed += _ =>
        {
            if (StorageEntity is { } storageEntity)
                _entity.RaisePredictiveEvent(new RMCStorageSaveLayoutEvent(_entity.GetNetEntity(storageEntity)));
        };
        saveLayoutButton.OnKeyBindDown += args =>
        {
            if (args.Function != ContentKeyFunctions.RotateStoredItem)
                return;

            if (StorageEntity is { } storageEntity)
            {
                _entity.RaisePredictiveEvent(new RMCStorageSaveLayoutEvent(_entity.GetNetEntity(storageEntity), hard: true));
                args.Handle();
            }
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
        foreach (var ghost in _ghostPieces)
        {
            ghost.Orphan();
        }

        _ghostPieces.Clear();

        if (StorageEntity is not { } storageEntity ||
            !_entity.TryGetComponent(storageEntity, out RMCStorageReservedSlotsComponent? reserved))
        {
            return;
        }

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

            Control ghost;
            if (boundItem is { } item && _entity.TryGetComponent(item, out ItemComponent? itemComp))
            {
                var ghostPiece = new ItemGridPiece((item, itemComp), slot.Location, _entity, (storageEntity, storageComp))
                {
                    MinSize = size,
                    GhostHardReserved = slot.Hard,
                };
                ghostPiece.OnPiecePressed += (args, _) => OnReservedSlotPressed(args, storageEntity, slot);
                ghost = ghostPiece;
            }
            else
            {
                var slotControl = new RMCReservedSlotControl(slot, size);
                slotControl.OnPressed += args => OnReservedSlotPressed(args, storageEntity, slot);
                ghost = slotControl;
            }

            _controlGrid[controlIndex].AddChild(ghost);
            _ghostPieces.Add(ghost);
        }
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

    private void OnReservedSlotPressed(GUIBoundKeyEventArgs args, EntityUid storage, RMCStorageReservedSlot slot)
    {
        if (args.Function == ContentKeyFunctions.RotateStoredItem)
        {
            args.Handle();
            _entity.RaisePredictiveEvent(new RMCStorageToggleHardReservedEvent(_entity.GetNetEntity(storage), slot.Location));
            return;
        }

        if (args.Function != ContentKeyFunctions.MoveStoredItem)
            return;

        if (_entity.System<HandsSystem>().GetActiveHandEntity() is { } held &&
            _entity.TryGetComponent(held, out MetaDataComponent? heldMeta) &&
            heldMeta.EntityName == slot.Name)
        {
            return;
        }

        args.Handle();
        _entity.RaisePredictiveEvent(new RMCStorageClearReservedSlotEvent(_entity.GetNetEntity(storage), slot.Location));
    }
}
