using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     The flight console that lifts a crashed ship off the planet again.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUCrashEvacuationConsoleComponent : Component;

[Serializable, NetSerializable]
public sealed record CMUCrashEvacuationConfirmEvent(NetEntity User);
