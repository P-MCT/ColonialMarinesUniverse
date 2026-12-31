using Content.Shared.CMU14.Crash;
using JetBrains.Annotations;
using Robust.Client.UserInterface;

namespace Content.Client.CMU14.Crash;

[UsedImplicitly]
public sealed class CMUCrashNukeBui(EntityUid owner, Enum uiKey) : BoundUserInterface(owner, uiKey)
{
    [ViewVariables]
    private CMUCrashNukeWindow? _window;

    protected override void Open()
    {
        base.Open();

        _window = this.CreateWindow<CMUCrashNukeWindow>();
        _window.SafetyButton.OnPressed += _ => SendMessage(new CMUCrashNukeToggleSafetyMsg());
        _window.DeployButton.OnPressed += _ => SendMessage(new CMUCrashNukeToggleDeployMsg());
        _window.ArmButton.OnPressed += _ => SendMessage(new CMUCrashNukeToggleArmedMsg());
        _window.EjectButton.OnPressed += _ => SendMessage(new CMUCrashNukeEjectDisksMsg());
    }

    protected override void UpdateState(BoundUserInterfaceState state)
    {
        base.UpdateState(state);

        if (state is CMUCrashNukeBuiState nuke)
            _window?.UpdateState(nuke);
    }
}
