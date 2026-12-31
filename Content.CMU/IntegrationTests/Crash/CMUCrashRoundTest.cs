#pragma warning disable RA0002 // Shorten the flight and the countdown so a whole round fits in a test.

using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Fixtures;
using Content.Server.Administration.Logs;
using Content.Server.CMU14.Crash;
using Content.Server.CMU14.Round;
using Content.Server.CMU14.Threats;
using Content.Server._RMC14.Dropship.Utility;
using Content.Server.GameTicking;
using Content.Server.Spawners.Components;
using Content.Server.Station.Systems;
using Content.Shared._RMC14.Doors;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared._RMC14.Marines.Squads;
using Content.Shared._RMC14.Power;
using Content.Shared._RMC14.Roles;
using Content.Shared._RMC14.Sentry;
using Content.Shared._RMC14.Synth;
using Content.Shared._RMC14.TacticalMap;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Evolution;
using Content.Shared._RMC14.Xenonids.Construction;
using Content.Shared.Access.Systems;
using Content.Shared.CCVar;
using Content.Shared.CMU14.Crash;
using Content.Shared.CMU14.Dropship.Cas;
using Content.Shared.CMU14.Radio;
using Content.Shared.CMU14.Threats;
using Content.Shared.Database;
using Content.Shared.Doors.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Mobs.Components;
using Content.Shared.NPC.Components;
using Content.Shared.Parallax;
using Content.Shared.Physics;
using Content.Shared.Roles;
using Content.Shared.Shuttles.Components;
using Content.Shared.Shuttles.Systems;
using Content.Shared.SSDIndicator;
using Content.Shared.UserInterface;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Physics.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Crash;

/// <summary>
///     Plays whole Crash rounds on a real planet.
/// </summary>
[TestFixture]
[NonParallelizable]
[TestOf(typeof(CMUCrashRuleSystem))]
public sealed class CMUCrashRoundTest : GameTest
{
    private const string Planet = "CMUPlanetLV624";
    private const string ShipId = "CMUCrashCanterbury";
    private static readonly ProtoId<ThreatPrototype> Threat = "CMUCrashXenoThreat";

    public override PoolSettings PoolSettings => new()
    {
        InLobby = true,
        AdminLogsEnabled = true,
        // A finished round leaves a nuked planet and round-end state behind.
        Fresh = true,
        Destructive = true,
    };

    private GameTicker Ticker => Server.System<GameTicker>();

    private Entity<CMUCrashShipComponent> Ship
    {
        get
        {
            var ship = SEntMan.EntityQuery<CMUCrashShipComponent>().Single();
            return (ship.Owner, ship);
        }
    }

    private CMUCrashRuleComponent Rule => SEntMan.EntityQuery<CMUCrashRuleComponent>().Single();

    private Entity<CMUCrashNukeComponent> Nuke
    {
        get
        {
            var nuke = SEntMan.EntityQuery<CMUCrashNukeComponent>().Single();
            return (nuke.Owner, nuke);
        }
    }

    private EntityUid _marine;
    private EntityUid _nearWeeds;
    private EntityUid _farWeeds;

    /// <summary>Every one of these is in the round's Crash admin logs.</summary>
    private async Task AssertLogged(params string[] expected)
    {
        var logs = new List<string>();
        await foreach (var message in Server.ResolveDependency<IAdminLogManager>()
                           .CurrentRoundMessages(new LogFilter { Types = [LogType.CMUCrash], Limit = 1000 }))
        {
            logs.Add(message);
        }

        foreach (var text in expected)
            Assert.That(logs, Has.Some.Contains(text));
    }

    /// <summary>The admin command answers right away, and the next tick starts the descent.</summary>
    private void LandByCommand()
    {
        Server.ConsoleHost.ExecuteCommand("crashland");
        Assert.That(Rule.LandingTime, Is.LessThan(TimeSpan.FromMinutes(1)));
    }

    private async Task StartAndLand(string shipId, bool byCommand = false)
    {
        await Server.WaitAssertion(() =>
        {
            var round = Server.System<AuRoundSystem>();
            Server.CfgMan.SetCVar(CCVars.FTLCooldown, 1f);
            round.StopVoteSequence();
            Ticker.SetGamePreset("CMUCrash");
            Assert.That(round.SetPlanet(Planet), Is.True);
            round.SetGovforShip(shipId);
            Ticker.ToggleReadyAll(true);
            Ticker.StartRound();
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(Ship.Comp.State, Is.EqualTo(CMUCrashShipState.InTransit));
            Assert.That(OuterDoors().Select(door => door.State), Is.All.EqualTo(DoorState.Closed), "Nobody walks out into space.");
            if (byCommand)
            {
                // Too early to come down at once: the hive and the crash site come first.
                LandByCommand();
                Assert.That(Rule.LandingTime, Is.EqualTo(TimeSpan.FromSeconds(45)));
                Rule.LandingTime = TimeSpan.FromMinutes(10);
            }
            else
            {
                Rule.LandingTime = TimeSpan.FromSeconds(50);
            }
        });

        await Pair.RunSeconds(2);
        await Server.WaitAssertion(AssertFlying);

        await Pair.RunSeconds(16);
        await Server.WaitAssertion(() =>
        {
            AssertFlying();
            AssertCommander();
            var round = Server.System<AuRoundSystem>();
            Assert.That(Rule.Site, Is.Not.Null, "The planet has room for the ship.");
            AssertCrewSlots();
            SpawnMarine();
            SpawnWeeds();
            AssertDropshipConsolesDisabled();
            Assert.That(Deployers(), Has.Length.EqualTo(2));
            foreach (var deployer in Deployers())
                Assert.That(ToggleSentry(deployer, true, _marine), Is.False, "Sentries stay put in flight.");

            // One player is too few for a hive, so call it in the way an admin would.
            Assert.That(round.SelectedThreat?.ID, Is.EqualTo(Threat.Id));
            var marker = SEntMan.EntityQuery<ThreatSpawnMarkerComponent>()
                .First(marker => !marker.ThirdParty && marker.ThreatMarkerType == ThreatMarkerType.Leader && marker.ID == string.Empty);
            Assert.That(Server.System<ThreatSystem>().ForceSpawnThreat(Threat, marker.Owner), Is.True);
            if (byCommand)
                LandByCommand();
        });

        // Startup, travel and arrival.
        for (var i = 0; i < 40; i++)
        {
            await Pair.RunSeconds(1);
            await Server.WaitAssertion(() =>
            {
                if (SEntMan.GetComponent<TransformComponent>(Ship).MapID != Ticker.DefaultMap)
                    AssertFlying();
            });
        }

        await Server.WaitAssertion(() =>
        {
            Assert.That(Ship.Comp.State, Is.EqualTo(CMUCrashShipState.Landed));
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound), $"The round goes on after landing. {DescribeCrew()}");
        });
    }

    /// <summary>Space streaks past the ship until it hits the ground.</summary>
    private void AssertFlying()
    {
        var map = SEntMan.GetComponent<TransformComponent>(Ship).MapUid!.Value;
        Assert.That(SEntMan.TryGetComponent(map, out ParallaxComponent parallax), Is.True);
        Assert.That(parallax!.Parallax, Is.EqualTo("FastSpace"));
        Assert.That(parallax.TravelVelocity?.Length(), Is.GreaterThan(0f));
        AssertFlightSounds();
    }

    /// <summary>One loop of flight ambience aboard at a time, and no takeoff.</summary>
    private void AssertFlightSounds()
    {
        var aboard = SEntMan.EntityQuery<AudioComponent, TransformComponent>()
            .Where(audio => audio.Item2.ParentUid == Ship.Owner)
            .Select(audio => audio.Item1)
            .ToArray();
        Assert.That(aboard.Select(audio => audio.FileName), Has.None.Contains("engine_startup"));
        if (!SEntMan.TryGetComponent(Ship, out FTLComponent ftl) || ftl.State is FTLState.Starting or FTLState.Travelling)
            Assert.That(aboard.Count(audio => audio.FileName.Contains("hyperspace_progress") && audio.Params.Loop), Is.EqualTo(1));

        // Every level hears the others, so a loop of its own on each of them would double up.
        var levels = Server.System<CMUCrashShipSystem>().GetDecks(Ship).Select(deck => SEntMan.GetComponent<TransformComponent>(deck).MapUid).ToArray();
        var loops = SEntMan.EntityQuery<AudioComponent, TransformComponent>()
            .Count(audio => audio.Item1.FileName.Contains("hyperspace_progress") && levels.Contains(audio.Item2.MapUid));
        Assert.That(loops, Is.LessThanOrEqualTo(levels.Length));
    }

    /// <summary>Weeds near and far from where the ship is going to come down.</summary>
    private void SpawnWeeds()
    {
        var transform = Server.System<SharedTransformSystem>();
        var center = Server.System<CMUCrashShipSystem>().GetBounds(Ship).Center + transform.ToMapCoordinates(Rule.Site!.Value).Position;
        var map = SEntMan.GetComponent<TransformComponent>(Nuke).MapUid!.Value;
        _nearWeeds = SEntMan.SpawnEntity("XenoWeeds", new EntityCoordinates(map, center + new Vector2(0, 30)));
        _farWeeds = SEntMan.SpawnEntity("XenoWeeds", new EntityCoordinates(map, center + new Vector2(0, 50)));
    }

    private void AssertWeedKiller()
    {
        Assert.That(SEntMan.EntityExists(_nearWeeds), Is.False);
        Assert.That(SEntMan.EntityExists(_farWeeds), Is.True);
        var center = Server.System<SharedTransformSystem>().GetMapCoordinates(Ship.Comp.MapMarkerEntity!.Value);
        var fallout = Server.System<CMUCasFalloutSystem>();
        Assert.That(fallout.IsWeedKilled(center.Offset(new Vector2(30, 0))), Is.True);
        Assert.That(fallout.IsWeedKilled(center.Offset(new Vector2(50, 0))), Is.False);
    }

    private void AssertDropshipConsolesDisabled()
    {
        var consoles = SEntMan.EntityQuery<DropshipTerminalComponent>().ToArray();
        Assert.That(consoles, Is.Not.Empty);
        foreach (var console in consoles)
        {
            var attempt = new ActivatableUIOpenAttemptEvent(_marine, true);
            SEntMan.EventBus.RaiseLocalEvent(console.Owner, attempt);
            Assert.That(attempt.Cancelled, Is.True);
        }
    }

    private void AssertCrewSlots()
    {
        var station = Server.System<StationSystem>().GetOwningStation(Ship);
        Assert.That(station, Is.Not.Null);
        var jobs = Server.System<StationJobsSystem>();
        foreach (var (job, slots) in new[]
        {
            ("AU14JobGOVFOROfficerMedical", 1),
            ("AU14JobGOVFORRadioTelephoneOperator", 2),
            ("AU14JobGOVFORSquadSergeant", 2),
        })
        {
            Assert.That(jobs.TryGetJobSlot(station!.Value, job, out var open), Is.True, job);
            // The test's own player may have taken one.
            var taken = SEntMan.EntityQuery<OriginalRoleComponent>().Count(role => role.Job?.Id == job);
            Assert.That(open + taken, Is.EqualTo(slots), job);
            Assert.That(SEntMan.EntityQuery<SpawnPointComponent, TransformComponent>()
                .Count(point => point.Item1.Job?.Id == job && point.Item2.GridUid == Ship.Owner), Is.EqualTo(slots), job);
        }
    }

    private Entity<RMCEquipmentDeployerComponent>[] Deployers()
        => SEntMan.EntityQuery<CMUCrashSentryDeployerComponent, RMCEquipmentDeployerComponent, TransformComponent>()
            .Where(deployer => deployer.Item3.GridUid == Ship.Owner)
            .Select(deployer => new Entity<RMCEquipmentDeployerComponent>(deployer.Item2.Owner, deployer.Item2))
            .ToArray();

    private bool ToggleSentry(EntityUid deployer, bool deploy, EntityUid user)
        => Server.System<RMCEquipmentDeployerSystem>().TryDeploy(deployer, deploy, user: user);

    private void AssertSentriesDeploy()
    {
        var outsider = SEntMan.SpawnEntity("CMMobHuman", new EntityCoordinates(Ship, new Vector2(0.5f, 0.5f)));
        foreach (var deployer in Deployers())
        {
            Assert.That(ToggleSentry(deployer, true, outsider), Is.False, "Only GOVFOR may use it.");
            Assert.That(ToggleSentry(deployer, true, _marine), Is.True);
            var sentry = SEntMan.GetEntity(deployer.Comp.DeployEntity)!.Value;
            var targeting = SEntMan.GetComponent<SentryTargetingComponent>(sentry);
            Assert.That(targeting.FriendlyFactions, Does.Contain("GOVFOR"), "It must not fire on its own crew.");
        }

        SEntMan.DeleteEntity(outsider);
    }

    private void AssertCommsArrays()
    {
        Assert.That(Server.System<CMUCrashShipSystem>().GetDecks(Ship).Count(), Is.EqualTo(2), "The hull and its roof.");
        var arrays = SEntMan.EntityQuery<ANPRCRelayAnchorComponent, TransformComponent, MetaDataComponent>()
            .Where(array => array.Item2.GridUid == Ship.Owner && array.Item3.EntityPrototype?.ID == "CMUCommsArrayLowYield")
            .Select(array => array.Item1)
            .ToArray();
        Assert.That(arrays, Has.Length.EqualTo(2));
        foreach (var array in arrays)
        {
            Assert.That((array.FullRange, array.PartialRange), Is.EqualTo((100f, 225f)));
            Assert.That(array.Channels, Is.Not.Empty);
        }
    }

    /// <summary>It would leave with the ship, whichever deck it stands on.</summary>
    private void AssertNukeStaysOffTheShip()
    {
        var transform = Server.System<SharedTransformSystem>();
        var planet = SEntMan.GetComponent<TransformComponent>(Nuke).Coordinates;
        foreach (var deck in Server.System<CMUCrashShipSystem>().GetDecks(Ship))
        {
            transform.SetCoordinates(Nuke, new EntityCoordinates(deck, new Vector2(0.5f, 0.5f)));
            Assert.That(SEntMan.GetComponent<TransformComponent>(Nuke).GridUid, Is.EqualTo(deck));
            Assert.That(Server.System<CMUCrashNukeSystem>().CanDeployHere(Nuke, _marine), Is.False);
        }

        transform.SetCoordinates(Nuke, planet);
        Assert.That(Server.System<CMUCrashNukeSystem>().CanDeployHere(Nuke, _marine), Is.True);
    }

    private void AssertObjectivesOnTacticalMap()
    {
        var objectives = SEntMan.EntityQuery<CMUCrashDiskTerminalComponent>().Select(terminal => terminal.Owner).Append(Nuke.Owner);
        var map = SEntMan.EntityQuery<TacticalMapComponent>().First(map => map.GovforBlips.ContainsKey(Nuke.Owner.Id));
        foreach (var objective in objectives)
        {
            Assert.That(map.GovforBlips.TryGetValue(objective.Id, out var blip), Is.True, $"{SEntMan.ToPrettyString(objective)}");
            Assert.That(blip.Image.RsiPath.ToString(), Does.Contain("crash_map_blips"));
        }

        // The ship shows up as well, at its middle.
        Assert.That(Ship.Comp.MapMarkerEntity, Is.Not.Null);
        var marker = Ship.Comp.MapMarkerEntity.Value;
        Assert.That(map.GovforBlips.TryGetValue(marker.Id, out var shipBlip), Is.True);
        Assert.That(shipBlip.Image.RsiState, Is.EqualTo("ship"));
        var transform = Server.System<SharedTransformSystem>();
        var local = transform.ToCoordinates(Ship.Owner, transform.GetMapCoordinates(marker)).Position;
        var center = SEntMan.GetComponent<MapGridComponent>(Ship).LocalAABB.Center;
        Assert.That((local - center).Length(), Is.LessThan(0.1f));
    }

    /// <summary>Someone by the nuke, with nothing between them and it.</summary>
    private EntityUid SpawnVictim(string proto, Vector2 offset)
    {
        var nuke = SEntMan.GetComponent<TransformComponent>(Nuke).Coordinates;
        return SEntMan.SpawnEntity(proto, nuke.Offset(offset));
    }

    /// <summary>The Field Commander wakes up in the CIC under that title, and may open its door.</summary>
    private void AssertCommander()
    {
        var spawn = SEntMan.EntityQuery<SpawnPointComponent, TransformComponent>()
            .Single(point => point.Item1.Job == "CMUJobGOVFORFieldCommander" && point.Item2.GridUid == Ship.Owner).Item2;
        var commander = Server.System<StationSpawningSystem>().SpawnPlayerMob(
            spawn.Coordinates, "CMUJobGOVFORFieldCommander", null, null);
        // The title comes from the mind's job.
        var minds = Server.System<SharedMindSystem>();
        var mind = minds.CreateMind(null);
        minds.TransferTo(mind, commander);
        Server.System<SharedRoleSystem>().MindAddJobRole(mind, silent: true, jobPrototype: "CMUJobGOVFORFieldCommander");
        Server.System<SquadSystem>().UpdateSquadTitle(commander);
        Assert.That(Server.System<SharedIdCardSystem>().TryFindIdCard(commander, out var id), Is.True);
        Assert.That(id.Comp.LocalizedJobTitle, Is.EqualTo(Loc.GetString("cmu-job-name-field-commander")));
        Assert.That(id.Comp.JobIcon.Id, Is.EqualTo("AU14JobIconGovAdjutant"));
        Assert.That(SEntMan.GetComponent<MetaDataComponent>(id).EntityPrototype?.Parents, Does.Contain("CMUIDCardGoldGOVFOR"),
            "The same card as the Executive Officer's.");
        Assert.That(Server.System<AccessReaderSystem>().FindAccessTags(commander).Select(tag => tag.Id), Does.Contain("AU14AccessGovforCommand"));
        SEntMan.DeleteEntity(commander);
        SEntMan.DeleteEntity(mind);
    }

    /// <summary>Everyone GOVFOR has, and why the round might not count them.</summary>
    private string DescribeCrew()
    {
        var crew = new List<string>();
        var query = SEntMan.EntityQueryEnumerator<NpcFactionMemberComponent, MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var faction, out var mob, out var xform))
        {
            if (!faction.Factions.Any(id => id.Id.Equals("govfor", StringComparison.OrdinalIgnoreCase)))
                continue;

            var ssd = SEntMan.TryGetComponent(uid, out SSDIndicatorComponent indicator) && indicator.IsSSD;
            var job = SEntMan.TryGetComponent(uid, out OriginalRoleComponent role) ? role.Job?.Id : null;
            crew.Add($"{SEntMan.ToPrettyString(uid)}: {job}, {mob.CurrentState}, ssd={ssd}, " +
                $"synth={SEntMan.HasComponent<SynthComponent>(uid)}, aboard={xform.GridUid == Ship.Owner}");
        }

        return $"Crew: {string.Join("; ", crew)}";
    }

    /// <summary>
    ///     Someone has to be alive aboard, or the hive wins as soon as the ship lands. The test's own player cannot be
    ///     relied on: their character is random, and one too tall or short for the military stays in the lobby.
    /// </summary>
    private void SpawnMarine()
    {
        var marine = Server.System<StationSpawningSystem>().SpawnPlayerMob(
            new EntityCoordinates(Ship, new Vector2(0.5f, 0.5f)), "AU14JobGOVFORSquadRifleman", null, null);
        // It has no player, and the round leaves out anyone who is disconnected.
        SEntMan.GetComponent<SSDIndicatorComponent>(marine).IsSSD = false;
        Assert.That(SEntMan.GetComponent<TransformComponent>(marine).GridUid, Is.EqualTo(Ship.Owner));
        _marine = marine;
    }

    private DoorComponent[] OuterDoors()
    {
        var doors = SEntMan.EntityQuery<RMCPodDoorComponent, DoorComponent, TransformComponent>()
            .Where(door => door.Item3.GridUid == Ship.Owner && door.Item1.Id is { } id && id != "cmu-crash-interior" && id.StartsWith("cmu-crash-"))
            .Select(door => door.Item2)
            .ToArray();
        Assert.That(doors, Is.Not.Empty);
        return doors;
    }

    [Test]
    public async Task ShipLandsOnClearGroundAndMarinesCanWin()
    {
        await StartAndLand(ShipId);
        await Server.WaitAssertion(() =>
        {
            var xform = SEntMan.GetComponent<TransformComponent>(Ship);
            Assert.That(xform.MapID, Is.EqualTo(Ticker.DefaultMap));
            Assert.That(OuterDoors().Select(door => door.State), Is.All.Not.EqualTo(DoorState.Closed));
            AssertNothingPokesThroughTheShip();
            Assert.That(Rule.ImpactWarningsGiven, Is.EqualTo(Rule.ImpactWarnings.Count));
            AssertWeedKiller();
            AssertSentriesDeploy();
            AssertCommsArrays();
            AssertObjectivesOnTacticalMap();
            AssertNukeStaysOffTheShip();

            // Three different disks and one nuke, all off the ship and on the planet.
            var terminals = SEntMan.EntityQuery<CMUCrashDiskTerminalComponent, TransformComponent>().ToArray();
            Assert.That(terminals.Select(terminal => terminal.Item1.Disk.Id), Is.Unique);
            Assert.That(terminals, Has.Length.EqualTo(3));
            Assert.That(terminals.Select(terminal => terminal.Item2.GridUid), Is.All.EqualTo(xform.MapUid));
            Assert.That(SEntMan.GetComponent<TransformComponent>(Nuke).GridUid, Is.EqualTo(xform.MapUid));
            Assert.That(SEntMan.GetComponent<TransformComponent>(Nuke).Anchored, Is.False, "It has to be dragged into place and deployed.");

            // The hive arrived and can evolve at once.
            var larva = SEntMan.EntityQuery<XenoComponent, XenoEvolutionComponent>()
                .Select(xeno => xeno.Item2)
                .Where(evolution => evolution.Max > FixedPoint2.Zero)
                .ToArray();
            Assert.That(larva, Is.Not.Empty);
            Assert.That(larva.Select(evolution => evolution.Points >= evolution.Max), Is.All.True);
            Assert.That(SEntMan.EntityQuery<HiveCoreComponent>().Count(), Is.EqualTo(1));

            Assert.That(Nuke.Comp.Timer, Is.EqualTo(TimeSpan.FromMinutes(8)));
            Nuke.Comp.Timer = TimeSpan.FromSeconds(70);
            Server.System<CMUCrashNukeSystem>().Arm(Nuke, null);
            var request = new CMUCrashEvacuationRequestedEvent(Ship, default);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref request);
            Assert.That(Ship.Comp.State, Is.EqualTo(CMUCrashShipState.Evacuating));
        });

        await Pair.RunSeconds(45);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Ship.Comp.State, Is.EqualTo(CMUCrashShipState.Evacuated));
            Assert.That(SEntMan.GetComponent<TransformComponent>(Ship).MapID, Is.Not.EqualTo(Ticker.DefaultMap));
            Assert.That(OuterDoors().Select(door => door.State), Is.All.EqualTo(DoorState.Closed));
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound), "The countdown is still running.");
        });

        // The blast goes off, and burns whoever it reaches well before the planet is wiped. A boiler gibs whenever
        // damage kills it, so it shows that the ash comes first.
        EntityUid[] victims = [];
        var planet = MapId.Nullspace;
        await Server.WaitPost(() =>
        {
            planet = SEntMan.GetComponent<TransformComponent>(Nuke).MapID;
            victims = [SpawnVictim("CMMobHuman", new Vector2(0.3f, 0f)), SpawnVictim("RMCXenoBoiler", new Vector2(-0.3f, 0f))];
        });
        await Pair.RunSeconds(32);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound), "The blast is still spreading.");
            Assert.That(Rule.BlastOutcome, Is.EqualTo(CMUCrashOutcome.MarineMajor), "Someone got away on the ship.");
            Assert.That(victims.Where(SEntMan.EntityExists), Is.Empty);
            Assert.That(SEntMan.EntityQuery<MetaDataComponent, TransformComponent>()
                .Count(ash => ash.Item1.EntityPrototype?.ID == "Ash" && ash.Item2.MapID == planet), Is.GreaterThanOrEqualTo(victims.Length));
        });

        await Pair.RunSeconds(12);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityQuery<MobStateComponent, TransformComponent>().Where(mob => mob.Item2.MapID == planet), Is.Empty);
            Assert.That(Rule.DetonatedOnPlanet, Is.True);
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        });
        await AssertLogged("as the crash site of", "Placed Red Disk Encryption Terminal", "Placed Nuclear Fission Explosive", "began its descent to",
            "crash landed at", "with the nuke armed",
            "detonated at", "Crash ended after", nameof(CMUCrashOutcome.MarineMajor));
    }

    /// <summary>
    ///     Someone can start every terminal by hand while its area has power, and it stops when the APC goes.
    /// </summary>
    private async Task AssertTerminalsRunOnAreaPower()
    {
        var transform = Server.System<SharedTransformSystem>();
        var power = Server.System<SharedRMCPowerSystem>();
        var interaction = Server.System<SharedInteractionSystem>();
        EntityUid[] terminals = [];
        await Server.WaitPost(() => terminals = SEntMan.EntityQuery<CMUCrashDiskTerminalComponent>().Select(terminal => terminal.Owner).ToArray());
        Assert.That(terminals, Has.Length.EqualTo(3));

        // The planet's reactors all start out damaged, and some rooms have run their batteries flat.
        await Server.WaitPost(() => SEntMan.EntityQuery<RMCFusionReactorComponent, TransformComponent>()
            .First(reactor => reactor.Item2.MapID == Ticker.DefaultMap).Item1.State = RMCFusionReactorState.Working);
        await Pair.RunSeconds(15);

        foreach (var uid in terminals)
        {
            var terminal = SEntMan.GetComponent<CMUCrashDiskTerminalComponent>(uid);
            await Server.WaitAssertion(() =>
            {
                Assert.That(terminal.RequiresPower, Is.True, "This planet has enough rooms with an APC.");
                Assert.That(power.IsPowered(uid), Is.True, $"{SEntMan.ToPrettyString(uid)} is in a powered area.");
                terminal.StartDelay = TimeSpan.FromSeconds(0.5);
                transform.SetCoordinates(_marine, SEntMan.GetComponent<TransformComponent>(uid).Coordinates);
                interaction.InteractionActivate(_marine, uid);
            });
            await Pair.RunSeconds(1.5f);
            await Server.WaitAssertion(() =>
            {
                Assert.That(terminal.SegmentEndsAt, Is.Not.Null, "The segment is running.");
                Assert.That(terminal.Started, Is.True, "The hive has been told.");
                SetApcsBroken(uid, true);
            });
            await Pair.RunSeconds(3);
            await Server.WaitAssertion(() =>
            {
                Assert.That(power.IsPowered(uid), Is.False);
                Assert.That(terminal.SegmentEndsAt, Is.Null, "Losing power throws the segment away.");
                SetApcsBroken(uid, false);
            });
            await Pair.RunSeconds(3);
            await Server.WaitAssertion(() => Assert.That(power.IsPowered(uid), Is.True, "It comes back with the APC."));
        }

        await AssertFinishedTerminalReprints(terminals[0]);
        await Server.WaitPost(() => transform.SetCoordinates(_marine, new EntityCoordinates(Ship, new Vector2(0.5f, 0.5f))));
    }

    /// <summary>A lost disk only costs another print, not another decryption.</summary>
    private async Task AssertFinishedTerminalReprints(EntityUid uid)
    {
        var interaction = Server.System<SharedInteractionSystem>();
        var terminal = SEntMan.GetComponent<CMUCrashDiskTerminalComponent>(uid);
        await Server.WaitPost(() =>
        {
            terminal.CompletedSegments = terminal.Segments;
            terminal.PrintDelay = TimeSpan.FromSeconds(0.5);
            Server.System<SharedTransformSystem>().SetCoordinates(_marine, SEntMan.GetComponent<TransformComponent>(uid).Coordinates);
        });

        for (var printed = 1; printed <= 2; printed++)
        {
            await Server.WaitPost(() => interaction.InteractionActivate(_marine, uid));
            await Pair.RunSeconds(1.5f);
            await Server.WaitAssertion(() =>
            {
                Assert.That(SEntMan.EntityQuery<CMUCrashDiskComponent>().Count(), Is.EqualTo(printed));
                Assert.That(terminal.CompletedSegments, Is.EqualTo(terminal.Segments));
            });
        }
    }

    /// <summary>Someone does everything the nuke allows by hand, and leaves it as they found it.</summary>
    private async Task OperateNuke()
    {
        var home = EntityCoordinates.Invalid;
        await Server.WaitAssertion(() =>
        {
            var coordinates = SEntMan.GetComponent<TransformComponent>(Nuke).Coordinates;
            home = SEntMan.GetComponent<TransformComponent>(_marine).Coordinates;
            Server.System<SharedTransformSystem>().SetCoordinates(_marine, coordinates);
            Nuke.Comp.DeployDelay = TimeSpan.FromSeconds(0.5);
            foreach (var disk in new[] { "CMUCrashDiskRed", "CMUCrashDiskGreen", "CMUCrashDiskBlue" })
            {
                var insert = new InteractUsingEvent(_marine, SEntMan.SpawnEntity(disk, coordinates), Nuke, coordinates);
                SEntMan.EventBus.RaiseLocalEvent(Nuke.Owner, insert);
            }

            Press(new CMUCrashNukeToggleDeployMsg());
        });
        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(Nuke).Anchored, Is.True);
            Press(new CMUCrashNukeToggleSafetyMsg());
            Press(new CMUCrashNukeToggleArmedMsg());
            Assert.That(Nuke.Comp.DetonatesAt, Is.Not.Null);
            Press(new CMUCrashNukeToggleArmedMsg());
            Assert.That(Nuke.Comp.DetonatesAt, Is.Null);
            Press(new CMUCrashNukeEjectDisksMsg());
            Press(new CMUCrashNukeToggleDeployMsg());
        });
        await Pair.RunSeconds(1.5f);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.GetComponent<TransformComponent>(Nuke).Anchored, Is.False);
            Server.System<SharedTransformSystem>().SetCoordinates(_marine, home);
        });
    }

    private void Press(BoundUserInterfaceMessage message)
    {
        message.UiKey = CMUCrashNukeUiKey.Key;
        message.Actor = _marine;
        SEntMan.EventBus.RaiseLocalEvent(Nuke.Owner, (object) message);
    }

    private void SetApcsBroken(EntityUid receiver, bool broken)
    {
        var area = SEntMan.GetComponent<RMCPowerReceiverComponent>(receiver).Area;
        Assert.That(area, Is.Not.Null);
        foreach (var apc in SEntMan.GetComponent<RMCAreaPowerComponent>(area!.Value).Apcs)
            SEntMan.GetComponent<RMCApcComponent>(apc).Broken = broken;
    }

    private void AssertNothingPokesThroughTheShip()
    {
        var map = Server.System<SharedMapSystem>();
        var transform = Server.System<SharedTransformSystem>();
        var grid = SEntMan.GetComponent<MapGridComponent>(Ship);
        var shipMap = SEntMan.GetComponent<TransformComponent>(Ship).MapID;
        var query = SEntMan.EntityQueryEnumerator<PhysicsComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var body, out var xform))
        {
            if (xform.MapID != shipMap || xform.GridUid == Ship.Owner || !xform.Anchored || !body.Hard ||
                (body.CollisionLayer & (int) CollisionGroup.Impassable) == 0)
                continue;

            var tile = map.WorldToTile(Ship, grid, transform.GetWorldPosition(xform));
            Assert.That(map.TryGetTileRef(Ship, grid, tile, out var found) && !found.Tile.IsEmpty, Is.False,
                $"{SEntMan.ToPrettyString(uid)} stands inside the ship.");
        }
    }

    [Test]
    public async Task LeavingWithoutTheNukeEndsTheRound()
    {
        await StartAndLand(ShipId, byCommand: true);
        await Server.WaitAssertion(() =>
            Assert.That(Server.System<CMUCrashRuleSystem>().TryLandNow(out _), Is.False, "It is already down."));
        await AssertTerminalsRunOnAreaPower();
        await OperateNuke();
        await Server.WaitPost(() => (Rule.MinimumXenos, Rule.NextBalance) = (50, TimeSpan.Zero));
        await Pair.RunSeconds(1);
        await Server.WaitAssertion(() =>
        {
            var request = new CMUCrashEvacuationRequestedEvent(Ship, _marine);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref request);
            Assert.That(Ship.Comp.State, Is.EqualTo(CMUCrashShipState.Evacuating));
        });
        await Pair.RunSeconds(45);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Rule.DetonatedOnPlanet, Is.Null);
            Assert.That(Ticker.RunLevel, Is.EqualTo(GameRunLevel.PostRound));
        });
        await AssertLogged("used crashland", " printed ", " reprinted ", " inserted ", " deployed ", " packed up ", "turned the safety of", " armed ",
            " disarmed ", " ejected ", "WITHOUT the nuke armed", "burrowed larva", nameof(CMUCrashOutcome.XenoMinor));
    }
}
