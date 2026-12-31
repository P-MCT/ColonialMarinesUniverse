using System.Diagnostics.CodeAnalysis;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

// ReSharper disable CheckNamespace
namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    private const string CrashGamemode = "CMUCrash";
    private const string CrashParentGamemode = "DistressSignal";

    // Crash's Field Commander stands in for the Executive Officer.
    private static readonly ProtoId<JobPrototype> CrashParentCommander = "AU14JobGOVFORAdjutant";
    private static readonly ProtoId<JobPrototype> CrashCommander = "CMUJobGOVFORFieldCommander";

    /// <summary>These have no rows on the Crash tab. They always follow the Distress Signal ones.</summary>
    private static readonly ProtoId<JobPrototype>[] CrashThreatJobs = ["AU14JobThreatLeader", "AU14JobThreatMember"];

    /// <summary>
    ///     A gamemode's own job priorities. Crash is a Distress Signal submode, so it follows that tab until the player
    ///     sets up its own crew roles, and always for the threat's roles.
    /// </summary>
    private bool TryGetGamemodeJobPriorities(
        string gamemode,
        [NotNullWhen(true)] out Dictionary<ProtoId<JobPrototype>, JobPriority>? priorities)
    {
        if (gamemode != CrashGamemode)
            return _gamemodeJobPriorities.TryGetValue(gamemode, out priorities);

        var parent = _gamemodeJobPriorities.GetValueOrDefault(CrashParentGamemode) ?? _jobPriorities;
        if (_gamemodeJobPriorities.TryGetValue(gamemode, out var own))
        {
            priorities = WithParentThreatJobs(own, parent);
            return true;
        }

        priorities = new(parent);
        if (priorities.Remove(CrashParentCommander, out var priority))
            priorities[CrashCommander] = priority;

        return true;
    }

    private static Dictionary<ProtoId<JobPrototype>, JobPriority> WithParentThreatJobs(
        Dictionary<ProtoId<JobPrototype>, JobPriority> own,
        Dictionary<ProtoId<JobPrototype>, JobPriority> parent)
    {
        var priorities = new Dictionary<ProtoId<JobPrototype>, JobPriority>(own);
        foreach (var job in CrashThreatJobs)
        {
            priorities.Remove(job);
        }

        // Only one job can be high, and the one picked for Crash itself wins.
        var hasHigh = priorities.ContainsValue(JobPriority.High);
        foreach (var job in CrashThreatJobs)
        {
            if (parent.TryGetValue(job, out var priority))
                priorities[job] = hasHigh && priority == JobPriority.High ? JobPriority.Medium : priority;
        }

        return priorities;
    }

    /// <summary>What a gamemode's own priorities start out as.</summary>
    private Dictionary<ProtoId<JobPrototype>, JobPriority> GetInheritedJobPriorities(string gamemode)
        => TryGetGamemodeJobPriorities(gamemode, out var priorities) ? priorities : new();
}
