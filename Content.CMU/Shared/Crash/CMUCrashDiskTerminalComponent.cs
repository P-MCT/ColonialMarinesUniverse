using Content.Shared.DoAfter;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.TypeSerializers.Implementations.Custom;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     Decrypts and prints one authentication disk. Each segment has to be started by hand, and losing power
///     throws away the segment that was running.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState, AutoGenerateComponentPause]
public sealed partial class CMUCrashDiskTerminalComponent : Component
{
    [DataField(required: true), AutoNetworkedField]
    public EntProtoId<CMUCrashDiskComponent> Disk;

    [DataField, AutoNetworkedField]
    public int Segments = 5;

    [DataField, AutoNetworkedField]
    public int CompletedSegments;

    /// <summary>Whether anyone has run it before. The hive is told the first time.</summary>
    [DataField]
    public bool Started;

    /// <summary>Whether it has printed a disk before. Only the first one is announced.</summary>
    [DataField]
    public bool Printed;

    [DataField]
    public TimeSpan SegmentDuration = TimeSpan.FromSeconds(90);

    [DataField]
    public TimeSpan StartDelay = TimeSpan.FromSeconds(15);

    [DataField]
    public TimeSpan PrintDelay = TimeSpan.FromSeconds(15);

    /// <summary>
    ///     Cleared by the Crash rule for a terminal that had to be placed where the planet has no APC.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool RequiresPower = true;

    /// <summary>When the running segment finishes, if one is running.</summary>
    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoNetworkedField, AutoPausedField]
    public TimeSpan? SegmentEndsAt;

    [DataField(customTypeSerializer: typeof(TimeOffsetSerializer)), AutoPausedField]
    public TimeSpan NextChatter;

    [DataField]
    public TimeSpan ChatterInterval = TimeSpan.FromSeconds(20);

    [DataField]
    public int ChatterLines = 8;

    [DataField]
    public SoundSpecifier SegmentSound = new SoundPathSpecifier("/Audio/Machines/twobeep.ogg");
}

[Serializable, NetSerializable]
public sealed partial class CMUCrashDiskSegmentDoAfterEvent : SimpleDoAfterEvent;

[Serializable, NetSerializable]
public sealed partial class CMUCrashDiskPrintDoAfterEvent : SimpleDoAfterEvent;
