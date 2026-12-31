using System.Linq;
using System.Numerics;
using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Server.CMU14.Threats;
using Content.Server.CMU14.Threats.Rules;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Rules;
using Content.Server._RMC14.Announce;
using Content.Server._RMC14.Marines;
using Content.Shared.CMU14.Crash;
using Content.Shared.CMU14.ZLevels.Core.EntitySystems;
using Content.Shared.Database;
using Content.Shared.GameTicking.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Parallax;
using Content.Shared.Shuttles.Components;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Rules;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Hive;
using Robust.Server.Audio;
using Robust.Shared.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Crash;

/// <summary>
///     Runs a Crash round. This file has the flight, the landing and the way back up; the hive's side is in
///     CMUCrashRuleSystem.Hive.cs, the nuke and how the round ends in CMUCrashRuleSystem.Ending.cs.
/// </summary>
public sealed partial class CMUCrashRuleSystem : GameRuleSystem<CMUCrashRuleComponent>
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private GameTicker _gameTicker = default!;
    [Dependency] private SharedMapSystem _map = default!;
    [Dependency] private MarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private CMUCrashImpactSystem _impact = default!;
    [Dependency] private CMUCrashNukeSystem _crashNuke = default!;
    [Dependency] private CMUCrashPlacementSystem _placement = default!;
    [Dependency] private RMCPlanetSystem _planet = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CMUCrashShipSystem _ship = default!;
    [Dependency] private CMUCrashDiskTerminalSystem _terminal = default!;
    [Dependency] private ThreatRuleHelper _threatRules = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private XenoAnnounceSystem _xenoAnnounce = default!;
    [Dependency] private XenoEvolutionSystem _xenoEvolution = default!;
    [Dependency] private SharedXenoHiveSystem _hive = default!;
    [Dependency] private CMUSharedZLevelsSystem _zLevels = default!;

    private const string Govfor = "govfor";

    /// <summary>The hive deploys in the first moments of the round, and the site has to keep away from it.</summary>
    private static readonly TimeSpan PrepareAt = TimeSpan.FromSeconds(15);

    /// <summary>How long the sound of the blast builds up before it goes off.</summary>
    private static readonly TimeSpan BlastDelay = TimeSpan.FromSeconds(4);

    /// <summary>How long the blast wave spreads before it takes whoever is left and the round ends.</summary>
    private static readonly TimeSpan BlastDuration = TimeSpan.FromSeconds(10);

    /// <summary>How many people the end of the blast burns each tick.</summary>
    private const int AshPerTick = 5;

    /// <summary>Whether the round is over depends on every marine, so it is not worked out every tick.</summary>
    private static readonly TimeSpan EndCheckInterval = TimeSpan.FromSeconds(1);

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ThreatDeployedEvent>(OnThreatDeployed);
        SubscribeLocalEvent<CMUCrashShipArrivedEvent>(OnShipArrived);
        SubscribeLocalEvent<CMUCrashEvacuationPromptEvent>(OnEvacuationPrompt);
        SubscribeLocalEvent<CMUCrashEvacuationRequestedEvent>(OnEvacuationRequested);
        SubscribeLocalEvent<CMUCrashDiskTerminalStartedEvent>(OnTerminalStarted);
        SubscribeLocalEvent<CMUCrashDiskPrintedEvent>(OnDiskPrinted);
        SubscribeLocalEvent<CMUCrashNukeArmedEvent>(OnNukeArmed);
        SubscribeLocalEvent<CMUCrashNukeDisarmedEvent>(OnNukeDisarmed);
        SubscribeLocalEvent<CMUCrashNukeWarningEvent>(OnNukeWarning);
        SubscribeLocalEvent<CMUCrashNukeDetonatedEvent>(OnNukeDetonated);
    }

    private bool TryGetRule(out Entity<CMUCrashRuleComponent> rule)
    {
        var query = QueryActiveRules();
        while (query.MoveNext(out var uid, out _, out var comp, out _))
        {
            rule = (uid, comp);
            return true;
        }

        rule = default;
        return false;
    }

    protected override void ActiveTick(EntityUid uid, CMUCrashRuleComponent component, GameRuleComponent gameRule, float frameTime)
    {
        base.ActiveTick(uid, component, gameRule, frameTime);

        if (component.Ended || _gameTicker.RunLevel != GameRunLevel.InRound)
            return;

        var rule = new Entity<CMUCrashRuleComponent>(uid, component);
        var duration = _gameTicker.RoundDuration();
        if (component.Ship == null)
            FindShip(rule);

        if (!component.Prepared)
        {
            if (duration < PrepareAt)
                return;

            component.Prepared = true;
            Prepare(rule);
        }

        if (component.BlastAt is { } blast)
        {
            if (_timing.CurTime >= blast)
                Detonate(rule);

            return;
        }

        if (component.WipeAt is { } wipe)
        {
            if (_timing.CurTime >= wipe)
                Wipe(rule);

            return;
        }

        if (TryGetShip(rule, out var ship) && ship.Comp.State == CMUCrashShipState.InTransit && !component.DescentFailed &&
            duration >= component.LandingTime - component.DescentStartup - component.DescentTravel)
            Descend(rule, ship);

        WarnOfImpact(rule);

        if (duration >= component.NextBalance)
        {
            component.NextBalance = duration + component.BalanceInterval;
            BalanceHive(rule, duration);
        }

        if (_timing.CurTime < component.NextEndCheck)
            return;

        component.NextEndCheck = _timing.CurTime + EndCheckInterval;
        if (GetOutcome(rule) is { } outcome)
            End(rule, outcome);
    }

    private bool TryGetShip(Entity<CMUCrashRuleComponent> rule, out Entity<CMUCrashShipComponent> ship)
    {
        ship = default;
        if (rule.Comp.Ship is not { } uid || !TryComp(uid, out CMUCrashShipComponent? comp))
            return false;

        ship = (uid, comp);
        return true;
    }

    private void FindShip(Entity<CMUCrashRuleComponent> rule)
    {
        var ships = EntityQueryEnumerator<CMUCrashShipComponent, TransformComponent>();
        if (!ships.MoveNext(out var ship, out var comp, out var xform))
            return;

        rule.Comp.Ship = ship;
        _ship.StartFlightSound((ship, comp));
        rule.Comp.TransitMap = xform.MapUid;

        // The ship is under way from the start of the round, not only while it is in FTL.
        foreach (var level in _ship.GetDecks(ship).Select(deck => Transform(deck).MapUid).OfType<EntityUid>().ToArray())
        {
            var parallax = EnsureComp<ParallaxComponent>(level);
            parallax.Parallax = rule.Comp.TransitParallax;
            parallax.TravelVelocity = new Vector2(0, FTLMapComponent.TravelSpeed);
            Dirty(level, parallax);
        }
    }

    private void Prepare(Entity<CMUCrashRuleComponent> rule)
    {
        rule.Comp.NextBalance = _gameTicker.RoundDuration() + rule.Comp.BalanceInterval;
        DisableDropshipConsoles();
        if (!TryGetShip(rule, out var ship))
        {
            rule.Comp.DescentFailed = true;
            AlertAdmins("cmu-crash-admin-no-ship");
            return;
        }

        if (!_placement.TryFindSite(ship, out var site))
        {
            rule.Comp.DescentFailed = true;
            AlertAdmins("cmu-crash-admin-no-site");
            return;
        }

        rule.Comp.Site = site.Target;
        rule.Comp.SiteName = site.Name;
        _adminLog.Add(LogType.CMUCrash, LogImpact.Low, $"Picked {site.Name} as the crash site of {ship.Owner:ship}");

        // Nothing the crash destroys may hold an objective.
        SpawnObjectives(rule, site, site.Footprint.Enlarged((int) MathF.Ceiling(ship.Comp.DestructionRadius) + 1));

        AnnounceToMarines(Loc.GetString("cmu-crash-announce-briefing",
            ("minutes", (int) Math.Ceiling((rule.Comp.LandingTime - _gameTicker.RoundDuration()).TotalMinutes))));
        _xenoAnnounce.AnnounceQueenMother(Loc.GetString("cmu-crash-announce-hive-briefing"));
    }

    /// <summary>There are no dropships to call, on the ship or on the planet.</summary>
    private void DisableDropshipConsoles()
    {
        var consoles = EntityQueryEnumerator<DropshipTerminalComponent>();
        while (consoles.MoveNext(out var uid, out _))
        {
            EnsureComp<CMUCrashDisabledConsoleComponent>(uid);
        }
    }

    private void SpawnObjectives(
        Entity<CMUCrashRuleComponent> rule,
        CrashSite site,
        Box2i footprint)
    {
        var planet = site.Planet;
        var terminals = rule.Comp.DiskTerminals;
        var tiles = site.Map.FindObjectives(terminals.Count + 1, footprint, site.Hives, _random);
        if (tiles.Count < terminals.Count + 1)
        {
            AlertAdmins("cmu-crash-admin-no-objectives");
            return;
        }

        for (var i = 0; i < terminals.Count; i++)
        {
            var terminal = Spawn(terminals[i], _map.GridTileToLocal(planet, planet, tiles[i]));
            if ((site.Map[tiles[i]] & CrashTile.Wired) == 0 && TryComp(terminal, out CMUCrashDiskTerminalComponent? comp))
                _terminal.SetRequiresPower((terminal, comp), false);

            LogPlacement(terminal);
        }

        LogPlacement(Spawn(rule.Comp.Nuke, _map.GridTileToLocal(planet, planet, tiles[^1])));
    }

    private void LogPlacement(EntityUid objective)
        => _adminLog.Add(LogType.CMUCrash, LogImpact.Low, $"Placed {objective:objective} at {_placement.DescribeLocation(objective)}");

    /// <summary>The round cannot be finished without help, so say so where someone will see it.</summary>
    private void AlertAdmins(LocId problem)
    {
        var message = Loc.GetString(problem);
        Log.Error(message);
        _adminLog.Add(LogType.CMUCrash, LogImpact.High, $"{message}");
        _chat.SendAdminAlert(message);
    }

    private void AnnounceToMarines(string message, SoundSpecifier? sound = null)
        => _marineAnnounce.AnnounceARES(null, message, sound, Govfor);

    /// <summary>
    ///     Starts the descent now, or as soon as the crash site is picked if the round has only just begun.
    /// </summary>
    /// <param name="message">What happens next, or why nothing does.</param>
    public bool TryLandNow(out string message)
    {
        if (!TryGetRule(out var rule) || rule.Comp.Ended || _gameTicker.RunLevel != GameRunLevel.InRound)
        {
            message = Loc.GetString("cmu-crash-land-command-no-round");
            return false;
        }

        if (rule.Comp.Prepared)
        {
            if (!TryGetShip(rule, out var ship))
            {
                message = Loc.GetString("cmu-crash-admin-no-ship");
                return false;
            }

            if (ship.Comp.State != CMUCrashShipState.InTransit)
            {
                message = Loc.GetString("cmu-crash-land-command-not-in-flight");
                return false;
            }

            if (rule.Comp.Site == null)
            {
                message = Loc.GetString("cmu-crash-admin-no-site");
                return false;
            }
        }

        // The next tick takes it from here, also if an earlier attempt failed.
        var now = _gameTicker.RoundDuration();
        var start = rule.Comp.Prepared || now > PrepareAt ? now : PrepareAt;
        rule.Comp.DescentFailed = false;
        rule.Comp.LandingTime = start + rule.Comp.DescentStartup + rule.Comp.DescentTravel;
        message = Loc.GetString("cmu-crash-land-command-success", ("seconds", (int) Math.Ceiling((rule.Comp.LandingTime - now).TotalSeconds)));
        return true;
    }

    private void Descend(Entity<CMUCrashRuleComponent> rule, Entity<CMUCrashShipComponent> ship)
    {
        if (rule.Comp.Site is not { } target ||
            !_ship.TryFly(ship, target, CMUCrashShipState.Descending, rule.Comp.DescentStartup, rule.Comp.DescentTravel))
        {
            rule.Comp.DescentFailed = true;
            AlertAdmins("cmu-crash-admin-no-descent");
            return;
        }

        _adminLog.Add(LogType.CMUCrash, LogImpact.Medium, $"{ship.Owner:ship} began its descent to {rule.Comp.SiteName}");
        rule.Comp.ImpactAt = _timing.CurTime + rule.Comp.DescentStartup + rule.Comp.DescentTravel;
        AnnounceToMarines(Loc.GetString("cmu-crash-announce-descent"), rule.Comp.DescentSound);
        _xenoAnnounce.AnnounceQueenMother(Loc.GetString("cmu-crash-announce-hive-descent", ("location", rule.Comp.SiteName)));
        _audio.PlayGlobal(rule.Comp.IncomingSound, GetPlanetFilter(), true);
    }

    /// <summary>Tells whoever is near the crash site to run, more urgently the closer the ship is.</summary>
    private void WarnOfImpact(Entity<CMUCrashRuleComponent> rule)
    {
        if (rule.Comp.ImpactAt is not { } impact || rule.Comp.Site is not { } site ||
            rule.Comp.ImpactWarningsGiven >= rule.Comp.ImpactWarnings.Count || !TryGetShip(rule, out var ship))
            return;

        var warning = rule.Comp.ImpactWarnings[rule.Comp.ImpactWarningsGiven];
        if (_timing.CurTime < impact - warning.Before)
            return;

        rule.Comp.ImpactWarningsGiven++;
        _impact.Warn(ship, _transform.ToMapCoordinates(site), warning);
    }

    /// <summary>Everyone on any level of the planet.</summary>
    private Filter GetPlanetFilter()
        => Filter.Empty().AddWhereAttachedEntity(uid => _planet.IsOnPlanetLevel(Transform(uid)));

    private void OnShipArrived(ref CMUCrashShipArrivedEvent args)
    {
        if (!TryGetRule(out var rule) || rule.Comp.Ship != args.Ship.Owner)
            return;

        if (args.Ship.Comp.State != CMUCrashShipState.Landed)
            return;

        _adminLog.Add(LogType.CMUCrash, LogImpact.Medium, $"{args.Ship.Owner:ship} crash landed at {rule.Comp.SiteName}");

        // The planet filter includes the passengers, who are standing on it now.
        _audio.PlayGlobal(rule.Comp.CrashSound, GetPlanetFilter(), true);
        _impact.Crash(args.Ship);
        var weedKiller = _impact.DisperseWeedKiller(args.Ship);

        var terminals = new List<string>();
        var query = EntityQueryEnumerator<CMUCrashDiskTerminalComponent>();
        while (query.MoveNext(out var uid, out var terminal))
        {
            // The ship may have come down on whatever powered it.
            if (terminal.RequiresPower && !_placement.CanBePowered(uid))
                _terminal.SetRequiresPower((uid, terminal), false);

            terminals.Add(Loc.GetString("cmu-crash-announce-landed-item", ("name", uid), ("location", _placement.DescribeLocation(uid))));
        }

        var nukes = EntityQueryEnumerator<CMUCrashNukeComponent>();
        while (nukes.MoveNext(out var uid, out _))
        {
            terminals.Add(Loc.GetString("cmu-crash-announce-landed-item", ("name", uid), ("location", _placement.DescribeLocation(uid))));
        }

        AnnounceToMarines(Loc.GetString("cmu-crash-announce-landed",
            ("location", rule.Comp.SiteName),
            ("weedkiller", (int) weedKiller.TotalMinutes),
            ("objectives", string.Join('\n', terminals))));
    }

    private void OnEvacuationPrompt(ref CMUCrashEvacuationPromptEvent args)
    {
        if (!_crashNuke.IsAnyArmed())
            args.Message = "cmu-crash-console-confirm-early";
    }

    private void OnEvacuationRequested(ref CMUCrashEvacuationRequestedEvent args)
    {
        if (!TryGetRule(out var rule) || rule.Comp.Detonating || rule.Comp.TransitMap is not { } transit ||
            !Exists(transit))
            return;

        if (!_ship.TryFly(args.Ship, new EntityCoordinates(transit, Vector2.Zero), CMUCrashShipState.Evacuating,
                rule.Comp.EvacuationStartup, rule.Comp.EvacuationTravel))
            return;

        // Leaving without the nuke armed throws the round away, so the admins online hear of it at once.
        var armed = _crashNuke.IsAnyArmed();
        var (aboard, ashore) = CountMarines(rule);
        _adminLog.Add(LogType.CMUCrash, armed ? LogImpact.High : LogImpact.Extreme,
            $"{args.User:player} launched {args.Ship.Owner:ship} {(armed ? "with the nuke armed" : "WITHOUT the nuke armed")}: {aboard} living marines aboard, {ashore} left behind");

        AnnounceToMarines(Loc.GetString("cmu-crash-announce-evacuation",
                ("ship", args.Ship),
                ("seconds", (int) rule.Comp.EvacuationStartup.TotalSeconds)),
            rule.Comp.EvacuationSound);
        _xenoAnnounce.AnnounceQueenMother(Loc.GetString("cmu-crash-announce-hive-evacuation"));
    }

    private void OnDiskPrinted(ref CMUCrashDiskPrintedEvent args)
    {
        var location = _placement.DescribeLocation(args.Terminal);
        _adminLog.Add(LogType.CMUCrash, args.Reprint ? LogImpact.Low : LogImpact.Medium,
            $"{args.User:player} {(args.Reprint ? "reprinted" : "printed")} {args.Disk:disk} at {args.Terminal:terminal}, {location}");
        if (args.Reprint || !TryGetRule(out _))
            return;

        AnnounceToMarines(Loc.GetString("cmu-crash-announce-disk", ("disk", args.Disk), ("location", location)));
    }
}
