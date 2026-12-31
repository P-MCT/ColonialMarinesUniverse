using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     The ship GOVFOR rides into a Crash round. Its outer doors stay sealed until it is on the ground.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(SharedCMUCrashShipSystem))]
public sealed partial class CMUCrashShipComponent : Component
{
    [DataField, AutoNetworkedField]
    public CMUCrashShipState State = CMUCrashShipState.InTransit;

    /// <summary>The doors people leave through, by pod door id. Inner bulkheads have buttons of their own.</summary>
    [DataField]
    public HashSet<string> OuterDoors = new()
    {
        "cmu-crash-port",
        "cmu-crash-starboard",
        "cmu-crash-aft",
    };

    /// <summary>Everything destructible this close to the ship is gone after a crash, in tiles.</summary>
    [DataField]
    public float DestructionRadius = 6f;

    /// <summary>How far from the ship a crash still damages walls and breaks windows, in tiles.</summary>
    [DataField]
    public float DamageRadius = 20f;

    /// <summary>What dropships sound like in flight.</summary>
    [DataField]
    public SoundSpecifier FlightSound = new SoundPathSpecifier("/Audio/Effects/Shuttle/hyperspace_progress.ogg")
    {
        Params = AudioParams.Default.AddVolume(-3f).WithLoop(true),
    };

    public EntityUid? FlightStream;

    /// <summary>Marks the middle of the ship on the tactical map for as long as it is on the ground.</summary>
    [DataField]
    public EntProtoId MapMarker = "CMUCrashShipMapMarker";

    public EntityUid? MapMarkerEntity;
}

public enum CMUCrashShipState : byte
{
    InTransit,
    Descending,
    Landed,
    Evacuating,
    Evacuated,
}
