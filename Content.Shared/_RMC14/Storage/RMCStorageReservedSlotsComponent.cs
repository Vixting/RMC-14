using Content.Shared.Storage;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.Storage;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState(true)]
[Access(typeof(RMCStorageSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class RMCStorageReservedSlotsComponent : Component
{
    [DataField, AutoNetworkedField]
    public List<RMCStorageReservedSlot> Slots = new();

    [DataField, AutoNetworkedField]
    public Dictionary<EntityUid, ItemStorageLocation> Bound = new();
}

[DataRecord, Serializable, NetSerializable]
public record struct RMCStorageReservedSlot(
    ItemStorageLocation Location,
    string Name,
    List<Box2i> Shape,
    bool Hard
);
