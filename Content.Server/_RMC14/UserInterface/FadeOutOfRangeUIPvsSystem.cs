using Content.Shared._RMC14.UserInterface;
using Robust.Server.GameStates;
using Robust.Shared.Player;

namespace Content.Server._RMC14.UserInterface;

public sealed partial class FadeOutOfRangeUIPvsSystem : EntitySystem
{
    [Dependency] private FadeOutOfRangeUISystem _fadeOutOfRangeUI = default!;
    [Dependency] private PvsOverrideSystem _pvsOverride = default!;

    private readonly Dictionary<(EntityUid Ui, EntityUid Actor), PvsOverride> _overrides = new();

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<FadeOutOfRangeUIComponent, BoundUIOpenedEvent>(OnOpened);
        SubscribeLocalEvent<FadeOutOfRangeUIComponent, BoundUIClosedEvent>(OnClosed);
    }

    public override void Shutdown()
    {
        base.Shutdown();
        _overrides.Clear();
    }

    private void OnOpened(Entity<FadeOutOfRangeUIComponent> ent, ref BoundUIOpenedEvent args)
    {
        if (!_fadeOutOfRangeUI.AppliesTo(ent, args.UiKey) ||
            !TryComp(args.Actor, out ActorComponent? actor))
        {
            return;
        }

        var key = (ent.Owner, args.Actor);
        if (!_overrides.TryGetValue(key, out var pvsOverride))
        {
            pvsOverride = new PvsOverride(actor.PlayerSession);
            _overrides[key] = pvsOverride;
            _pvsOverride.AddSessionOverride(ent, actor.PlayerSession);
        }

        pvsOverride.Keys.Add(args.UiKey);
    }

    private void OnClosed(Entity<FadeOutOfRangeUIComponent> ent, ref BoundUIClosedEvent args)
    {
        var key = (ent.Owner, args.Actor);
        if (!_overrides.TryGetValue(key, out var pvsOverride))
            return;

        pvsOverride.Keys.Remove(args.UiKey);
        if (pvsOverride.Keys.Count > 0)
            return;

        _overrides.Remove(key);
        if (!TerminatingOrDeleted(ent))
            _pvsOverride.RemoveSessionOverride(ent, pvsOverride.Session);
    }

    private sealed class PvsOverride(ICommonSession session)
    {
        public readonly ICommonSession Session = session;
        public readonly HashSet<Enum> Keys = new();
    }
}
