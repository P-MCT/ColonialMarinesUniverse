using Content.Shared.CMU14.Crash;
using Content.Shared.Roles;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.Server.CMU14.Crash;

/// <summary>
///     Runs a Crash round: GOVFOR's ship comes down on the planet, and its crew has to print three disks, arm a nuke
///     and lift off again while the hive hunts them.
/// </summary>
[RegisterComponent, Access(typeof(CMUCrashRuleSystem))]
public sealed partial class CMUCrashRuleComponent : Component
{
    /// <summary>Round time at which the ship hits the ground.</summary>
    [DataField]
    public TimeSpan LandingTime = TimeSpan.FromMinutes(10);

    /// <summary>How long before landing the engines give out.</summary>
    [DataField]
    public TimeSpan DescentStartup = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan DescentTravel = TimeSpan.FromSeconds(20);

    [DataField]
    public TimeSpan EvacuationStartup = TimeSpan.FromSeconds(10);

    [DataField]
    public TimeSpan EvacuationTravel = TimeSpan.FromSeconds(30);

    [DataField]
    public EntProtoId Nuke = "CMUCrashNuke";

    [DataField]
    public List<EntProtoId<CMUCrashDiskTerminalComponent>> DiskTerminals = new()
    {
        "CMUCrashDiskTerminalRed",
        "CMUCrashDiskTerminalGreen",
        "CMUCrashDiskTerminalBlue",
    };

    [DataField]
    public EntProtoId HiveCore = "HiveCoreXeno";

    [DataField]
    public TimeSpan BalanceInterval = TimeSpan.FromMinutes(2);

    /// <summary>Larva points one xeno costs. The hive is topped up until its xenos match the marines' points.</summary>
    [DataField]
    public float LarvaPointsPerXeno = 8f;

    [DataField]
    public float MarineLarvaPoints = 3.25f;

    /// <summary>Jobs that are worth a different number of larva points than a line marine.</summary>
    [DataField]
    public Dictionary<ProtoId<JobPrototype>, float> JobLarvaPoints = new();

    [DataField]
    public int MinimumXenos = 2;

    /// <summary>Once the round has run this long, the hive is worth more with every further interval.</summary>
    [DataField]
    public TimeSpan OvertimeStart = TimeSpan.FromMinutes(60);

    [DataField]
    public TimeSpan OvertimeInterval = TimeSpan.FromMinutes(10);

    [DataField]
    public float OvertimeBonus = 0.1f;

    [DataField]
    public SoundSpecifier DescentSound = new SoundPathSpecifier("/Audio/_RMC14/Announcements/ARES/dropship_emergency.ogg");

    [DataField]
    public SoundSpecifier IncomingSound = new SoundPathSpecifier("/Audio/_RMC14/Dropship/dropship_incoming.ogg");

    [DataField]
    public SoundSpecifier CrashSound = new SoundPathSpecifier("/Audio/_RMC14/Dropship/dropship_crash.ogg");

    [DataField]
    public SoundSpecifier EvacuationSound = new SoundPathSpecifier("/Audio/_RMC14/Announcements/ARES/evacuation_confirmed.ogg");

    /// <summary>What people near the crash site see coming, first to last.</summary>
    [DataField]
    public List<CMUCrashImpactWarning> ImpactWarnings = new()
    {
        new() { Before = TimeSpan.FromSeconds(28), Range = 60, Message = "cmu-crash-warning-far", MessageAbove = "cmu-crash-warning-far-above" },
        new() { Before = TimeSpan.FromSeconds(15), Range = 45, Message = "cmu-crash-warning-near", MessageAbove = "cmu-crash-warning-near-above", Shakes = 2 },
        new() { Before = TimeSpan.FromSeconds(5), Range = 30, Message = "cmu-crash-warning-last", MessageAbove = "cmu-crash-warning-last-above", Shakes = 5 },
    };

    /// <summary>When the ship hits the ground, once it is on its way down.</summary>
    public TimeSpan? ImpactAt;

    public int ImpactWarningsGiven;

    public EntityUid? Ship;

    /// <summary>The empty map the ship starts on and escapes to.</summary>
    public EntityUid? TransitMap;

    /// <summary>The backdrop of the transit map. The same one dropships fly through.</summary>
    [DataField]
    public string TransitParallax = "FastSpace";

    public EntityCoordinates? Site;

    public string SiteName = string.Empty;

    public bool Prepared;

    public bool DescentFailed;

    public TimeSpan NextBalance;

    public TimeSpan NextEndCheck;

    /// <summary>Set once a nuke has gone off. True if it went off on the planet.</summary>
    public bool? DetonatedOnPlanet;

    public MapId DetonatedMap = MapId.Nullspace;

    public TimeSpan? BlastAt;

    public EntityUid? BlastNuke;

    /// <summary>When the blast wave has had its time, and whatever is left of the planet is wiped.</summary>
    public TimeSpan? WipeAt;

    /// <summary>How the round went, settled at the moment of the blast.</summary>
    public CMUCrashOutcome? BlastOutcome;

    public bool Detonating => BlastAt != null || WipeAt != null;

    public bool Ended;
}

/// <summary>A warning to everyone close to where the ship is about to come down.</summary>
[DataDefinition]
public sealed partial class CMUCrashImpactWarning
{
    /// <summary>How long before the impact it comes.</summary>
    [DataField(required: true)]
    public TimeSpan Before;

    /// <summary>How far from the hull it reaches, in tiles.</summary>
    [DataField(required: true)]
    public float Range;

    [DataField(required: true)]
    public LocId Message;

    /// <summary>For those the ship would crush or knock down where they stand.</summary>
    [DataField(required: true)]
    public LocId MessageAbove;

    [DataField]
    public int Shakes;
}
