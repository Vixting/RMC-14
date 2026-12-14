using Content.Shared._RMC14.CCVar;
using Content.Shared.ActionBlocker;
using Content.Shared.Ghost;
using Content.Shared.Interaction;
using Robust.Shared.Configuration;
using Robust.Shared.Player;

namespace Content.Shared._RMC14.UserInterface;

public sealed partial class FadeOutOfRangeUISystem : EntitySystem
{
    [Dependency] private ActionBlockerSystem _actionBlocker = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private INetConfigurationManager _netConfig = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private EntityQuery<ActorComponent> _actorQuery;
    private EntityQuery<FadeOutOfRangeUIComponent> _fadeQuery;
    private EntityQuery<GhostComponent> _ghostQuery;
    private EntityQuery<IgnoreUIRangeComponent> _ignoreUIRangeQuery;
    private EntityQuery<TransformComponent> _transformQuery;

    public override void Initialize()
    {
        base.Initialize();

        _actorQuery = GetEntityQuery<ActorComponent>();
        _fadeQuery = GetEntityQuery<FadeOutOfRangeUIComponent>();
        _ghostQuery = GetEntityQuery<GhostComponent>();
        _ignoreUIRangeQuery = GetEntityQuery<IgnoreUIRangeComponent>();
        _transformQuery = GetEntityQuery<TransformComponent>();

        SubscribeLocalEvent<FadeOutOfRangeUIComponent, BoundUserInterfaceMessageAttempt>(OnMessageAttempt);
    }

    private void OnMessageAttempt(Entity<FadeOutOfRangeUIComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Cancelled || !AppliesTo(ent.Comp, args.UiKey))
            return;

        if (ShouldFade(args.Actor, ent))
            args.Cancel();
    }

    private static bool AppliesTo(FadeOutOfRangeUIComponent comp, Enum key)
    {
        return comp.Keys == null || comp.Keys.Contains(key);
    }

    public bool AppliesTo(EntityUid uiEnt, Enum key)
    {
        return _fadeQuery.TryComp(uiEnt, out var fade) && AppliesTo(fade, key);
    }

    public bool ShouldFade(EntityUid user, Entity<FadeOutOfRangeUIComponent> ent)
    {
        if (_ghostQuery.HasComp(user) || !IsEnabledFor(user))
            return false;

        return !IsInInteractRange(user, ent) || !_actionBlocker.CanInteract(user, ent.Owner);
    }

    private bool IsInInteractRange(EntityUid user, Entity<FadeOutOfRangeUIComponent> ent)
    {
        if (BypassesRange(user, ent))
            return true;

        return _interaction.InRangeAndAccessible(user, ent.Owner, ent.Comp.InteractRange);
    }

    public bool TryCheckCloseRange(EntityUid uiEnt, Enum key, Entity<TransformComponent> actor, out bool inRange)
    {
        inRange = false;
        if (!_fadeQuery.TryComp(uiEnt, out var fade) || !AppliesTo(fade, key) || !IsEnabledFor(actor))
            return false;

        inRange = fade.CloseRange <= 0 ||
                  BypassesRange(actor, uiEnt) ||
                  _transform.InRange(uiEnt, (actor.Owner, actor.Comp), fade.CloseRange);
        return true;
    }

    private bool IsEnabledFor(EntityUid user)
    {
        return !_actorQuery.TryComp(user, out var actor) ||
               _netConfig.GetClientCVar(actor.PlayerSession.Channel, RMCCVars.RMCFadeOutOfRangeUI);
    }

    private bool BypassesRange(EntityUid user, EntityUid uiEnt)
    {
        if (user == uiEnt || _ignoreUIRangeQuery.HasComp(user))
            return true;

        return _transformQuery.TryComp(uiEnt, out var xform) && xform.ParentUid == user;
    }
}
