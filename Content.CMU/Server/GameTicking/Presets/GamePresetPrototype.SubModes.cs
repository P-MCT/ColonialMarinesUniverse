using Content.Shared.Maps;
using Content.Shared.CMU14.Threats;
using Robust.Shared.Prototypes;

// ReSharper disable CheckNamespace
namespace Content.Server.GameTicking.Presets;

public sealed partial class GamePresetPrototype
{
    /// <summary>
    ///     Presets to choose from in a second vote after this one wins the mode vote. List the preset itself to keep it
    ///     as one of the choices.
    /// </summary>
    [DataField]
    public List<ProtoId<GamePresetPrototype>> SubModes = new();

    /// <summary>What this preset is called in a submode vote. Defaults to its name.</summary>
    [DataField]
    public LocId? SubModeName;

    /// <summary>
    ///     GOVFOR flies one of these, whatever its platoon offers. They are voted on after the platoon, and the first
    ///     is used if no vote ran.
    /// </summary>
    [DataField]
    public List<ProtoId<GameMapPrototype>> GovforShips = new();

    /// <summary>The threat this preset always runs, whatever the planet offers.</summary>
    [DataField]
    public ProtoId<ThreatPrototype>? ForcedThreat;

    /// <summary>How long the dead wait before they can join again from the lobby. Null if they can't.</summary>
    [DataField]
    public TimeSpan? RespawnDelay;
}
