using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     The nuclear device GOVFOR has to arm to win a Crash round. Takes all three disks.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentPause]
public sealed partial class CMUCrashNukeComponent : Component
{
    public const string DiskContainerId = "cmu_crash_nuke_disks";

    /// <summary>How long the countdown runs once armed. Nobody can change it in the round.</summary>
    [DataField]
    public TimeSpan Timer = TimeSpan.FromMinutes(8);

    [DataField]
    public bool Safety = true;

    /// <summary>When the armed device goes off, if it is armed.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan? DetonatesAt;

    /// <summary>The countdown has run out. The blast follows a moment later, and nothing can stop it any more.</summary>
    [DataField]
    public bool Detonated;

    [DataField]
    public TimeSpan DeployDelay = TimeSpan.FromSeconds(3);

    [DataField]
    public TimeSpan DefuseDelay = TimeSpan.FromSeconds(15);

    /// <summary>Remaining times that are called out to both sides, longest first.</summary>
    [DataField]
    public List<TimeSpan> Warnings = new()
    {
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(1),
        TimeSpan.FromSeconds(30),
        TimeSpan.FromSeconds(10),
    };

    /// <summary>How many of <see cref="Warnings"/> are already out for this countdown.</summary>
    [DataField]
    public int WarningsGiven;

    /// <summary>Played to both sides when the device is armed.</summary>
    [DataField]
    public SoundSpecifier ArmSound = new SoundPathSpecifier("/Audio/Announcements/war.ogg");

    [DataField]
    public SoundSpecifier PressSound = new SoundPathSpecifier("/Audio/Machines/Nuke/general_beep.ogg");

    [DataField]
    public SoundSpecifier ConfirmSound = new SoundPathSpecifier("/Audio/Machines/Nuke/confirm_beep.ogg");

    [DataField]
    public SoundSpecifier DenySound = new SoundPathSpecifier("/Audio/Machines/Nuke/angry_beep.ogg");

    /// <summary>These three match the upstream nuclear fission explosive.</summary>
    [DataField]
    public float TotalIntensity = 5000000f;

    [DataField]
    public float IntensitySlope = 5f;

    [DataField]
    public float MaxIntensity = 100f;

    /// <summary>A countdown as minutes and seconds.</summary>
    public static string FormatTime(TimeSpan time)
        => time < TimeSpan.Zero ? "0:00" : $"{(int) time.TotalMinutes}:{time.Seconds:00}";
}

[Serializable, NetSerializable]
public enum CMUCrashNukeUiKey : byte
{
    Key,
}

[Serializable, NetSerializable]
public enum CMUCrashNukeVisuals : byte
{
    Deployed,
    Unsafe,
    Armed,
}

[Serializable, NetSerializable]
public sealed class CMUCrashNukeBuiState(
    List<CMUCrashDiskColor> disks,
    bool safety,
    bool deployed,
    TimeSpan timer,
    TimeSpan? detonatesAt) : BoundUserInterfaceState
{
    public readonly List<CMUCrashDiskColor> Disks = disks;
    public readonly bool Safety = safety;
    public readonly bool Deployed = deployed;
    public readonly TimeSpan Timer = timer;
    public readonly TimeSpan? DetonatesAt = detonatesAt;
}

[Serializable, NetSerializable]
public sealed class CMUCrashNukeToggleSafetyMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class CMUCrashNukeToggleDeployMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class CMUCrashNukeToggleArmedMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed class CMUCrashNukeEjectDisksMsg : BoundUserInterfaceMessage;

[Serializable, NetSerializable]
public sealed partial class CMUCrashNukeDeployDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CMUCrashNukeDefuseDoAfterEvent : SimpleDoAfterEvent;
