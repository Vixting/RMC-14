namespace Content.Shared._RMC14.Storage;

[RegisterComponent]
[Access(typeof(RMCStorageSystem))]
public sealed partial class RMCStorageReservedItemComponent : Component
{
    [DataField]
    public HashSet<EntityUid> Storages = new();
}
