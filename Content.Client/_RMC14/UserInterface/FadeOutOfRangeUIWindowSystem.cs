using Content.Client.UserInterface.Controls;
using Content.Shared._RMC14.UserInterface;
using Content.Shared.ActionBlocker;
using Content.Shared.Ghost;
using Robust.Client.Player;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.CustomControls;

namespace Content.Client._RMC14.UserInterface;

public sealed partial class FadeOutOfRangeUIWindowSystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private FadeOutOfRangeUISystem _fadeOutOfRangeUI = default!;
    [Dependency] private IPlayerManager _player = default!;
    [Dependency] private IUserInterfaceManager _ui = default!;

    private readonly List<BaseWindow> _addedWindows = new();
    private readonly HashSet<BoundUserInterface> _openBefore = new();
    private readonly List<BoundUserInterface> _openAfter = new();
    private readonly Dictionary<BoundUserInterface, FadingUI> _fading = new();
    private readonly List<BoundUserInterface> _toRemove = new();
    private bool _recording;

    public override void Initialize()
    {
        UpdatesAfter.Add(typeof(SharedUserInterfaceSystem));
        _ui.WindowRoot.OnChildAdded += OnWindowAdded;
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _ui.WindowRoot.OnChildAdded -= OnWindowAdded;
        _fading.Clear();
    }

    private void OnWindowAdded(Control control)
    {
        if (control is not BaseWindow window)
            return;

        if (_recording)
        {
            _addedWindows.Add(window);
            return;
        }

        if ((FindOwner(_ui.ControlFocused) ?? FindOwner(_ui.KeyboardFocused)) is not { } fading)
            return;

        foreach (var existing in fading.Windows)
        {
            if (existing.Window == window)
                return;
        }

        fading.Windows.Add(new FadingWindow(window, true));
    }

    public void StartRecording()
    {
        _recording = true;
        _addedWindows.Clear();
        _openBefore.Clear();

        if (_player.LocalEntity is { } player)
            CollectOpenUIs(player, _openBefore);
    }

    public override void Update(float frameTime)
    {
        if (!_recording)
            return;

        _recording = false;
        if (_addedWindows.Count == 0)
            return;

        try
        {
            if (_player.LocalEntity is not { } player)
                return;

            _openAfter.Clear();
            CollectOpenUIs(player, _openAfter);

            BoundUserInterface? opened = null;
            foreach (var bui in _openAfter)
            {
                if (_openBefore.Contains(bui))
                    continue;

                if (opened != null)
                    return;

                opened = bui;
            }

            if (opened == null || !_fadeOutOfRangeUI.AppliesTo(opened.Owner, opened.UiKey))
                return;

            var fading = new FadingUI();
            foreach (var window in _addedWindows)
            {
                fading.Windows.Add(new FadingWindow(window, false));
            }

            _fading[opened] = fading;
        }
        finally
        {
            _addedWindows.Clear();
            _openBefore.Clear();
            _openAfter.Clear();
        }
    }

    public override void FrameUpdate(float frameTime)
    {
        if (_fading.Count == 0)
            return;

        var player = _player.LocalEntity;
        foreach (var (bui, fading) in _fading)
        {
            if (!IsStillOpen(bui) || !TryComp(bui.Owner, out FadeOutOfRangeUIComponent? fade))
            {
                _toRemove.Add(bui);
                continue;
            }

            RemoveClosedFollowUps(fading);

            var faded = player != null && ShouldFade(player.Value, (bui.Owner, fade));
            var target = faded ? fade.FadedOpacity : 1f;
            if (fading.Opacity != target)
            {
                var fadeSeconds = (float) fade.FadeTime.TotalSeconds;
                var step = fadeSeconds > 0 ? frameTime * MathF.Abs(1f - fade.FadedOpacity) / fadeSeconds : 1f;
                fading.Opacity = target > fading.Opacity
                    ? MathF.Min(target, fading.Opacity + step)
                    : MathF.Max(target, fading.Opacity - step);
            }

            foreach (var window in fading.Windows)
            {
                SetBlocked(window, faded);
                ApplyOpacity(window, fading.Opacity);
            }
        }

        foreach (var bui in _toRemove)
        {
            if (!_fading.Remove(bui, out var fading))
                continue;

            foreach (var window in fading.Windows)
            {
                Restore(window);
            }
        }

        _toRemove.Clear();
    }

    private bool ShouldFade(EntityUid player, Entity<FadeOutOfRangeUIComponent> ent)
    {
        if (HasComp<GhostComponent>(player))
            return false;

        return !_fadeOutOfRangeUI.IsInInteractRange(player, ent) ||
               !_actionBlocker.CanInteract(player, ent.Owner);
    }

    private bool IsStillOpen(BoundUserInterface bui)
    {
        return TryComp(bui.Owner, out UserInterfaceComponent? ui) &&
               ui.ClientOpenInterfaces.TryGetValue(bui.UiKey, out var current) &&
               current == bui;
    }

    private void CollectOpenUIs(EntityUid player, ICollection<BoundUserInterface> into)
    {
        if (!TryComp(player, out UserInterfaceUserComponent? user))
            return;

        foreach (var (uiEnt, keys) in user.OpenInterfaces)
        {
            if (!TryComp(uiEnt, out UserInterfaceComponent? ui))
                continue;

            foreach (var key in keys)
            {
                if (ui.ClientOpenInterfaces.TryGetValue(key, out var bui) && bui.IsOpened)
                    into.Add(bui);
            }
        }
    }

    private FadingUI? FindOwner(Control? control)
    {
        for (var ancestor = control; ancestor != null; ancestor = ancestor.Parent)
        {
            foreach (var fading in _fading.Values)
            {
                foreach (var window in fading.Windows)
                {
                    if (GetContentArea(window.Window) == ancestor)
                        return fading;
                }
            }
        }

        return null;
    }

    private void RemoveClosedFollowUps(FadingUI fading)
    {
        for (var i = fading.Windows.Count - 1; i >= 0; i--)
        {
            var window = fading.Windows[i];
            if (!window.FollowUp || IsShown(window.Window))
                continue;

            Restore(window);
            fading.Windows.RemoveAt(i);
        }
    }

    private static bool IsShown(BaseWindow window)
    {
        if (window.Disposed)
            return false;

        return window.IsOpen || window is RMCPopOutWindow { PoppedOutContents: not null };
    }

    private static Control? GetContentArea(BaseWindow window)
    {
        return window switch
        {
            RMCPopOutWindow { PoppedOutContents: { } poppedOut } => poppedOut,
            DefaultWindow defaultWindow => defaultWindow.Contents,
            FancyWindow fancyWindow => fancyWindow.ContentsContainer,
            _ => null,
        };
    }

    private static Control GetFadeTarget(BaseWindow window)
    {
        return window is RMCPopOutWindow { PoppedOutContents: { } poppedOut } ? poppedOut : window;
    }

    private void SetBlocked(FadingWindow window, bool blocked)
    {
        if (window.Blocker is { Disposed: true })
            window.Blocker = null;

        var content = GetContentArea(window.Window);
        if (!blocked || content == null || content.Disposed)
        {
            window.Blocker?.Orphan();
            window.Blocker = null;
            return;
        }

        window.Blocker ??= new Control { MouseFilter = Control.MouseFilterMode.Stop };
        if (window.Blocker.Parent != content)
        {
            window.Blocker.Orphan();
            content.AddChild(window.Blocker);
            ReleaseKeyboardFocusWithin(content);
        }
        else if (window.Blocker.GetPositionInParent() != content.ChildCount - 1)
        {
            window.Blocker.SetPositionInParent(content.ChildCount - 1);
        }
    }

    private static void ApplyOpacity(FadingWindow window, float opacity)
    {
        var target = GetFadeTarget(window.Window);
        if (target != window.FadeTarget)
        {
            RestoreOpacity(window);
            window.FadeTarget = target;
            window.FadeTargetModulate = target.Modulate;
        }

        if (window.AppliedOpacity == opacity || target.Disposed)
            return;

        var modulate = window.FadeTargetModulate;
        target.Modulate = modulate.WithAlpha(modulate.A * opacity);
        window.AppliedOpacity = opacity;
    }

    private static void RestoreOpacity(FadingWindow window)
    {
        if (window.FadeTarget is { Disposed: false } target && window.AppliedOpacity != 1f)
            target.Modulate = window.FadeTargetModulate;

        window.AppliedOpacity = 1f;
    }

    private void Restore(FadingWindow window)
    {
        SetBlocked(window, false);
        RestoreOpacity(window);
    }

    private void ReleaseKeyboardFocusWithin(Control content)
    {
        for (var control = _ui.KeyboardFocused; control != null; control = control.Parent)
        {
            if (control != content)
                continue;

            _ui.ReleaseKeyboardFocus();
            return;
        }
    }

    private sealed class FadingUI
    {
        public readonly List<FadingWindow> Windows = new();
        public float Opacity = 1f;
    }

    private sealed class FadingWindow(BaseWindow window, bool followUp)
    {
        public readonly BaseWindow Window = window;
        public readonly bool FollowUp = followUp;
        public Control? Blocker;
        public Control? FadeTarget;
        public Color FadeTargetModulate;
        public float AppliedOpacity = 1f;
    }
}
