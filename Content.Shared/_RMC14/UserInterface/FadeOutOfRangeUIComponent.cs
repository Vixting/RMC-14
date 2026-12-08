using Content.Shared.Interaction;
using Robust.Shared.GameStates;

namespace Content.Shared._RMC14.UserInterface;

[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(FadeOutOfRangeUISystem))]
public sealed partial class FadeOutOfRangeUIComponent : Component
{
    [DataField, AutoNetworkedField]
    public HashSet<Enum>? Keys;

    [DataField, AutoNetworkedField]
    public float InteractRange = SharedInteractionSystem.InteractionRange;

    [DataField, AutoNetworkedField]
    public float CloseRange = 10;

    [DataField, AutoNetworkedField]
    public float FadedOpacity = 0.4f;

    [DataField, AutoNetworkedField]
    public TimeSpan FadeTime = TimeSpan.FromSeconds(0.15);
}
