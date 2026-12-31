using Robust.Shared.GameStates;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     A door button on a <see cref="CMUCrashShipComponent"/> grid that is locked out while the ship is flying.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(SharedCMUCrashShipSystem))]
public sealed partial class CMUCrashDoorButtonComponent : Component;
