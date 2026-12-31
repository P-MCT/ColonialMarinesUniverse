using Robust.Shared.GameStates;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     One of the three authentication disks a Crash nuke needs.
/// </summary>
[RegisterComponent, NetworkedComponent]
public sealed partial class CMUCrashDiskComponent : Component
{
    [DataField(required: true)]
    public CMUCrashDiskColor Color;
}

public enum CMUCrashDiskColor : byte
{
    Red,
    Green,
    Blue,
}
