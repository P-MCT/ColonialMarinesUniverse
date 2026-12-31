using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.Server.CMU14.Round;
using Content.Server.GameTicking;
using Content.Server.GameTicking.Presets;
using Content.Server.Voting;
using Content.Server.Voting.Managers;
using Content.Shared.CCVar;
using Content.Shared.CMU14.util;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Crash;

[TestFixture]
[NonParallelizable]
public sealed class CMUCrashSubModeVoteTest : GameTest
{
    private static readonly ProtoId<GamePresetPrototype> Distress = "DistressSignal";
    private static readonly ProtoId<GamePresetPrototype> Crash = "CMUCrash";

    public override PoolSettings PoolSettings => new()
    {
        InLobby = true,
        // The vote sequence and the last played mode both outlive the pool's cleanup.
        Fresh = true,
        Destructive = true,
    };

    private IVoteManager Votes => Server.ResolveDependency<IVoteManager>();

    [SetUp]
    public async Task ConfigureVotes()
    {
        await Server.WaitPost(() =>
        {
            Server.CfgMan.SetCVar(CCVars.VoteTimerPreset, 0);
            Server.CfgMan.SetCVar(CCVars.VotePlatoonDuration, 0);
            Server.System<GameTicker>().PauseStart();
            Server.System<AuRoundSystem>().StopVoteSequence();
        });
    }

    private void FinishVoteFor(string option)
    {
        var vote = Votes.ActiveVotes.Single();
        var index = vote.VotesPerOption.Keys.Cast<string>().ToList().IndexOf(option);
        Assert.That(index, Is.GreaterThanOrEqualTo(0), $"{option} is not on the ballot.");
        vote.CastVote(ServerSession!, index);
        Votes.Update();
        Assert.That(vote.Finished, Is.True);
    }

    [TestCase("DistressSignal")]
    [TestCase("CMUCrash")]
    public async Task DistressSignalAsksForItsSubMode(string subMode)
    {
        await Server.WaitAssertion(() =>
        {
            var round = Server.System<AuRoundSystem>();
            round.StartVoteSequence();
            Assert.That(Votes.ActiveVotes.Single().VotesPerOption.ContainsKey(Crash.Id), Is.False,
                "Crash is only reached through Distress Signal.");

            FinishVoteFor(Distress);
            Assert.That(round.IsAwaitingPresetVote(), Is.True);
            Assert.That(Votes.ActiveVotes.Single().VotesPerOption.Keys, Is.EquivalentTo(new[] { Distress.Id, Crash.Id }));

            FinishVoteFor(subMode);
            Assert.That(round.IsAwaitingPresetVote(), Is.False);
            Assert.That(round.SelectedPreset?.ID, Is.EqualTo(subMode));
            Assert.That(Server.System<GameTicker>().Preset?.ID, Is.EqualTo(subMode));
            round.StopVoteSequence();
        });
    }

    [Test]
    public async Task LockedGamemodeSkipsTheSubModeVote()
    {
        await Server.WaitAssertion(() =>
        {
            var round = Server.System<AuRoundSystem>();
            var presets = Server.System<CMUPresetVoteSystem>();
            presets.LockPresets([Distress]);
            round.StartVoteSequence();
            FinishVoteFor(Distress);
            Assert.That(round.IsAwaitingPresetVote(), Is.False);
            Assert.That(round.SelectedPreset?.ID, Is.EqualTo(Distress.Id));
            presets.ClearLock();
            round.StopVoteSequence();
        });
    }

    /// <summary>The players see the ship on a ballot even while there is only one.</summary>
    [Test]
    public async Task CrashAsksForItsShip()
    {
        var round = Server.System<AuRoundSystem>();
        await Server.WaitAssertion(() =>
        {
            round.StartVoteSequence();
            FinishVoteFor(Distress);
            FinishVoteFor(Crash);
            Server.CfgMan.SetCVar(CCVars.VotePlatoonDuration, 1);
        });

        // The platoon and the ship are voted on once the planet has had its 32 seconds. Votes run on real time, which
        // the ticks here outpace.
        IVoteHandle shipVote = null!;
        var watch = Stopwatch.StartNew();
        while (shipVote == null && watch.Elapsed < TimeSpan.FromSeconds(40))
        {
            await Pair.RunTicksSync(5);
            await Server.WaitPost(() =>
            {
                shipVote = Votes.ActiveVotes.SingleOrDefault(vote => vote.Title == Loc.GetString("au14-vote-title-govfor-ship"));
                if (shipVote == null)
                    return;

                shipVote.CastVote(ServerSession!, 0);
            });
        }

        Assert.That(shipVote, Is.Not.Null, "The ship vote never came up.");
        Assert.That(shipVote.VotesPerOption.Keys, Is.EquivalentTo(new[] { "CMUCrashCanterbury" }));
        watch.Restart();
        while (!shipVote.Finished && watch.Elapsed < TimeSpan.FromSeconds(20))
            await Pair.RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(shipVote.Finished, Is.True);
            Assert.That(round.GetSelectedGovforShip(), Is.EqualTo("CMUCrashCanterbury"));
            round.StopVoteSequence();
        });
    }

    [Test]
    public async Task ForcedChoicesDoNotOutliveCrash()
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<GameTicker>();
            var round = Server.System<AuRoundSystem>();
            var crash = SProtoMan.Index(Crash);
            ticker.SetGamePreset(crash);
            Assert.That(round.ResolveGovforShip(crash), Is.EqualTo("CMUCrashCanterbury"), "Without a vote the first ship is used.");
            round.SetGovforShip("CMUCrashCanterbury");
            round.SetSelectedThreat(SProtoMan.Index(crash.ForcedThreat!.Value));

            ticker.SetGamePreset(SProtoMan.Index(Distress));
            Assert.That(round.GetSelectedGovforShip(), Is.Null);
            Assert.That(round.SelectedThreat, Is.Null);
        });
    }

    /// <summary>Admins are offered the ships the current gamemode can fly, and told off for any other.</summary>
    [Test]
    public async Task ShipCommandFollowsTheGamemode()
    {
        await Server.WaitAssertion(() =>
        {
            var ticker = Server.System<GameTicker>();
            var round = Server.System<AuRoundSystem>();
            ticker.SetGamePreset(SProtoMan.Index(Distress));
            var platoonShips = round.GetGovforShipOptions();
            Assert.That(platoonShips, Is.Not.Empty.And.None.EqualTo("CMUCrashCanterbury"));
            Assert.That(round.GetGovforShipProblem(platoonShips[0]), Is.Null);
            Assert.That(round.GetGovforShipProblem("CMUCrashCanterbury"), Does.Contain("setgamepreset CMUCrash"));

            ticker.SetGamePreset(SProtoMan.Index(Crash));
            Assert.That(round.GetGovforShipOptions(), Is.EqualTo(new[] { "CMUCrashCanterbury" }));
            Assert.That(round.GetGovforShipProblem("CMUCrashCanterbury"), Is.Null);
            Assert.That(round.GetGovforShipProblem(platoonShips[0]), Does.Contain("CMUCrashCanterbury"));
        });
    }

    /// <summary>The lobby tab lists the jobs in the scaling table, so it has to name the whole crew.</summary>
    [Test]
    public async Task LobbyTabListsTheWholeCrew()
    {
        await Server.WaitAssertion(() =>
        {
            var rule = SProtoMan.Index<EntityPrototype>("CMUCrashAddGovfor");
            Assert.That(rule.TryComp(out AddJobsRuleComponent jobs, SEntMan.ComponentFactory), Is.True);
            Assert.That(jobs!.JobScaling, Is.Not.Null);
            Assert.That(SProtoMan.Index(jobs.JobScaling!.Value).Jobs.Keys, Is.EquivalentTo(jobs.Jobs!.Keys.Select(job => job.Id)));
        });
    }
}
