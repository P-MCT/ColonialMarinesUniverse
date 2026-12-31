using Content.Shared.CMU14.util;
using Content.Shared.Roles;
using Robust.Shared.Prototypes;

// ReSharper disable CheckNamespace
namespace Content.Client.Lobby.UI;

public sealed partial class HumanoidProfileEditor
{
    private static readonly ProtoId<JobScalePrototype> CrashRoster = "CMUCrashScale";

    /// <summary>The Executive Officer's stand-in, which no other mode offers.</summary>
    private static readonly ProtoId<JobPrototype> CrashOnlyJob = "CMUJobGOVFORFieldCommander";

    private readonly HashSet<string> _crashJobs = new();

    /// <summary>
    ///     Reads the Crash crew from its scaling table, so the page follows the YAML.
    /// </summary>
    private void LoadCrashJobs()
    {
        _crashJobs.Clear();
        if (_prototypeManager.TryIndex(CrashRoster, out var roster))
            _crashJobs.UnionWith(roster.Jobs.Keys);
    }

    private bool IsCrashJob(JobPrototype job)
        => _crashJobs.Contains(job.ID);
}
