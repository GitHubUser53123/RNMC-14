using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared._RNMC14.XenoTargeting;

[RegisterComponent, NetworkedComponent]
[AutoGenerateComponentState(true)]
public sealed partial class RNMCXenoPriorityActionComponent : Component
{
    [DataField]
    public EntProtoId RaiseXenoPriority = "ActionRaiseXenoPriority";

    [DataField, AutoNetworkedField]
    public EntityUid? RaiseXenoPriorityEntity;

    [DataField]
    public EntProtoId LowerXenoPriority = "ActionXenoLowerPriority";

    [DataField, AutoNetworkedField]
    public EntityUid? LowerXenoPriorityEntity;
}
