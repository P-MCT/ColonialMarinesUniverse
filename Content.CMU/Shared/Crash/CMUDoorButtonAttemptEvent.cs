namespace Content.Shared.CMU14.Crash;

/// <summary>
///     Raised on a door button before it toggles its linked doors. A system that cancels it tells the user why.
/// </summary>
[ByRefEvent]
public record struct CMUDoorButtonAttemptEvent(EntityUid User, bool Cancelled = false);
