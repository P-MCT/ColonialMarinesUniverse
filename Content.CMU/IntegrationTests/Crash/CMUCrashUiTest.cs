using System.Collections.Generic;
using System.Linq;
using Content.Client.CMU14.Crash;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.Lobby.UI.Roles;
using Content.IntegrationTests.Fixtures;
using Content.Shared.CMU14.Crash;
using Content.Shared.CMU14.util;
using Content.Shared.Preferences;
using Content.Shared.Roles;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.CMU14.Crash;

[TestFixture]
[TestOf(typeof(CMUCrashNukeWindow))]
[TestOf(typeof(HumanoidProfileEditor))]
public sealed class CMUCrashUiTest : GameTest
{
    private static readonly ProtoId<JobPrototype> Rifleman = "AU14JobGOVFORSquadRifleman";
    private static readonly ProtoId<JobPrototype> Commander = "CMUJobGOVFORFieldCommander";
    private static readonly ProtoId<JobPrototype> ExecutiveOfficer = "AU14JobGOVFORAdjutant";

    private static readonly ProtoId<JobPrototype> ThreatLeader = "AU14JobThreatLeader";

    public override PoolSettings PoolSettings => new() { InLobby = true };

    [Test]
    public async Task NukeOnlyArmsWhenEverythingIsReady()
    {
        await Client.WaitAssertion(() =>
        {
            var window = new CMUCrashNukeWindow();
            var all = new List<CMUCrashDiskColor> { CMUCrashDiskColor.Red, CMUCrashDiskColor.Green, CMUCrashDiskColor.Blue };
            var time = TimeSpan.FromMinutes(6);

            window.UpdateState(new CMUCrashNukeBuiState(new List<CMUCrashDiskColor>(), true, false, time, null));
            Assert.That(window.TimeLabel.Text, Is.EqualTo("6:00"));
            Assert.That(window.ArmButton.Disabled, Is.True);
            Assert.That(window.SafetyButton.Disabled, Is.True);

            window.UpdateState(new CMUCrashNukeBuiState(all, false, false, time, null));
            Assert.That(window.ArmButton.Disabled, Is.True, "It is not deployed.");

            window.UpdateState(new CMUCrashNukeBuiState(all, false, true, time, null));
            Assert.That(window.ArmButton.Disabled, Is.False);

            window.UpdateState(new CMUCrashNukeBuiState(all, false, true, time, CGameTiming.CurTime + time));
            Assert.That(window.ArmButton.Disabled, Is.False, "It can be disarmed.");
            Assert.That(window.EjectButton.Disabled, Is.True);
            window.Orphan();
        });
    }

    [Test]
    public async Task CrashPageListsItsOwnCrew()
    {
        var ui = Client.ResolveDependency<IUserInterfaceManager>();
        HumanoidProfileEditor editor = null!;
        TabContainer tabs = null!;
        await Client.WaitPost(() =>
        {
            var lobby = (LobbyGui) ui.ActiveScreen!;
            lobby.SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            var setup = lobby.CharacterSetupState.Children.OfType<CharacterSetupGui>().Single();
            editor = setup.FindControl<BoxContainer>("CharEditor").Children.OfType<HumanoidProfileEditor>().Single();
            tabs = editor.FindControl<TabContainer>("TabContainer");
        });
        await Pair.RunTicksSync(2);
        await Client.WaitAssertion(() =>
        {
            var distress = editor.FindControl<TabContainer>("DistressSignalTabs");
            Assert.That(distress.Children.Select(page => TabContainer.GetTabTitle(page)), Is.EqualTo(new[]
            {
                Loc.GetString("humanoid-profile-editor-government-jobs-tab"),
                Loc.GetString("cmu-profile-editor-crash-tab"),
                Loc.GetString("humanoid-profile-editor-threat-roles-tab"),
                Loc.GetString("humanoid-profile-editor-antags-tab"),
            }));
            Assert.That(PageOf(distress, editor.FindControl<BoxContainer>("CrashGovernmentJobList")), Is.EqualTo(1));
            Assert.That(PageOf(distress, editor.FindControl<BoxContainer>("DistressThreatJobList")), Is.EqualTo(2));
            Assert.That(TabContainer.GetTabTitle(editor.FindControl<BoxContainer>("NamedItemsTab")), Is.EqualTo(Loc.GetString("rmc-ui-named-items")));

            // Setting any profile rebuilds the open tab.
            tabs.CurrentTab = PageOf(tabs, distress);
            editor.SetProfile(new HumanoidCharacterProfile(), editor.CharacterSlot);
            var crew = CProtoMan.Index<JobScalePrototype>("CMUCrashScale").Jobs.Count;
            Assert.That(CountRows(editor, "CrashGovernmentJobList"), Is.EqualTo(crew));

            // The Field Commander is the only GOVFOR job the other modes leave out.
            var commander = Loc.GetString("cmu-job-name-field-commander");
            Assert.That(HasLabel(editor.FindControl<BoxContainer>("CrashGovernmentJobList"), commander), Is.True);
            foreach (var list in new[] { "DistressGovernmentJobList", "InsurgencyGovernmentJobList", "FoFJobList" })
                Assert.That(HasLabel(editor.FindControl<BoxContainer>(list), commander), Is.False, list);
            tabs.CurrentTab = 0;
        });
    }

    private static int PageOf(TabContainer tabs, Control control)
    {
        while (control.Parent != tabs)
            control = control.Parent!;

        return control.GetPositionInParent();
    }

    private static int CountRows(HumanoidProfileEditor editor, string list)
        => editor.FindControl<BoxContainer>(list).Children
            .SelectMany(category => category.Children)
            .SelectMany(row => row.Children)
            .OfType<RequirementsSelector>()
            .Count();

    private static bool HasLabel(Control control, string text)
        => control is Label label && label.Text == text || control.Children.Any(child => HasLabel(child, text));

    [Test]
    public void CrashFollowsDistressSignalUntilItIsSetUp()
    {
        var profile = new HumanoidCharacterProfile().WithGamemodeJobPriority("DistressSignal", Rifleman, JobPriority.High);
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", Rifleman), Is.EqualTo(JobPriority.High));

        profile = profile.WithGamemodeJobPriority("cmucrash", Commander, JobPriority.High);
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", Commander), Is.EqualTo(JobPriority.High));
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", Rifleman), Is.EqualTo(JobPriority.Medium), "The rest carries over.");
        Assert.That(profile.GetJobPriorityForGamemode("DistressSignal", Rifleman), Is.EqualTo(JobPriority.High));
        Assert.That(profile.GetJobPriorityForGamemode("DistressSignal", Commander), Is.EqualTo(JobPriority.Never));
    }

    /// <summary>They are only on the Threat Jobs tab, so changing the Crash crew must not freeze them.</summary>
    [Test]
    public void ThreatJobsAlwaysFollowDistressSignal()
    {
        var profile = new HumanoidCharacterProfile()
            .WithGamemodeJobPriority("CMUCrash", Rifleman, JobPriority.Low)
            .WithGamemodeJobPriority("DistressSignal", ThreatLeader, JobPriority.High);
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", ThreatLeader), Is.EqualTo(JobPriority.High));

        profile = profile.WithGamemodeJobPriority("CMUCrash", Commander, JobPriority.High);
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", Commander), Is.EqualTo(JobPriority.High));
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", ThreatLeader), Is.EqualTo(JobPriority.Medium), "Only one job can be high.");

        profile = profile.WithGamemodeJobPriority("DistressSignal", ThreatLeader, JobPriority.Never);
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", ThreatLeader), Is.EqualTo(JobPriority.Never));
    }

    /// <summary>Also for players who only ever set the roles that count for every gamemode.</summary>
    [Test]
    public void GeneralRolesCarryOverToCrash()
    {
        var profile = new HumanoidCharacterProfile().WithJobPriority(ExecutiveOfficer, JobPriority.High);
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", Commander), Is.EqualTo(JobPriority.High));
        Assert.That(profile.GetJobPrioritiesForGamemode("CMUCrash").ContainsKey(ExecutiveOfficer), Is.False);
    }

    [Test]
    public void ExecutiveOfficersPlayTheFieldCommander()
    {
        var profile = new HumanoidCharacterProfile().WithGamemodeJobPriority("DistressSignal", ExecutiveOfficer, JobPriority.High);
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", Commander), Is.EqualTo(JobPriority.High));
        Assert.That(profile.GetJobPrioritiesForGamemode("CMUCrash").ContainsKey(ExecutiveOfficer), Is.False);
        Assert.That(profile.GetJobPriorityForGamemode("DistressSignal", ExecutiveOfficer), Is.EqualTo(JobPriority.High));

        // Changing something else keeps it.
        profile = profile.WithGamemodeJobPriority("CMUCrash", Rifleman, JobPriority.Low);
        Assert.That(profile.GetJobPriorityForGamemode("CMUCrash", Commander), Is.EqualTo(JobPriority.High));
    }
}
