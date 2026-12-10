using Content.Shared.Storage;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Storage;

[Serializable, NetSerializable]
public sealed class RMCStorageClearReservedSlotEvent : EntityEventArgs
{
    public readonly NetEntity Storage;
    public readonly ItemStorageLocation Location;

    public RMCStorageClearReservedSlotEvent(NetEntity storage, ItemStorageLocation location)
    {
        Storage = storage;
        Location = location;
    }
}
