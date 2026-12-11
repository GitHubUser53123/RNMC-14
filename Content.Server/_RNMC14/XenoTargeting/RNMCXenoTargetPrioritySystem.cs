using Content.Server.Destructible;
using Content.Shared._RMC14.Admin.AdminGhost;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Acid;
using Content.Shared._RNMC14.XenoTargeting;
using Content.Shared.Actions;
using Content.Shared.Damage;
using Content.Shared.Mobs;
using Content.Shared.NPC.Components;
using Content.Shared.NPC.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Server._RNMC14.XenoTargeting;

public sealed class RNMCXenoTargetPrioritySystem : EntitySystem
{
    [Dependency] private readonly SharedActionsSystem _actions = default!;
    [Dependency] private readonly IPrototypeManager _proto = default!;
    [Dependency] private readonly DestructibleSystem _destructible = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RMCAdminGhostComponent, ComponentStartup>(OnAdminGhostStartup);
        SubscribeLocalEvent<RMCAdminGhostComponent, RaiseXenoPriorityActionEvent>(OnRaiseXenoPriority);
        SubscribeLocalEvent<RMCAdminGhostComponent, LowerXenoPriorityActionEvent>(OnLowerXenoPriority);
        SubscribeLocalEvent<DamageableComponent, MobStateChangedEvent>(OnTargetMobStateChanged);
        SubscribeLocalEvent<DamageableComponent, DamageChangedEvent>(OnTargetDamageChanged);
        SubscribeLocalEvent<XenoAcidHoleWallComponent, XenoAcidHoleCreatedEvent>(OnTargetHoleCreated);
    }

    private void OnTargetHoleCreated(EntityUid uid, XenoAcidHoleWallComponent comp, XenoAcidHoleCreatedEvent args)
    {
        ClearRaisedPriority(uid);
    }

    private void OnTargetMobStateChanged(EntityUid uid, DamageableComponent comp, MobStateChangedEvent args)
    {
        if (args.NewMobState != MobState.Dead)
            return;

        ClearRaisedPriority(uid);
    }

    private void OnTargetDamageChanged(EntityUid uid, DamageableComponent comp, DamageChangedEvent args)
    {
        if (!HasComp<XenoPriorityTargetComponent>(uid) && !HasComp<XenoForcedTargetComponent>(uid))
            return;

        if (!TryComp<DestructibleComponent>(uid, out var destructible))
            return;

        if (comp.TotalDamage < _destructible.DestroyedAt(uid, destructible))
            return;

        ClearRaisedPriority(uid);
    }

    private void ClearRaisedPriority(EntityUid uid)
    {
        RemComp<XenoPriorityTargetComponent>(uid);
        RemComp<XenoForcedTargetComponent>(uid);
    }

    private void OnAdminGhostStartup(EntityUid uid, RMCAdminGhostComponent comp, ComponentStartup args)
    {
        var actionComp = EnsureComp<RNMCXenoPriorityActionComponent>(uid);
        _actions.AddAction(uid, ref actionComp.RaiseXenoPriorityEntity, actionComp.RaiseXenoPriority);
        _actions.AddAction(uid, ref actionComp.LowerXenoPriorityEntity, actionComp.LowerXenoPriority);
    }

    private void OnRaiseXenoPriority(EntityUid uid, RMCAdminGhostComponent comp, RaiseXenoPriorityActionEvent args)
    {
        args.Handled = true;

        var target = args.Target;
        if (!Exists(target) || HasComp<XenoComponent>(target) || !HasComp<DamageableComponent>(target))
            return;

        RemComp<XenoIgnoredTargetComponent>(target);

        if (HasComp<XenoPriorityTargetComponent>(target) || HasComp<XenoForcedTargetComponent>(target))
        {
            RemComp<XenoPriorityTargetComponent>(target);
            RemComp<XenoForcedTargetComponent>(target);
            return;
        }

        if (IsNormallyTargeted(target))
            EnsureComp<XenoPriorityTargetComponent>(target);
        else
            EnsureComp<XenoForcedTargetComponent>(target);
    }

    private void OnLowerXenoPriority(EntityUid uid, RMCAdminGhostComponent comp, LowerXenoPriorityActionEvent args)
    {
        args.Handled = true;

        var target = args.Target;
        if (!Exists(target) || HasComp<XenoComponent>(target) || !HasComp<DamageableComponent>(target))
            return;

        if (HasComp<XenoIgnoredTargetComponent>(target))
        {
            RemComp<XenoIgnoredTargetComponent>(target);
            return;
        }

        if (HasComp<XenoForcedTargetComponent>(target) || !IsNormallyTargeted(target))
            return;

        RemComp<XenoPriorityTargetComponent>(target);
        EnsureComp<XenoIgnoredTargetComponent>(target);
    }

    private bool IsNormallyTargeted(EntityUid target)
    {
        if (!TryComp<NpcFactionMemberComponent>(target, out var member))
            return false;

        var xenoFaction = _proto.Index<NpcFactionPrototype>("RMCXeno");
        foreach (var faction in member.Factions)
        {
            if (xenoFaction.Hostile.Contains(faction))
                return true;
        }

        return false;
    }
}
