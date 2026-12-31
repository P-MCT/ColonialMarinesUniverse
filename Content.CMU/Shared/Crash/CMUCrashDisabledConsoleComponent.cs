using Robust.Shared.GameStates;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     A console that calls dropships, which Crash has none of. It stays dark and answers to nobody.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUCrashDisabledConsoleComponent : Component;
