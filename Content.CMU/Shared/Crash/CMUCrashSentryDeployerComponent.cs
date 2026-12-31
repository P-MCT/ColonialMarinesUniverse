using Content.Shared.NPC.Prototypes;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     A sentry deployer aboard the Crash ship. Its own faction can use it as soon as the ship is down.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(CMUCrashSentryDeployerSystem))]
public sealed partial class CMUCrashSentryDeployerComponent : Component
{
    [DataField]
    public ProtoId<NpcFactionPrototype> Faction = "GOVFOR";
}
