using Content.Shared.Ghost;
using Content.Shared.Interaction;

namespace Content.Shared._RMC14.UserInterface;

public sealed partial class FadeOutOfRangeUISystem : EntitySystem
{
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private SharedTransformSystem _transform = default!;

    private EntityQuery<FadeOutOfRangeUIComponent> _fadeQuery;
    private EntityQuery<GhostComponent> _ghostQuery;
    private EntityQuery<IgnoreUIRangeComponent> _ignoreUIRangeQuery;
    private EntityQuery<TransformComponent> _transformQuery;

    public override void Initialize()
    {
        _fadeQuery = GetEntityQuery<FadeOutOfRangeUIComponent>();
        _ghostQuery = GetEntityQuery<GhostComponent>();
        _ignoreUIRangeQuery = GetEntityQuery<IgnoreUIRangeComponent>();
        _transformQuery = GetEntityQuery<TransformComponent>();

        SubscribeLocalEvent<FadeOutOfRangeUIComponent, BoundUserInterfaceMessageAttempt>(OnMessageAttempt);
    }

    private void OnMessageAttempt(Entity<FadeOutOfRangeUIComponent> ent, ref BoundUserInterfaceMessageAttempt args)
    {
        if (args.Cancelled ||
            !AppliesTo(ent.Comp, args.UiKey) ||
            _ghostQuery.HasComp(args.Actor))
        {
            return;
        }

        if (!IsInInteractRange(args.Actor, ent))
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

    public bool IsInInteractRange(EntityUid user, Entity<FadeOutOfRangeUIComponent> ent)
    {
        if (user == ent.Owner || _ignoreUIRangeQuery.HasComp(user))
            return true;

        if (_transformQuery.TryComp(ent, out var xform) && xform.ParentUid == user)
            return true;

        return _interaction.InRangeAndAccessible(user, ent.Owner, ent.Comp.InteractRange);
    }

    public bool TryCheckCloseRange(EntityUid uiEnt, Enum key, Entity<TransformComponent> actor, out bool inRange)
    {
        inRange = false;
        if (!_fadeQuery.TryComp(uiEnt, out var fade) || !AppliesTo(fade, key))
            return false;

        inRange = fade.CloseRange <= 0 ||
                  _transform.InRange(uiEnt, (actor.Owner, actor.Comp), fade.CloseRange);
        return true;
    }
}
