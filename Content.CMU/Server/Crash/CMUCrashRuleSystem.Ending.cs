using System.Linq;
using Content.Server.CMU14.Threats.Rules;
using Content.Shared.CMU14.Crash;
using Content.Shared.Database;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Components;
using Content.Shared._RMC14.Intel.Tech;
using Content.Shared._RMC14.Xenonids;
using Robust.Shared.Player;

namespace Content.Server.CMU14.Crash;

public sealed partial class CMUCrashRuleSystem
{
    private void OnTerminalStarted(ref CMUCrashDiskTerminalStartedEvent args)
    {
        if (TryGetRule(out _))
            _xenoAnnounce.AnnounceQueenMother(Loc.GetString("cmu-crash-announce-hive-terminal", ("location", _placement.DescribeLocation(args.Terminal))));
    }

    private void OnNukeArmed(ref CMUCrashNukeArmedEvent args)
    {
        if (!TryGetRule(out _))
            return;

        var location = _placement.DescribeLocation(args.Nuke);
        var time = CMUCrashNukeComponent.FormatTime(args.Nuke.Comp.Timer);
        AnnounceToMarines(Loc.GetString("cmu-crash-announce-armed", ("location", location), ("time", time)),
            args.Nuke.Comp.ArmSound);
        _xenoAnnounce.AnnounceQueenMother(Loc.GetString("cmu-crash-announce-hive-armed", ("location", location), ("time", time)));

        // The announcement already plays it to the marines.
        _audio.PlayGlobal(args.Nuke.Comp.ArmSound, Filter.Empty().AddWhereAttachedEntity(HasComp<XenoComponent>), true);
    }

    private void OnNukeDisarmed(ref CMUCrashNukeDisarmedEvent args)
    {
        if (!TryGetRule(out _))
            return;

        AnnounceToMarines(Loc.GetString("cmu-crash-announce-disarmed"));
        _xenoAnnounce.AnnounceQueenMother(Loc.GetString("cmu-crash-announce-hive-disarmed"));
    }

    private void OnNukeWarning(ref CMUCrashNukeWarningEvent args)
    {
        if (!TryGetRule(out _))
            return;

        var time = CMUCrashNukeComponent.FormatTime(args.Remaining);
        AnnounceToMarines(Loc.GetString("cmu-crash-announce-countdown", ("time", time)));
        _xenoAnnounce.AnnounceQueenMother(Loc.GetString("cmu-crash-announce-hive-countdown", ("time", time)));
    }

    private void OnNukeDetonated(ref CMUCrashNukeDetonatedEvent args)
    {
        if (!TryGetRule(out var rule) || rule.Comp.Detonating || rule.Comp.Ended)
            return;

        var xform = Transform(args.Nuke);
        rule.Comp.DetonatedOnPlanet = _planet.IsOnPlanetLevel(xform) && !_ship.TryGetShip(args.Nuke, out _);
        rule.Comp.DetonatedMap = xform.MapID;
        rule.Comp.BlastNuke = args.Nuke;
        LogDetonation(rule, args.Nuke);
        rule.Comp.BlastAt = _timing.CurTime + BlastDelay;
        RaiseLocalEvent(new RMCNukeAudioEvent());
    }

    private void LogDetonation(Entity<CMUCrashRuleComponent> rule, EntityUid nuke)
    {
        var (aboard, ashore) = CountMarines(rule);
        var xenos = 0;
        var query = EntityQueryEnumerator<XenoComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out _, out _))
        {
            if (!_mobState.IsDead(uid))
                xenos++;
        }

        _adminLog.Add(LogType.CMUCrash, LogImpact.High,
            $"{nuke:nuke} detonated at {_placement.DescribeLocation(nuke)}: {ashore} living marines off the ship, {aboard} aboard it, {xenos} living xenos");
    }

    /// <summary>The living marines on the ship and off it.</summary>
    private (int Aboard, int Ashore) CountMarines(Entity<CMUCrashRuleComponent> rule)
    {
        var marines = GetLivingMarines().ToList();
        var aboard = TryGetShip(rule, out var ship) ? marines.Count(marine => _ship.IsAboard(marine, ship)) : 0;
        return (aboard, marines.Count - aboard);
    }

    private void Detonate(Entity<CMUCrashRuleComponent> rule)
    {
        rule.Comp.BlastAt = null;
        rule.Comp.WipeAt = _timing.CurTime + BlastDuration;

        // Settle the result first: the blast deletes the people and the ship it is judged on.
        rule.Comp.BlastOutcome = GetOutcome(rule);
        if (TryComp(rule.Comp.BlastNuke, out CMUCrashNukeComponent? nuke))
            _crashNuke.Explode((rule.Comp.BlastNuke.Value, nuke));
    }

    /// <summary>Burns whoever the blast wave missed, a few every tick, and ends the round once nobody is left.</summary>
    private void Wipe(Entity<CMUCrashRuleComponent> rule)
    {
        if (_map.TryGetMap(rule.Comp.DetonatedMap, out var map))
        {
            var levels = _zLevels.GetAllNetworkMaps(map.Value).Select(level => Transform(level).MapID).ToHashSet();
            levels.Add(rule.Comp.DetonatedMap);
            if (!_crashNuke.AshMobs(levels, AshPerTick))
                return;
        }

        rule.Comp.WipeAt = null;
        if (rule.Comp.BlastOutcome is { } outcome)
            End(rule, outcome);
    }

    private CMUCrashOutcome? GetOutcome(Entity<CMUCrashRuleComponent> rule)
    {
        var detonated = rule.Comp.DetonatedOnPlanet;
        var marines = GetLivingMarines().ToList();
        if (!TryGetShip(rule, out var ship))
            return CMUCrashOutcomes.Resolve(rule.Comp.Ship != null, false, marines.Count > 0, false, _crashNuke.IsAnyArmed(), detonated);

        // Nobody has lost while the ship is still in the air.
        var state = ship.Comp.State;
        if (state == CMUCrashShipState.Evacuating && detonated == null)
            return null;

        // A blast while the ship is already climbing away still counts as a clean escape.
        var escaped = state == CMUCrashShipState.Evacuated ||
            state == CMUCrashShipState.Evacuating && !_planet.IsOnPlanetLevel(Transform(ship));

        return CMUCrashOutcomes.Resolve(
            state is not (CMUCrashShipState.InTransit or CMUCrashShipState.Descending),
            escaped,
            marines.Count > 0,
            marines.Any(marine => _ship.IsAboard(marine, ship)),
            _crashNuke.IsAnyArmed(),
            detonated);
    }

    private void End(Entity<CMUCrashRuleComponent> rule, CMUCrashOutcome outcome)
    {
        rule.Comp.Ended = true;
        _adminLog.Add(LogType.CMUCrash, LogImpact.High,
            $"Crash ended after {CMUCrashNukeComponent.FormatTime(_gameTicker.RoundDuration())}: {outcome}");
        _gameTicker.EndRound(Loc.GetString(outcome switch
        {
            CMUCrashOutcome.MarineMajor => "cmu-crash-end-marine-major",
            CMUCrashOutcome.MarineMinor => "cmu-crash-end-marine-minor",
            CMUCrashOutcome.XenoMinor => "cmu-crash-end-xeno-minor",
            _ => "cmu-crash-end-xeno-major",
        }));
    }

    private IEnumerable<EntityUid> GetLivingMarines()
    {
        var query = EntityQueryEnumerator<NpcFactionMemberComponent, MobStateComponent>();
        while (query.MoveNext(out var uid, out var faction, out var mob))
        {
            if (ThreatRuleHelper.HasFaction(faction, Govfor) && !_threatRules.IsExcludedFromVictory(uid, mob) &&
                !_threatRules.IsEliminated(uid, mob))
                yield return uid;
        }
    }
}
