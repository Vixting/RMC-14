using System.Diagnostics.CodeAnalysis;
using Content.Shared._RMC14.Armor;
using Content.Shared._RMC14.Atmos;
using Content.Shared._RMC14.CrashLand;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Hands;
using Content.Shared._RMC14.Inventory;
using Content.Shared._RMC14.Marines;
using Content.Shared._RMC14.Marines.HyperSleep;
using Content.Shared._RMC14.Marines.Skills;
using Content.Shared._RMC14.Medical.CPR;
using Content.Shared._RMC14.ParaDrop;
using Content.Shared._RMC14.Prototypes;
using Content.Shared._RMC14.Roles;
using Content.Shared._RMC14.ShakeStun;
using Content.Shared._RMC14.Storage.Containers;
using Content.Shared.ActionBlocker;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Destructible;
using Content.Shared.DoAfter;
using Content.Shared.EntityTable;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.IdentityManagement;
using Content.Shared.Interaction;
using Content.Shared.Inventory;
using Content.Shared.Inventory.Events;
using Content.Shared.Item;
using Content.Shared.Lock;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.Popups;
using Content.Shared.Roles;
using Content.Shared.Storage;
using Content.Shared.Storage.Components;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Stunnable;
using Content.Shared.Verbs;
using Content.Shared.Whitelist;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Containers;
using Robust.Shared.Network;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Timing;
using System.ComponentModel;
using static Content.Shared.Fax.AdminFaxEuiMsg;
using static Content.Shared.Storage.StorageComponent;

namespace Content.Shared._RMC14.Storage;

public sealed partial class RMCStorageSystem : EntitySystem
{
    [Dependency] private SharedContainerSystem _container = default!;
    [Dependency] private SharedCrashLandSystem _crashLand = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private SharedEntityStorageSystem _entityStorage = default!;
    [Dependency] private EntityTableSystem _entityTable = default!;
    [Dependency] private EntityWhitelistSystem _entityWhitelist = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private InventorySystem _inventory = default!;
    [Dependency] private SharedItemSystem _item = default!;
    [Dependency] private LockSystem _lock = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private OpenableSystem _openable = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SkillsSystem _skills = default!;
    [Dependency] private SharedStorageSystem _storage = default!;
    [Dependency] private SharedStunSystem _stun = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedUserInterfaceSystem _ui = default!;
    [Dependency] private ActionBlockerSystem _blocker = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedInteractionSystem _interact = default!;

    private readonly List<EntityUid> _toRemove = new();
    private readonly List<EntityUid> _toClose = new();
    private readonly List<EntityUid> _unboundItems = new();
    private readonly List<Box2i> _hardReservedBoxes = new();
    private readonly List<Box2i> _softReservedBoxes = new();

    private EntityQuery<ItemComponent> _itemQuery;
    private EntityQuery<StorageComponent> _storageQuery;

    private readonly TimeSpan _stunStorage = TimeSpan.FromSeconds(4);

    public override void Initialize()
    {
        _itemQuery = GetEntityQuery<ItemComponent>();
        _storageQuery = GetEntityQuery<StorageComponent>();

        SubscribeLocalEvent<StorageComponent, CMStorageItemFillEvent>(OnStorageFillItem);

        SubscribeLocalEvent<StorageOpenDoAfterComponent, OpenStorageDoAfterEvent>(OnStorageOpenDoAfter);

        SubscribeLocalEvent<StorageSkillRequiredComponent, StorageInteractAttemptEvent>(OnStorageSkillOpenAttempt);
        SubscribeLocalEvent<StorageSkillRequiredComponent, DumpableDoAfterEvent>(OnDumpableDoAfter, before: [typeof(DumpableSystem)]);

        SubscribeLocalEvent<StorageCloseOnMoveComponent, GotEquippedEvent>(OnStorageEquip);

        SubscribeLocalEvent<BlockEntityStorageComponent, InsertIntoEntityStorageAttemptEvent>(OnBlockInsertIntoEntityStorageAttempt);

        SubscribeLocalEvent<MarineComponent, EntGotRemovedFromContainerMessage>(OnRemovedMarineFromContainer);

        SubscribeLocalEvent<StorageNestedOpenSkillRequiredComponent, StorageInteractAttemptEvent>(OnNestedSkillRequiredInteractAttempt);

        SubscribeLocalEvent<SkyFallingComponent, StorageInteractAttemptEvent>(OnSkyFalling);
        SubscribeLocalEvent<CrashLandingComponent, StorageInteractAttemptEvent>(OnCrashLanding);
        SubscribeLocalEvent<ParaDroppingComponent, StorageInteractAttemptEvent>(OnParaDropping);

        SubscribeLocalEvent<RMCEntityStorageWhitelistComponent, ContainerIsInsertingAttemptEvent>(OnEntityStorageWhitelistAttempt);

        SubscribeLocalEvent<EntityStorageCloseOnMapInitComponent, MapInitEvent>(OnEntityStorageClose);

        SubscribeLocalEvent<RMCContainerEmptyOnDestructionComponent, DestructionEventArgs>(OnContainerEmptyDestroyed);
        SubscribeLocalEvent<RMCContainerEmptyOnDestructionComponent, EntityTerminatingEvent>(OnContainerEmptyDeleted);

        SubscribeLocalEvent<OpenStorageOnGearEquipComponent, StartingGearEquippedEvent>(OnOpenStorageStartingGear);

        SubscribeLocalEvent<DropshipHijackStartEvent>(OnDropshipHijackStart);
        SubscribeLocalEvent<RMCLockerOpenOnHijackComponent, StorageOpenAttemptEvent>(OnLockerOpenAttempt);
        SubscribeLocalEvent<RMCLockerOpenOnHijackComponent, LockToggleAttemptEvent>(OnLockerLockToggleAttempt);
        SubscribeLocalEvent<MRERequireOpenBeforeStorageComponent, StorageInteractAttemptEvent>(OnMREInteractAttempt);

        SubscribeLocalEvent<RMCStorageShakableComponent, GetVerbsEvent<AlternativeVerb>>(OnShakableStorageVerbs);

        SubscribeLocalEvent<InventoryComponent, InteractHandEvent>(_inventory.RelayEvent, before: [typeof(InteractionPopupSystem)],
            after: [typeof(StunShakeableSystem), typeof(CPRSystem), typeof(SharedRMCFlammableSystem)]); // See interact hand for modifying checked for slots
        SubscribeLocalEvent<RMCEquippedStorageOpenOnInteractComponent, InteractHandEvent>(OnEquippedStorageOpenInteractHand, before: [typeof(InteractionPopupSystem)],
            after: [typeof(StunShakeableSystem), typeof(CPRSystem), typeof(SharedRMCFlammableSystem)]);
        SubscribeLocalEvent<RMCEquippedStorageOpenOnInteractComponent, InventoryRelayedEvent<InteractHandEvent>>(OnEquippedStorageOpenInteractHandRelay, before: [typeof(InteractionPopupSystem)],
            after: [typeof(StunShakeableSystem), typeof(CPRSystem), typeof(SharedRMCFlammableSystem)]);

        SubscribeLocalEvent<RMCStorageReservedSlotsComponent, EntInsertedIntoContainerMessage>(OnReservedSlotsInserted, after: [typeof(SharedStorageSystem)]);
        SubscribeLocalEvent<RMCStorageReservedSlotsComponent, EntityTerminatingEvent>(OnReservedSlotsTerminating);
        SubscribeLocalEvent<RMCStorageReservedItemComponent, EntityTerminatingEvent>(OnReservedItemTerminating);

        SubscribeAllEvent<RMCStorageSaveLayoutEvent>(OnSaveLayout);
        SubscribeAllEvent<RMCStorageClearReservedSlotEvent>(OnClearReservedSlot);
        SubscribeAllEvent<RMCStorageToggleHardReservedEvent>(OnToggleHardReserved);
        SubscribeAllEvent<RMCStorageClearLayoutEvent>(OnClearLayout);

        Subs.BuiEvents<StorageCloseOnMoveComponent>(StorageUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>(OnCloseOnMoveUIOpened);
        });

        Subs.BuiEvents<StorageOpenComponent>(StorageUiKey.Key, subs =>
        {
            subs.Event<BoundUIClosedEvent>(OnCloseOnMoveUIClosed);
        });

        UpdatesAfter.Add(typeof(SharedStorageSystem));
    }

    private void OnDumpableDoAfter(Entity<StorageSkillRequiredComponent> ent, ref DumpableDoAfterEvent args)
    {
        if (args.Handled || args.Cancelled)
            return;

        if (TryCancel(args.User, ent))
            args.Handled = true;
    }

    private void OnStorageFillItem(Entity<StorageComponent> storage, ref CMStorageItemFillEvent args)
    {
        if (args.StartingGear != null)
            return;

        var tries = 0;
        // Ignore stackables because SharedStorageSystem.OnAttemptInsert does not stack items.
        while (!_storage.CanInsert(storage, args.Item, null, out var reason, ignoreStacks: true) &&
               reason == "comp-storage-insufficient-capacity" &&
               tries < 3)
        {
            tries++;

            // TODO RMC14 make this error if this is a cm-specific storage
            if (CMPrototypeExtensions.FilterCM)
                Log.Warning($"Storage {ToPrettyString(storage)} can't fit {ToPrettyString(args.Item)}");

            foreach (var shape in _item.GetItemShape((storage, args.Storage), (args.Item, args.Item)))
            {
                var grid = args.Storage.Grid;
                if (grid.Count == 0)
                {
                    grid.Add(shape);
                    continue;
                }

                // TODO RMC14 this might create more space than is necessary to fit the item if there is some free space left in the storage before expanding it
                var last = grid[^1];
                var expanded = new Box2i(last.Left, last.Bottom, last.Right + shape.Width + 1, last.Top);

                if (expanded.Top < shape.Top)
                    expanded.Top = shape.Top;

                grid[^1] = expanded;
            }
        }
    }

    public bool IgnoreItemSize(Entity<StorageComponent> storage, EntityUid item)
    {
        return TryComp(storage, out IgnoreContentsSizeComponent? ignore) &&
               _entityWhitelist.IsValid(ignore.Items, item);
    }

    public bool OpenDoAfter(EntityUid uid, EntityUid entity, StorageComponent? storageComp = null, bool silent = false)
    {
        if (!TryComp(uid, out StorageOpenDoAfterComponent? comp) ||
            comp.Duration == TimeSpan.Zero)
        {
            return false;
        }

        if (comp.SkipInHand && _hands.IsHolding(entity, uid))
            return false;

        if (comp.SkipOnGround && !_inventory.TryGetContainingSlot(uid, out var _))
            return false;

        var ev = new OpenStorageDoAfterEvent(GetNetEntity(uid), GetNetEntity(entity), silent);
        var doAfter = new DoAfterArgs(EntityManager, entity, comp.Duration, ev, uid)
        {
            BreakOnMove = true
        };
        _doAfter.TryStartDoAfter(doAfter);

        return true;
    }

    private void OnStorageOpenDoAfter(Entity<StorageOpenDoAfterComponent> ent, ref OpenStorageDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        if (!TryGetEntity(args.Uid, out var uid) ||
            !TryGetEntity(args.Entity, out var entity))
        {
            return;
        }

        if (!TryComp(uid, out StorageComponent? storage))
            return;

        args.Handled = true;
        _storage.OpenStorageUI(uid.Value, entity.Value, storage, args.Silent, false);
    }

    private void OnStorageSkillOpenAttempt(Entity<StorageSkillRequiredComponent> ent, ref StorageInteractAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (TryCancel(args.User, ent))
            args.Cancelled = true;
    }

    private void OnStorageEquip(Entity<StorageCloseOnMoveComponent> ent, ref GotEquippedEvent args)
    {
        _ui.CloseUi(ent.Owner, StorageUiKey.Key, args.Equipee);
        if (TryComp<StorageOpenComponent>(ent, out var comp))
            comp.OpenedAt.Remove(args.Equipee);
    }

    private void OnBlockInsertIntoEntityStorageAttempt(Entity<BlockEntityStorageComponent> ent, ref InsertIntoEntityStorageAttemptEvent args)
    {
        if (_entityWhitelist.IsWhitelistPassOrNull(ent.Comp.Whitelist, args.Container))
            args.Cancelled = true;
    }

    private void OnRemovedMarineFromContainer(Entity<MarineComponent> ent, ref EntGotRemovedFromContainerMessage args)
    {
        if (_timing.ApplyingState)
            return;

        if (TerminatingOrDeleted(ent))
            return;

        if (!HasComp<NoStunOnExitComponent>(args.Container.Owner))
            _stun.TryStun(ent, CompOrNull<StunOnExitDurationComponent>(args.Container.Owner)?.StunDuration ?? _stunStorage, true);

        if (HasComp<SkyFallingComponent>(args.Container.Owner) || HasComp<CrashLandingComponent>(args.Container.Owner))
        {
            var ev = new AttemptCrashLandEvent();
            RaiseLocalEvent(ent, ref ev);

            if (!ev.Cancelled)
                _crashLand.TryCrashLand(ent.Owner, true);
        }
    }

    private void OnNestedSkillRequiredInteractAttempt(Entity<StorageNestedOpenSkillRequiredComponent> ent, ref StorageInteractAttemptEvent args)
    {
        if (!_container.TryGetContainingContainer((ent, null), out var container) ||
            !TryComp(container.Owner, out StorageComponent? parentStorage) ||
            !parentStorage.StoredItems.ContainsKey(ent))
        {
            return;
        }

        if (_skills.HasSkills(args.User, ent.Comp.Skills))
            return;

        args.Cancelled = true;
        if (args.Silent)
            return;

        var msg = Loc.GetString("rmc-storage-nested-unable", ("nested", ent), ("parent", container.Owner));
        _popup.PopupClient(msg, ent, args.User, PopupType.SmallCaution);
    }

    private void OnEntityStorageWhitelistAttempt(Entity<RMCEntityStorageWhitelistComponent> ent, ref ContainerIsInsertingAttemptEvent args)
    {
        if (args.Cancelled)
            return;

        if (!_entityWhitelist.IsWhitelistPass(ent.Comp.Whitelist, args.EntityUid))
            args.Cancel();
    }

    private void OnEntityStorageClose(Entity<EntityStorageCloseOnMapInitComponent> ent, ref MapInitEvent args)
    {
        _toClose.Add(ent);
    }

    private void OnCloseOnMoveUIOpened(Entity<StorageCloseOnMoveComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (_timing.ApplyingState)
            return;

        if (ent.Comp.SkipInHand && _hands.IsHolding(args.Actor, ent))
            return;

        var user = args.Actor;
        var coordinates = GetNetCoordinates(_transform.GetMoverCoordinates(user));
        EnsureComp<StorageOpenComponent>(ent).OpenedAt[user] = coordinates;
    }

    private void OnCloseOnMoveUIClosed(Entity<StorageOpenComponent> ent, ref BoundUIClosedEvent args)
    {
        ent.Comp.OpenedAt.Remove(args.Actor);
    }

    private void OnSkyFalling(Entity<SkyFallingComponent> ent, ref StorageInteractAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnParaDropping(Entity<ParaDroppingComponent> ent, ref StorageInteractAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private void OnCrashLanding(Entity<CrashLandingComponent> ent, ref StorageInteractAttemptEvent args)
    {
        args.Cancelled = true;
    }

    private bool TryCancel(EntityUid user, Entity<StorageSkillRequiredComponent> storage)
    {
        if (!_skills.HasAllSkills(user, storage.Comp.Skills))
        {
            _popup.PopupClient(Loc.GetString("cm-storage-unskilled"), storage, user, PopupType.SmallCaution);
            return true;
        }

        return false;
    }

    private bool CanInsertStorageLimit(Entity<StorageComponent?, LimitedStorageComponent?> limited, EntityUid toInsert, out LocId popup)
    {
        popup = default;
        if (!Resolve(limited, ref limited.Comp2, false) ||
            !_storageQuery.Resolve(limited, ref limited.Comp1, false))
        {
            return true;
        }

        foreach (var limit in limited.Comp2.Limits)
        {
            if (!_entityWhitelist.IsWhitelistPassOrNull(limit.Whitelist, toInsert))
                continue;

            if (_entityWhitelist.IsBlacklistPass(limit.Blacklist, toInsert))
                continue;

            var storedCount = 0;
            foreach (var stored in limited.Comp1.StoredItems.Keys)
            {
                if (stored == toInsert)
                    continue;

                if (!_entityWhitelist.IsWhitelistPassOrNull(limit.Whitelist, stored))
                    continue;

                if (_entityWhitelist.IsBlacklistPass(limit.Blacklist, stored))
                    continue;

                storedCount++;
                if (storedCount >= limit.Count)
                    break;
            }

            if (storedCount < limit.Count)
                continue;

            popup = limit.Popup == default ? "rmc-storage-limit-cant-fit" : limit.Popup;
            return false;
        }

        return true;
    }

    public bool CanInsertStoreSkill(Entity<StorageComponent?, StorageStoreSkillRequiredComponent?> store, EntityUid toInsert, EntityUid? user, out LocId popup)
    {
        popup = default;
        if (user == null)
            return true;

        if (!Resolve(store, ref store.Comp2, false) ||
            !_storageQuery.Resolve(store, ref store.Comp1, false))
        {
            return true;
        }

        foreach (var entry in store.Comp2.Entries)
        {
            if (_entityWhitelist.IsWhitelistFail(entry.Whitelist, toInsert))
                continue;

            if (_skills.HasSkills(user.Value, entry.Skills))
                continue;

            popup = "rmc-storage-store-skill-unable";
            return false;
        }

        return true;
    }

    private bool CanEjectStoreSkill(Entity<StorageComponent?, StorageSkillRequiredComponent?> store, EntityUid? user, out LocId popup)
    {
        popup = default;
        if (user == null)
            return true;

        if (!Resolve(store, ref store.Comp2, false) ||
            !_storageQuery.Resolve(store, ref store.Comp1, false))
        {
            return true;
        }

        if (!_skills.HasAllSkills(user.Value, store.Comp2.Skills))
        {
            popup = Loc.GetString("cm-storage-unskilled");
            return false;
        }

        return true;
    }

    public bool TryGetLastItem(Entity<StorageComponent?> storage, out EntityUid item)
    {
        item = default;
        if (!Resolve(storage, ref storage.Comp, false))
            return false;

        ItemStorageLocation? lastLocation = null;
        foreach (var (stored, location) in storage.Comp.StoredItems)
        {
            if (lastLocation is not { } last ||
                last.Position.Y < location.Position.Y)
            {
                item = stored;
                lastLocation = location;
                continue;
            }

            if (last.Position.Y == location.Position.Y &&
                last.Position.X > location.Position.X)
            {
                item = stored;
                lastLocation = location;
            }
        }

        return item != default;
    }

    public bool TryGetFirstItem(Entity<StorageComponent?> storage, out EntityUid item)
    {
        item = default;
        if (!Resolve(storage, ref storage.Comp, false))
            return false;

        ItemStorageLocation? firstLocation = null;
        foreach (var (stored, location) in storage.Comp.StoredItems)
        {
            if (firstLocation is not { } first ||
                first.Position.Y > location.Position.Y)
            {
                item = stored;
                firstLocation = location;
                continue;
            }

            if (first.Position.Y == location.Position.Y &&
                first.Position.X < location.Position.X)
            {
                item = stored;
                firstLocation = location;
            }
        }

        return item != default;
    }

    public bool CanInsert(Entity<StorageComponent?> storage, EntityUid toInsert, EntityUid? user, out LocId popup)
    {
        if (!CanInsertStorageLimit((storage, storage, null), toInsert, out popup))
            return false;

        if (!CanInsertStoreSkill((storage, storage, null), toInsert, user, out popup))
            return false;

        return true;
    }

    public bool CanEject(EntityUid storage, EntityUid user, out LocId popup)
    {
        if (!CanEjectStoreSkill(storage, user, out popup))
            return false;

        return true;
    }

    public bool TryInsertInBackStorage(EntityUid wearer, EntityUid toInsert)
    {
        var slots = _inventory.GetSlotEnumerator(wearer, SlotFlags.BACK);
        while (slots.MoveNext(out var slot))
        {
            if (slot.ContainedEntity is not { } storageItem ||
                !_storageQuery.TryComp(storageItem, out var storage))
            {
                continue;
            }

            if (!CanInsertStoreSkill(storageItem, toInsert, wearer, out _))
                return false;

            if (_storage.Insert(storageItem, toInsert, out _, storageComp: storage, playSound: false))
                return true;
        }

        return false;
    }

    private void OnContainerEmptyDestroyed(Entity<RMCContainerEmptyOnDestructionComponent> containerEnt, ref DestructionEventArgs args)
    {
        if (!containerEnt.Comp.OnDestruction)
            return;

        ContainerDestructionEmpty(containerEnt);
    }

    private void OnContainerEmptyDeleted(Entity<RMCContainerEmptyOnDestructionComponent> containerEnt, ref EntityTerminatingEvent args)
    {
        if (!containerEnt.Comp.OnDelete)
            return;

        ContainerDestructionEmpty(containerEnt);
    }

    private void ContainerDestructionEmpty(Entity<RMCContainerEmptyOnDestructionComponent> containerEnt)
    {
        if (!TryComp(containerEnt, out TransformComponent? transform) || TerminatingOrDeleted(transform.GridUid) || !Exists(containerEnt) || !TryComp(containerEnt, out ContainerManagerComponent? containerManager))
            return;

        var ev = new RMCContainerDestructionEmptyEvent();
        RaiseLocalEvent(containerEnt, ref ev);

        if (ev.Handled)
            return;

        var containers = _container.GetAllContainers(containerEnt, containerManager);
        foreach (var contain in containers)
        {
            _container.EmptyContainer(contain);
        }
    }

    public int EstimateFreeColumns(Entity<StorageComponent?> storage)
    {
        if (!Resolve(storage, ref storage.Comp, false))
            return 0;

        // Since RMC14 storage is simplified we can make assumptions about how
        // items are laid out and not allocate 100 lists just to check this
        var columns = 0;
        foreach (var grid in storage.Comp.Grid)
        {
            columns += (grid.Width + 1) * (grid.Height + 1 / 2);
        }

        foreach (var (item, _) in storage.Comp.StoredItems)
        {
            if (!_itemQuery.TryComp(item, out var itemComp))
                continue;

            var shapes = _item.GetItemShape(storage, (item, itemComp));
            if (shapes.Count == 0)
                continue;

            var shape = shapes[0];
            columns -= shape.Width;
        }

        return columns;
    }

    private void OnOpenStorageStartingGear(Entity<OpenStorageOnGearEquipComponent> ent, ref StartingGearEquippedEvent args)
    {
        var slots = _inventory.GetSlotEnumerator(ent.Owner);
        while (slots.MoveNext(out var slot))
        {
            if (!_storageQuery.TryComp(slot.ContainedEntity, out var storageComp))
                continue;

            if (!_entityWhitelist.CheckBoth(slot.ContainedEntity, ent.Comp.Blacklist, ent.Comp.Whitelist))
                continue;

            _storage.OpenStorageUI(slot.ContainedEntity.Value, ent.Owner, storageComp, doAfter: false);
        }
    }

    private void OnDropshipHijackStart(ref DropshipHijackStartEvent ev)
    {
        OnHijackFill();
        OnHijackOpenLockers();
    }

    private void OnHijackOpenLockers()
    {
        var query = EntityQueryEnumerator<RMCLockerOpenOnHijackComponent, LockComponent>();
        while (query.MoveNext(out var locker, out var onHijackComp, out var lockComp))
        {
            onHijackComp.DidHijackStart = true;
            Dirty(locker, onHijackComp);

            _lock.Unlock(locker, null, lockComp);
            _entityStorage.OpenStorage(locker);
        }
    }

    private static void OnLockerOpenAttempt(Entity<RMCLockerOpenOnHijackComponent> ent, ref StorageOpenAttemptEvent args)
    {
        if (ent.Comp.DidHijackStart)
            return;

        args.Cancelled = true;
    }

    private void OnMREInteractAttempt(Entity<MRERequireOpenBeforeStorageComponent> ent, ref StorageInteractAttemptEvent args)
    {
        if (_openable.IsOpen(ent.Owner))
            return;

        args.Cancelled = true;
    }

    private void OnLockerLockToggleAttempt(Entity<RMCLockerOpenOnHijackComponent> ent, ref LockToggleAttemptEvent args)
    {
        if (ent.Comp.DidHijackStart)
            return;

        args.Cancelled = true;

        if (!args.Silent)
            _popup.PopupClient(Loc.GetString("rmc-hijack-cabinet-locked"), ent, args.User);
    }

    private void OnHijackFill()
    {
        if (_net.IsClient)
            return;

        var jobCount = GetActivePlayersJobCount();
        var fillQuery = EntityQueryEnumerator<RMCOnHijackFillComponent>();
        while (fillQuery.MoveNext(out var uid, out var fill))
        {
            TryOnHijackFill(uid, fill, jobCount);
        }
    }

    private Dictionary<string, int> GetActivePlayersJobCount()
    {
        var jobCount = new Dictionary<string, int>();
        var playerQuery = EntityQueryEnumerator<ActorComponent, OriginalRoleComponent>();
        while (playerQuery.MoveNext(out var uid, out _, out var role))
        {
            if (role.Job is not { } job)
                continue;

            if (HasComp<CryostorageContainedComponent>(uid) || HasComp<InsideHyperSleepChamberComponent>(uid))
                continue;

            jobCount.TryGetValue(job.Id, out var current);
            jobCount[job.Id] = current + 1;
        }

        return jobCount;
    }

    private void TryOnHijackFill(EntityUid uid, RMCOnHijackFillComponent hijackFill, Dictionary<string, int> jobCount)
    {
        if (hijackFill.Table == null)
            return;

        var count = 1;
        if (hijackFill.ScaleWithJobs)
        {
            count = 0;
            foreach (var job in hijackFill.Jobs)
            {
                if (jobCount.TryGetValue(job.Id, out var c))
                    count += c;
            }

            if (count <= 0)
                return;
        }

        var coords = Transform(uid).Coordinates;
        for (var i = 0; i < count; i++)
        {
            foreach (var proto in _entityTable.GetSpawns(hijackFill.Table))
            {
                var ent = SpawnAttachedTo(proto, coords);
                _entityStorage.Insert(ent, uid);
            }
        }
    }

    private void OnShakableStorageVerbs(Entity<RMCStorageShakableComponent> shakable, ref GetVerbsEvent<AlternativeVerb> args)
    {
        if (!args.CanAccess || !args.CanInteract)
            return;

        // If in user's hand and can be shaken in hand, or in correct slots and on user.
        if (!(shakable.Comp.ShakableInHand && _hands.IsHolding(args.User, shakable)) &&
            !(_inventory.InSlotWithFlags((shakable, null, null), shakable.Comp.ShakableSlots) && Transform(shakable).ParentUid == args.User))
            return;

        if (!_blocker.CanDrop(args.User))
            return;

        var user = args.User;

        AlternativeVerb shakeStorageVerb = new()
        {
            Text = Loc.GetString("rmc-storage-shake"),
            Priority = -3,
            Act = () => ShakeStorage(shakable, user)
        };

        args.Verbs.Add(shakeStorageVerb);
    }

    private void ShakeStorage(Entity<RMCStorageShakableComponent> shakable, EntityUid user)
    {
        if (!_storageQuery.TryComp(shakable, out var storage))
            return;

        _audio.PlayPredicted(storage.StorageOpenSound, shakable, user);

        if (!_storage.CanInteract(user, (shakable, storage), silent: false))
        {
            var others = Filter.PvsExcept(user).Recipients;
            foreach (var other in others)
            {
                if (other.AttachedEntity is not { } otherEnt)
                    continue;

                var userName = Identity.Name(user, EntityManager, otherEnt);
                var targetName = Identity.Name(shakable, EntityManager, otherEnt);
                var otherMessage = Loc.GetString("rmc-storage-shake-fail-others", ("user", userName), ("target", targetName));
                _popup.PopupEntity(otherMessage, user, otherEnt, PopupType.SmallCaution);
            }
            return;
        }

        if (_net.IsClient)
            return;

        var isEmpty = storage.Container.ContainedEntities.Count == 0;

        if (isEmpty || _random.Prob(shakable.Comp.ShakeFailChance))
        {
            var selfmessage = isEmpty ? "rmc-storage-shake-fail-self-empty" : "rmc-storage-shake-fail-self";
            _popup.PopupEntity(Loc.GetString(selfmessage, ("target", Identity.Name(shakable, EntityManager, user))), user, user, PopupType.SmallCaution);

            //TODO RMC14 comp or something so xenos have a chance to shake off the storage when it's empty.

            var others2 = Filter.PvsExcept(user).Recipients;
            foreach (var other in others2)
            {
                if (other.AttachedEntity is not { } otherEnt)
                    continue;

                var userName = Identity.Name(user, EntityManager, otherEnt);
                var targetName = Identity.Name(shakable, EntityManager, otherEnt);
                var otherMessage = Loc.GetString("rmc-storage-shake-fail-others", ("user", userName), ("target", targetName));
                _popup.PopupEntity(otherMessage, user, otherEnt, PopupType.SmallCaution);
            }
            return;
        }

        EntityUid? item = null;

        if (TryComp<RMCStorageEjectHandComponent>(shakable, out var eject) && eject.State == RMCStorageEjectState.Last)
            item = TryGetLastItem((shakable, storage), out var droppedItem) ? droppedItem : null;
        else
            item = TryGetFirstItem((shakable, storage), out var droppedItem) ? droppedItem : null;

        if (item == null)
            return;

        _container.RemoveEntity(shakable, item.Value);

        _popup.PopupEntity(Loc.GetString("rmc-storage-shake-success-self", ("target", Identity.Name(shakable, EntityManager, user)), ("item", Identity.Name(item.Value, EntityManager, user))), user, user);

        var others3 = Filter.PvsExcept(user).Recipients;
        foreach (var other in others3)
        {
            if (other.AttachedEntity is not { } otherEnt)
                continue;

            var userName = Identity.Name(user, EntityManager, otherEnt);
            var targetName = Identity.Name(shakable, EntityManager, otherEnt);
            var itemName = Identity.Name(item.Value, EntityManager, otherEnt);
            var otherMessage = Loc.GetString("rmc-storage-shake-success-others", ("user", userName), ("target", targetName), ("item", itemName));
            _popup.PopupEntity(otherMessage, user, otherEnt, PopupType.Small);
        }
    }

    private void OnEquippedStorageOpenInteractHand(Entity<RMCEquippedStorageOpenOnInteractComponent> ent, ref InteractHandEvent args)
    {
        if (args.Handled || ent.Owner == args.User)
            return;

        if (!_interact.InRangeAndAccessible(args.User, ent.Owner))
            return;

        //TODO RMC14 prevent if not allied/wrong faction/etc

        EntityUid? foundStorage = null;

        if (ent.Comp.CountSelf && _storageQuery.HasComp(ent) && (
            (!ent.Comp.RequireEquipped) ||
            (_inventory.TryGetContainingSlot(ent.Owner, out var slot) &&
            (slot.SlotFlags & ent.Comp.AccessSlots) != 0)))
            foundStorage = ent;

        if (foundStorage == null)
        {
            if (!_inventory.TryGetContainerSlotEnumerator(ent.Owner, out var invQuery, ent.Comp.AccessSlots))
                return;

            while (invQuery.NextItem(out var item))
            {
                if (!_storageQuery.HasComp(item))
                    continue;

                foundStorage = item;
                break;
            }
        }

        if (foundStorage == null || Transform(foundStorage.Value).ParentUid == args.User)
            return;

        args.Handled = true;

        if (!_ui.IsUiOpen(foundStorage.Value, StorageUiKey.Key, args.User))
        {
            _popup.PopupClient(Loc.GetString("rmc-storage-equipped-otheraccessible-self-opening",
                ("target", Identity.Name(ent, EntityManager, args.User)),
                ("item", Identity.Name(foundStorage.Value, EntityManager, args.User))), ent, ent, PopupType.Small);

            _popup.PopupEntity(Loc.GetString("rmc-storage-equipped-otheraccessible-other-opening",
                ("user", Identity.Name(args.User, EntityManager, ent)),
                ("item", Identity.Name(foundStorage.Value, EntityManager, ent))), ent, ent, PopupType.LargeCaution);

            _storage.OpenStorageUI(foundStorage.Value, args.User, silent: false);
            return;
        }

        _ui.CloseUi(foundStorage.Value, StorageUiKey.Key, args.User);
    }

    private void OnEquippedStorageOpenInteractHandRelay(Entity<RMCEquippedStorageOpenOnInteractComponent> ent, ref InventoryRelayedEvent<InteractHandEvent> args)
    {
        OnEquippedStorageOpenInteractHand(ent, ref args.Args);
    }

    public override void Update(float frameTime)
    {
        try
        {
            if (_net.IsServer)
            {
                foreach (var toClose in _toClose)
                {
                    var locked = _lock.IsLocked(toClose);
                    if (locked)
                        _lock.Unlock(toClose, null);

                    _entityStorage.OpenStorage(toClose);
                    _entityStorage.CloseStorage(toClose);

                    if (locked)
                        _lock.Lock(toClose, null);
                }
            }
        }
        finally
        {
            _toClose.Clear();
        }

        var removeOnlyQuery = EntityQueryEnumerator<RemoveOnlyStorageComponent>();
        while (removeOnlyQuery.MoveNext(out var uid, out var comp))
        {
            if (TryComp(uid, out StorageComponent? storage))
            {
                if (comp.Blacklist != null)
                    storage.Blacklist = comp.Blacklist;

                storage.Whitelist = comp.Whitelist;
                Dirty(uid, storage);
            }

            RemCompDeferred<RemoveOnlyStorageComponent>(uid);
        }

        var openQuery = EntityQueryEnumerator<StorageOpenComponent>();
        while (openQuery.MoveNext(out var uid, out var open))
        {
            _toRemove.Clear();
            foreach (var (user, netOrigin) in open.OpenedAt)
            {
                if (TerminatingOrDeleted(user))
                {
                    _toRemove.Add(user);
                    continue;
                }

                var origin = GetCoordinates(netOrigin);
                var current = _transform.GetMoverCoordinates(user);

                if (!_transform.InRange(origin, current, 0.1f))
                    _toRemove.Add(user);
            }

            foreach (var user in _toRemove)
            {
                _ui.CloseUi(uid, StorageUiKey.Key, user);
                open.OpenedAt.Remove(user);
            }

            if (open.OpenedAt.Count == 0)
                RemCompDeferred<StorageOpenComponent>(uid);
        }
    }

    private void OnSaveLayout(RMCStorageSaveLayoutEvent msg, EntitySessionEventArgs args)
    {
        if (!_storage.ValidateInput(args, msg.Storage, out _, out var storage))
            return;

        SaveLayout(storage, msg.Hard);
    }

    private void OnClearLayout(RMCStorageClearLayoutEvent msg, EntitySessionEventArgs args)
    {
        if (!_storage.ValidateInput(args, msg.Storage, out _, out var storage))
            return;

        ClearLayout(storage);
    }

    private void OnClearReservedSlot(RMCStorageClearReservedSlotEvent msg, EntitySessionEventArgs args)
    {
        if (!_storage.ValidateInput(args, msg.Storage, out _, out var storage))
            return;

        ClearReservedSlot(storage, msg.Location);
    }

    private void OnToggleHardReserved(RMCStorageToggleHardReservedEvent msg, EntitySessionEventArgs args)
    {
        if (!_storage.ValidateInput(args, msg.Storage, out _, out var storage))
            return;

        ToggleHardReserved(storage, msg.Location);
    }

    private void OnReservedSlotsInserted(Entity<RMCStorageReservedSlotsComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        if (args.Container.ID != ContainerId ||
            !_storageQuery.TryComp(ent, out var storage) ||
            !storage.StoredItems.TryGetValue(args.Entity, out var location))
        {
            return;
        }

        if (ent.Comp.Bound.TryGetValue(args.Entity, out var boundLocation) && boundLocation == location)
            return;

        if (!TryGetSlot(ent.Comp, location, out var slot) || !SlotMatches(slot.Value, args.Entity))
            return;

        foreach (var (other, otherLocation) in ent.Comp.Bound)
        {
            if (otherLocation == location && storage.StoredItems.ContainsKey(other))
                return;
        }

        UnbindLocation(ent, location);
        BindItem(ent, args.Entity, location);
        Dirty(ent);
    }

    private void OnReservedSlotsTerminating(Entity<RMCStorageReservedSlotsComponent> ent, ref EntityTerminatingEvent args)
    {
        foreach (var item in ent.Comp.Bound.Keys)
        {
            UnmarkReservedItem(item, ent);
        }
    }

    private void OnReservedItemTerminating(Entity<RMCStorageReservedItemComponent> ent, ref EntityTerminatingEvent args)
    {
        foreach (var storage in ent.Comp.Storages)
        {
            if (TerminatingOrDeleted(storage) ||
                !TryComp(storage, out RMCStorageReservedSlotsComponent? reserved) ||
                !reserved.Bound.Remove(ent))
            {
                continue;
            }

            Dirty(storage, reserved);
            _storage.UpdateUI(storage);
        }
    }

    public void CompactStorage(Entity<StorageComponent> storage)
    {
        var items = new List<(EntityUid Id, ItemStorageLocation Location)>();
        foreach (var (item, location) in storage.Comp.StoredItems)
        {
            items.Add((item, location));
        }

        items.Sort(static (a, b) =>
        {
            var x = a.Location.Position.Y.CompareTo(b.Location.Position.Y);
            if (x != 0)
                return x;

            return a.Location.Position.X.CompareTo(b.Location.Position.X);
        });

        foreach (var (item, location) in items)
        {
            if (CMInventoryExtensions.TryGetFirst(storage, item, out var newLocation) &&
                location != newLocation)
            {
                _storage.TrySetItemStorageLocation(item, (storage.Owner, storage.Comp), newLocation);
            }
        }
    }

    public void SaveLayout(Entity<StorageComponent> storage, bool hard = false)
    {
        var reserved = EnsureComp<RMCStorageReservedSlotsComponent>(storage);
        for (var i = reserved.Slots.Count - 1; i >= 0; i--)
        {
            var slot = reserved.Slots[i];
            if (!IsBoundItemStored(storage, reserved, slot.Location))
                continue;

            reserved.Slots.RemoveAt(i);
            UnbindLocation((storage, reserved), slot.Location);
        }

        foreach (var (item, location) in storage.Comp.StoredItems)
        {
            if (!_itemQuery.TryComp(item, out var itemComp))
                continue;

            var slot = CreateSlot(storage, (item, itemComp), location, hard);
            RemoveOverlappingSlots((storage, reserved), slot.Shape);
            reserved.Slots.Add(slot);
            BindItem((storage, reserved), item, location);
        }

        Dirty(storage.Owner, reserved);
        _storage.UpdateUI((storage.Owner, storage.Comp));
    }

    public void ClearLayout(Entity<StorageComponent> storage)
    {
        if (!TryComp(storage, out RMCStorageReservedSlotsComponent? reserved) ||
            reserved.Slots.Count == 0 && reserved.Bound.Count == 0)
        {
            return;
        }

        UnbindAll((storage, reserved));
        reserved.Slots.Clear();

        Dirty(storage.Owner, reserved);
        CompactStorage(storage);
        _storage.UpdateUI((storage.Owner, storage.Comp));
    }

    public void ClearReservedSlot(Entity<StorageComponent> storage, ItemStorageLocation location)
    {
        if (!TryComp(storage, out RMCStorageReservedSlotsComponent? reserved) ||
            reserved.Slots.RemoveAll(slot => slot.Location == location) == 0)
        {
            return;
        }

        UnbindLocation((storage, reserved), location);

        Dirty(storage.Owner, reserved);
        CompactStorage(storage);
        _storage.UpdateUI((storage.Owner, storage.Comp));
    }

    public void ToggleHardReserved(Entity<StorageComponent> storage, ItemStorageLocation location)
    {
        if (!TryComp(storage, out RMCStorageReservedSlotsComponent? reserved))
            return;

        var index = reserved.Slots.FindIndex(slot => slot.Location == location);
        if (index == -1)
            return;

        var slot = reserved.Slots[index];
        reserved.Slots[index] = slot with { Hard = !slot.Hard };

        Dirty(storage.Owner, reserved);
        _storage.UpdateUI((storage.Owner, storage.Comp));
    }

    public bool SlotMatches(RMCStorageReservedSlot slot, EntityUid item)
    {
        return slot.Name == Name(item);
    }

    public bool TryGetReservedLocation(
        Entity<StorageComponent?> storage,
        Entity<ItemComponent?> item,
        [NotNullWhen(true)] out ItemStorageLocation? location)
    {
        location = null;

        if (!TryComp(storage, out RMCStorageReservedSlotsComponent? reserved) || reserved.Slots.Count == 0)
            return false;

        var hasOwn = reserved.Bound.TryGetValue(item.Owner, out var ownLocation);
        if (hasOwn &&
            TryGetSlot(reserved, ownLocation, out var ownSlot) &&
            SlotMatches(ownSlot.Value, item.Owner) &&
            _storage.ItemFitsInGridLocation(item, storage, ownLocation))
        {
            location = ownLocation;
            return true;
        }

        foreach (var slot in reserved.Slots)
        {
            if ((hasOwn && slot.Location == ownLocation) ||
                !SlotMatches(slot, item.Owner) ||
                !_storage.ItemFitsInGridLocation(item, storage, slot.Location))
            {
                continue;
            }

            if (reserved.Bound.ContainsValue(slot.Location))
            {
                location ??= slot.Location;
                continue;
            }

            location = slot.Location;
            return true;
        }

        return location != null;
    }

    public bool TryGetFirstGridLocation(
        Entity<StorageComponent?> storage,
        Entity<ItemComponent?> item,
        [NotNullWhen(true)] out ItemStorageLocation? location)
    {
        location = null;

        if (!Resolve(storage, ref storage.Comp, false) || !Resolve(item, ref item.Comp, false))
            return false;

        CollectReservedBoxes(storage.Owner, item.Owner);
        var shape = _item.GetAdjustedItemShape(storage, item, Angle.Zero, Vector2i.Zero);

        ItemStorageLocation? reservedFallback = null;
        var storageBounding = storage.Comp.Grid.GetBoundingBox();

        for (var y = storageBounding.Bottom; y <= storageBounding.Top; y++)
        {
            for (var x = storageBounding.Left; x <= storageBounding.Right; x++)
            {
                var candidate = new ItemStorageLocation(Angle.Zero, (x, y));
                if (!_storage.ItemFitsInGridLocation(item, storage, candidate))
                    continue;

                if (Overlaps(shape, candidate.Position, _hardReservedBoxes))
                    continue;

                if (Overlaps(shape, candidate.Position, _softReservedBoxes))
                {
                    reservedFallback ??= candidate;
                    continue;
                }

                location = candidate;
                return true;
            }
        }

        location = reservedFallback;
        return location != null;
    }

    public bool IsBlockedByHardReservation(Entity<StorageComponent?> storage, Entity<ItemComponent?> item)
    {
        if (!TryComp(storage, out RMCStorageReservedSlotsComponent? reserved) ||
            !Resolve(storage, ref storage.Comp, false))
        {
            return false;
        }

        var hasHard = false;
        foreach (var slot in reserved.Slots)
        {
            if (!slot.Hard)
                continue;

            hasHard = true;
            break;
        }

        if (!hasHard)
            return false;

        var storageBounding = storage.Comp.Grid.GetBoundingBox();
        for (var y = storageBounding.Bottom; y <= storageBounding.Top; y++)
        {
            for (var x = storageBounding.Left; x <= storageBounding.Right; x++)
            {
                if (_storage.ItemFitsInGridLocation(item, storage, new ItemStorageLocation(Angle.Zero, (x, y))))
                    return true;
            }
        }

        return false;
    }

    private void CollectReservedBoxes(EntityUid storage, EntityUid item)
    {
        _hardReservedBoxes.Clear();
        _softReservedBoxes.Clear();

        if (!TryComp(storage, out RMCStorageReservedSlotsComponent? reserved) || reserved.Slots.Count == 0)
            return;

        var hasOwn = reserved.Bound.TryGetValue(item, out var ownLocation);

        foreach (var slot in reserved.Slots)
        {
            if (hasOwn && slot.Location == ownLocation && SlotMatches(slot, item))
                continue;

            if (slot.Hard)
                _hardReservedBoxes.AddRange(slot.Shape);
            else if (!SlotMatches(slot, item))
                _softReservedBoxes.AddRange(slot.Shape);
        }
    }

    private bool IsBoundItemStored(
        Entity<StorageComponent> storage,
        RMCStorageReservedSlotsComponent reserved,
        ItemStorageLocation location)
    {
        foreach (var (item, itemLocation) in reserved.Bound)
        {
            if (itemLocation == location && storage.Comp.StoredItems.ContainsKey(item))
                return true;
        }

        return false;
    }

    private RMCStorageReservedSlot CreateSlot(
        Entity<StorageComponent> storage,
        Entity<ItemComponent> item,
        ItemStorageLocation location,
        bool hard)
    {
        var meta = MetaData(item);
        EntProtoId? prototype = null;
        if (meta.EntityPrototype is { } proto)
            prototype = proto.ID;

        var shape = new List<Box2i>(_item.GetAdjustedItemShape((storage, storage.Comp), (item, item.Comp), location));
        return new RMCStorageReservedSlot(location, meta.EntityName, prototype, shape, hard);
    }

    private void RemoveOverlappingSlots(Entity<RMCStorageReservedSlotsComponent> reserved, List<Box2i> shape)
    {
        for (var i = reserved.Comp.Slots.Count - 1; i >= 0; i--)
        {
            var slot = reserved.Comp.Slots[i];
            if (!Overlaps(slot.Shape, Vector2i.Zero, shape))
                continue;

            reserved.Comp.Slots.RemoveAt(i);
            UnbindLocation(reserved, slot.Location);
        }
    }

    private void BindItem(Entity<RMCStorageReservedSlotsComponent> reserved, EntityUid item, ItemStorageLocation location)
    {
        reserved.Comp.Bound[item] = location;
        EnsureComp<RMCStorageReservedItemComponent>(item).Storages.Add(reserved);
    }

    private void UnbindLocation(Entity<RMCStorageReservedSlotsComponent> reserved, ItemStorageLocation location)
    {
        foreach (var (item, itemLocation) in reserved.Comp.Bound)
        {
            if (itemLocation == location)
                _unboundItems.Add(item);
        }

        foreach (var item in _unboundItems)
        {
            reserved.Comp.Bound.Remove(item);
            UnmarkReservedItem(item, reserved);
        }

        _unboundItems.Clear();
    }

    private void UnbindAll(Entity<RMCStorageReservedSlotsComponent> reserved)
    {
        foreach (var item in reserved.Comp.Bound.Keys)
        {
            UnmarkReservedItem(item, reserved);
        }

        reserved.Comp.Bound.Clear();
    }

    private static bool Overlaps(IReadOnlyList<Box2i> shape, Vector2i offset, List<Box2i> boxes)
    {
        if (boxes.Count == 0)
            return false;

        foreach (var box in shape)
        {
            var translated = box.Translated(offset);
            foreach (var other in boxes)
            {
                if (translated.Intersects(other))
                    return true;
            }
        }

        return false;
    }

    private static bool TryGetSlot(
        RMCStorageReservedSlotsComponent reserved,
        ItemStorageLocation location,
        [NotNullWhen(true)] out RMCStorageReservedSlot? slot)
    {
        foreach (var reservedSlot in reserved.Slots)
        {
            if (reservedSlot.Location != location)
                continue;

            slot = reservedSlot;
            return true;
        }

        slot = null;
        return false;
    }

    private void UnmarkReservedItem(EntityUid item, EntityUid storage)
    {
        if (!TryComp(item, out RMCStorageReservedItemComponent? marker))
            return;

        marker.Storages.Remove(storage);
        if (marker.Storages.Count == 0)
            RemCompDeferred<RMCStorageReservedItemComponent>(item);
    }
}
