using System.Linq;
using System.Numerics;
using Content.Client._RMC14.Camera;
using Content.Client._RMC14.UserInterface;
using Content.Client.Chemistry.UI;
using Content.Client.UserInterface.ControlExtensions;
using Content.IntegrationTests.Tests.Interaction;
using Content.Shared._RMC14.Camera;
using Content.Shared.Chemistry;
using Content.Shared.FixedPoint;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests._RMC14.UserInterface;

public sealed class FadeOutOfRangeUITest : InteractionTest
{
    private const string FadingMachineId = "RMCFadeOutOfRangeUITestMachine";
    private const string PlainMachineId = "RMCFadeOutOfRangeUITestPlainMachine";
    private const string PopOutMachineId = "RMCFadeOutOfRangeUITestPopOutMachine";

    [TestPrototypes]
    private const string TestPrototypes = $@"
- type: entity
  id: {PlainMachineId}
  components:
  - type: Transform
    anchored: true
  - type: ActivatableUI
    key: enum.TransferAmountUiKey.Key
  - type: UserInterface
    interfaces:
      enum.TransferAmountUiKey.Key:
        type: TransferAmountBoundUserInterface

- type: entity
  parent: {PlainMachineId}
  id: {FadingMachineId}
  components:
  - type: FadeOutOfRangeUI
    closeRange: 5

- type: entity
  id: {PopOutMachineId}
  components:
  - type: Transform
    anchored: true
  - type: ActivatableUI
    key: enum.RMCCameraUiKey.Key
  - type: FadeOutOfRangeUI
    closeRange: 5
  - type: UserInterface
    interfaces:
      enum.RMCCameraUiKey.Key:
        type: RMCCameraBui
";

    [Test]
    public async Task FollowUpWindowsFadeWithTheirUI()
    {
        await SpawnTarget(FadingMachineId);
        await Activate();
        await RunTicks(5);

        DefaultWindow followUp = default!;
        Button followUpButton = default!;
        DefaultWindow unrelated = default!;
        await Client.WaitPost(() =>
        {
            unrelated = new DefaultWindow();
            unrelated.OpenCentered();

            UiMan.ControlFocused = GetWindow().ApplyButton;
            followUp = new DefaultWindow();
            followUpButton = new Button { Text = "Test", MinSize = new Vector2(50, 30) };
            followUp.Contents.AddChild(followUpButton);
            followUp.OpenCentered();
            UiMan.ControlFocused = null;
        });

        await RunTicks(2);
        Assert.That(await IsClickable(followUpButton), Is.True);

        await MovePlayerAwayFromTarget(3);
        Assert.That(followUp.Modulate.A, Is.EqualTo(0.4f).Within(0.01f));
        Assert.That(await IsClickable(followUpButton), Is.False, "Follow-up window clickable outside interact range");
        Assert.That(unrelated.Modulate.A, Is.EqualTo(1f), "Unrelated window faded");

        await MovePlayerAwayFromTarget(1);
        Assert.That(followUp.Modulate.A, Is.EqualTo(1f));
        Assert.That(await IsClickable(followUpButton), Is.True);

        await Client.WaitPost(() => followUp.Close());
        await RunTicks(2);
        await MovePlayerAwayFromTarget(3);
        Assert.That(followUp.Modulate.A, Is.EqualTo(1f), "Closed follow-up window kept fading");
    }

    [Test]
    public async Task PoppedOutWindowFadesAndBlocks()
    {
        await SpawnTarget(PopOutMachineId);
        await Activate();
        await RunTicks(5);

        var window = UiMan.WindowRoot.Children.OfType<RMCCameraWindow>().Single();
        var popOut = window.GetControlOfType<Button>().First(button => button.Text == "Pop Out");
        await ClickControl(popOut);
        await RunTicks(5);

        Assert.That(window.PoppedOutContents, Is.Not.Null);
        Assert.That(IsUiOpen(RMCCameraUiKey.Key), Is.True);
        Assert.That(await IsPoppedOutContentBlocked(window), Is.False);

        await MovePlayerAwayFromTarget(3);
        Assert.That(window.PoppedOutContents!.Modulate.A, Is.EqualTo(0.4f).Within(0.01f));
        Assert.That(await IsPoppedOutContentBlocked(window), Is.True, "Popped out window clickable outside interact range");

        await MovePlayerAwayFromTarget(1);
        Assert.That(window.PoppedOutContents.Modulate.A, Is.EqualTo(1f));
        Assert.That(await IsPoppedOutContentBlocked(window), Is.False);
    }

    [Test]
    public async Task FadesInsteadOfClosingOutOfRange()
    {
        await SpawnTarget(FadingMachineId);
        await Activate();
        await RunTicks(5);

        Assert.That(IsUiOpen(TransferAmountUiKey.Key), Is.True);
        Assert.That(TryGetBui(TransferAmountUiKey.Key, out _), Is.True);
        Assert.That(await CanSendMessage(), Is.True);
        Assert.That(await GetWindowOpacity(), Is.EqualTo(1f));
        Assert.That(await IsApplyButtonClickable(), Is.True);

        await Client.WaitPost(() => GetWindow().AmountLineEdit.GrabKeyboardFocus());
        await MovePlayerAwayFromTarget(3);
        Assert.That(IsUiOpen(TransferAmountUiKey.Key), Is.True, "UI closed inside its close range");
        Assert.That(TryGetBui(TransferAmountUiKey.Key, out _), Is.True);
        Assert.That(await CanSendMessage(), Is.False, "UI message allowed outside interact range");
        Assert.That(await GetWindowOpacity(), Is.EqualTo(0.4f).Within(0.01f));
        Assert.That(await IsApplyButtonClickable(), Is.False, "UI controls clickable outside interact range");
        Assert.That(UiMan.KeyboardFocused, Is.Null, "Keyboard focus kept outside interact range");

        await MovePlayerAwayFromTarget(1);
        Assert.That(await CanSendMessage(), Is.True);
        Assert.That(await GetWindowOpacity(), Is.EqualTo(1f));
        Assert.That(await IsApplyButtonClickable(), Is.True);

        await MovePlayerAwayFromTarget(3);
        await MovePlayerAwayFromTarget(7);
        Assert.That(IsUiOpen(TransferAmountUiKey.Key), Is.False, "UI stayed open past its close range");
        Assert.That(TryGetBui(TransferAmountUiKey.Key, out _, shouldSucceed: false), Is.False);
    }

    [Test]
    public async Task ClosesOutOfRangeWithoutComponent()
    {
        await SpawnTarget(PlainMachineId);
        await Activate();
        await RunTicks(5);
        Assert.That(IsUiOpen(TransferAmountUiKey.Key), Is.True);

        await MovePlayerAwayFromTarget(3);
        Assert.That(IsUiOpen(TransferAmountUiKey.Key), Is.False);
    }

    private async Task MovePlayerAwayFromTarget(float distance)
    {
        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetCoordinates(TargetCoords).Offset(new Vector2(-distance, 0));
            Transform.SetCoordinates(SPlayer, coords);
        });

        await RunTicks(15);
    }

    private async Task<bool> CanSendMessage()
    {
        var cancelled = true;
        await Server.WaitPost(() =>
        {
            var target = STarget!.Value;
            var message = new TransferAmountSetValueMessage(FixedPoint2.New(5));
            var attempt = new BoundUserInterfaceMessageAttempt(SPlayer, target, TransferAmountUiKey.Key, message);
            SEntMan.EventBus.RaiseLocalEvent(target, ref attempt);
            cancelled = attempt.Cancelled;
        });

        return !cancelled;
    }

    private TransferAmountWindow GetWindow()
    {
        return UiMan.WindowRoot.Children.OfType<TransferAmountWindow>().Single();
    }

    private async Task<float> GetWindowOpacity()
    {
        var opacity = -1f;
        await Client.WaitPost(() => opacity = GetWindow().Modulate.A);
        return opacity;
    }

    private async Task<bool> IsApplyButtonClickable()
    {
        return await IsClickable(GetWindow().ApplyButton);
    }

    private async Task<bool> IsClickable(Control control)
    {
        var clickable = false;
        await Client.WaitPost(() =>
        {
            var coords = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
            clickable = UiMan.MouseGetControl(coords) == control;
        });

        return clickable;
    }

    private async Task<bool> IsPoppedOutContentBlocked(RMCPopOutWindow window)
    {
        var blocked = false;
        await Client.WaitPost(() =>
        {
            var panel = window.PoppedOutContents!;
            var coords = new ScreenCoordinates(panel.GlobalPixelPosition + panel.PixelSize / 2, panel.Window?.Id ?? default);
            var hit = UiMan.MouseGetControl(coords);
            blocked = hit != null && hit.Parent == panel && hit != panel.GetChild(0);
        });

        return blocked;
    }
}
