using System.Linq;
using Content.Server.CMU14.Threats;
using Content.Shared.Coordinates.Helpers;
using Content.Shared.Database;
using Content.Shared.Mobs.Components;
using Content.Shared._RMC14.Roles;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;

namespace Content.Server.CMU14.Crash;

public sealed partial class CMUCrashRuleSystem
{
    private void OnThreatDeployed(ref ThreatDeployedEvent args)
    {
        if (!TryGetRule(out var rule))
            return;

        // The hive has no build-up time in Crash, so its first larva can pick a caste straight away.
        foreach (var member in args.Members)
        {
            if (TryComp(member, out XenoEvolutionComponent? evolution))
                _xenoEvolution.SetPoints((member, evolution), evolution.Max);
        }

        foreach (var leader in args.Leaders)
        {
            if (_hive.GetHive(leader) is not { } hive || _hive.HasHiveCore(hive))
                continue;

            var core = Spawn(rule.Comp.HiveCore, _transform.GetMoverCoordinates(leader).SnapToGrid(EntityManager));
            _hive.SetHive(core, hive);
        }
    }

    private void BalanceHive(Entity<CMUCrashRuleComponent> rule, TimeSpan duration)
    {
        var xenos = 0;
        Entity<HiveComponent>? found = null;
        var query = EntityQueryEnumerator<XenoComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var xeno, out _))
        {
            if (!xeno.CountedInSlots || _mobState.IsDead(uid) || _hive.GetHive(uid) is not { } hive)
                continue;

            found ??= hive;
            if (found.Value.Owner == hive.Owner)
                xenos++;
        }

        if (found == null)
        {
            var hives = EntityQueryEnumerator<HiveComponent>();
            while (hives.MoveNext(out var uid, out var comp))
            {
                var candidate = new Entity<HiveComponent>(uid, comp);
                if (_hive.HasHiveCore(candidate))
                    found = candidate;
            }
        }

        if (found is not { } target)
            return;

        var marines = GetLivingMarines().ToList();
        var points = marines.Sum(marine => GetLarvaPoints(rule, marine));
        points *= CMUCrashBalance.GetOvertimeMultiplier(duration, rule.Comp.OvertimeStart, rule.Comp.OvertimeInterval, rule.Comp.OvertimeBonus);
        var owed = CMUCrashBalance.GetOwedLarva(points, rule.Comp.LarvaPointsPerXeno, xenos + target.Comp.BurrowedLarva, rule.Comp.MinimumXenos);
        if (owed <= 0 || !target.Comp.BurrowedLarvaEnabled)
            return;

        _adminLog.Add(LogType.CMUCrash, LogImpact.Low,
            $"Gave {target.Owner:hive} {owed} burrowed larva: {marines.Count} marines against {xenos} xenos and {target.Comp.BurrowedLarva} larva already waiting");
        _hive.ChangeBurrowedLarva(target, owed);
    }

    private float GetLarvaPoints(Entity<CMUCrashRuleComponent> rule, EntityUid marine)
        => TryComp(marine, out OriginalRoleComponent? role) && role.Job is { } job &&
            rule.Comp.JobLarvaPoints.TryGetValue(job, out var points)
                ? points
                : rule.Comp.MarineLarvaPoints;
}
