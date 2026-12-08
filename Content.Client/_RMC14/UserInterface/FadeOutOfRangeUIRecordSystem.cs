namespace Content.Client._RMC14.UserInterface;

public sealed partial class FadeOutOfRangeUIRecordSystem : EntitySystem
{
    [Dependency] private FadeOutOfRangeUIWindowSystem _fadeOutOfRangeUIWindow = default!;

    public override void Initialize()
    {
        UpdatesBefore.Add(typeof(SharedUserInterfaceSystem));
    }

    public override void Update(float frameTime)
    {
        _fadeOutOfRangeUIWindow.StartRecording();
    }
}
