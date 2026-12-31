using Content.Shared._RMC14.Xenonids;
using Content.Shared.Movement.Pulling.Events;

namespace Content.Shared.CMU14.Crash;

/// <summary>
///     Keeps the hive from dragging the nuke somewhere the marines can never reach.
/// </summary>
public sealed partial class CMUCrashNukePullSystem : EntitySystem
{
    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCrashNukeComponent, PullAttemptEvent>(OnPullAttempt);
    }

    private void OnPullAttempt(Entity<CMUCrashNukeComponent> ent, ref PullAttemptEvent args)
    {
        if (args.PulledUid == ent.Owner && HasComp<XenoComponent>(args.PullerUid))
            args.Cancelled = true;
    }
}
