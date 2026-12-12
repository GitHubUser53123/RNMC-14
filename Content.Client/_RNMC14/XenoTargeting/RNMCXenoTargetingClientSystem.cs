using Content.Client.Actions;
using Content.Client.Gameplay;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RNMC14.XenoTargeting;
using Content.Shared.Actions.Components;
using Content.Shared.Damage;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Client.State;
using Robust.Shared.Input.Binding;
using static Robust.Shared.Input.Binding.PointerInputCmdHandler;

namespace Content.Client._RNMC14.XenoTargeting;

public sealed class RNMCXenoTargetingClientSystem : EntitySystem
{
    [Dependency] private readonly IOverlayManager _overlay = default!;
    [Dependency] private readonly IStateManager _state = default!;
    [Dependency] private readonly IEyeManager _eyeManager = default!;
    [Dependency] private readonly TransformSystem _transform = default!;

    public override void Initialize()
    {
        if (!_overlay.HasOverlay<XenoTargetingOverlay>())
            _overlay.AddOverlay(new XenoTargetingOverlay());

        SubscribeLocalEvent<ActionComponent, ActionTargetAttemptEvent>(OnActionTargetAttempt,
            before: [typeof(ActionsSystem)]);
    }

    public override void Shutdown()
    {
        _overlay.RemoveOverlay<XenoTargetingOverlay>();
    }

    /// <summary>
    /// when you click it says "yo, waddup dawg, is this a valid target?" and if it says "hell nah this isn't a valid canidate" it searches for another target under yo' cursor.
    /// so if there's like, a xenonid mauling a guy you can click the guy under the xenos. or like, acid holes on walls since they're seperate entities.
    /// </summary>
    private void OnActionTargetAttempt(EntityUid uid, ActionComponent comp, ref ActionTargetAttemptEvent ev)
    {
        if (ev.Handled || ev.Input.EntityUid == EntityUid.Invalid)
            return;

        if (!TryComp<EntityTargetActionComponent>(uid, out var targetAction) ||
            targetAction.Event is not (RaiseXenoPriorityActionEvent or LowerXenoPriorityActionEvent))
        {
            return;
        }

        if (IsValidTarget(ev.Input.EntityUid))
            return;

        if (_state.CurrentState is not GameplayStateBase screen || _eyeManager.CurrentEye == null)
            return;

        var mapCoords = _transform.ToMapCoordinates(ev.Input.Coordinates);
        foreach (var candidate in screen.GetClickableEntities(mapCoords, _eyeManager.CurrentEye))
        {
            if (candidate == ev.Input.EntityUid || !IsValidTarget(candidate))
                continue;

            ev = ev with
            {
                Input = new PointerInputCmdArgs(
                    ev.Input.Session,
                    ev.Input.Coordinates,
                    ev.Input.ScreenCoordinates,
                    candidate,
                    ev.Input.State,
                    ev.Input.OriginalMessage)
            };
            return;
        }
    }

    private bool IsValidTarget(EntityUid uid)
    {
        return uid.IsValid() &&
               Exists(uid) &&
               !HasComp<XenoComponent>(uid) &&
               HasComp<DamageableComponent>(uid);
    }
}
