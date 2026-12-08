using Content.Shared.Interaction;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.UserInterface;

[RegisterComponent, NetworkedComponent]
[Access(typeof(FadeOutOfRangeUISystem))]
public sealed partial class FadeOutOfRangeUIComponent : Component
{
    [DataField]
    public HashSet<Enum>? Keys;

    [DataField]
    public float InteractRange = SharedInteractionSystem.InteractionRange;

    [DataField]
    public float CloseRange = 10;

    [DataField]
    public float FadedOpacity = 0.4f;

    [DataField]
    public TimeSpan FadeTime = TimeSpan.FromSeconds(0.15);
}
