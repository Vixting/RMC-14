using Robust.Shared.Maths;
using Robust.Shared.Serialization;

namespace Content.Shared._RMC14.TacticalMap;

[DataRecord]
[Serializable, NetSerializable]
public readonly partial record struct TacticalMapLabelData(string Text, Color Color, float Size = TacticalMapLabelData.DefaultSize)
{
    public const float DefaultSize = 2f;
    public const float MinSize = 1f;
    public const float MaxSize = 8f;

    public float SizeScale => 0.5f + (float.IsFinite(Size) && Size > 0f ? Size : DefaultSize) * 0.25f;
}
