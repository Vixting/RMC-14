using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Storage;

[Serializable, NetSerializable]
public sealed class RMCStorageClearLayoutEvent : EntityEventArgs
{
    public readonly NetEntity Storage;

    public RMCStorageClearLayoutEvent(NetEntity storage)
    {
        Storage = storage;
    }
}
