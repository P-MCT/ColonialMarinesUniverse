using Content.Server.Administration;
using Content.Server.Administration.Logs;
using Content.Shared.Administration;
using Content.Shared.Database;
using Robust.Shared.Console;

namespace Content.Server.CMU14.Crash;

/// <summary>Brings the Crash ship down now instead of at its landing time.</summary>
[AdminCommand(AdminFlags.Round)]
public sealed class CMUCrashLandCommand : LocalizedEntityCommands
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private CMUCrashRuleSystem _crash = default!;

    public override string Command => "crashland";
    public override string Description => Loc.GetString("cmu-crash-land-command-description");
    public override string Help => Loc.GetString("cmu-crash-land-command-help");

    public override void Execute(IConsoleShell shell, string argStr, string[] args)
    {
        if (args.Length != 0)
        {
            shell.WriteError(Loc.GetString("shell-wrong-arguments-number"));
            return;
        }

        if (!_crash.TryLandNow(out var message))
        {
            shell.WriteError(message);
            return;
        }

        shell.WriteLine(message);
        if (shell.Player is { } admin)
            _adminLog.Add(LogType.CMUCrash, LogImpact.High, $"{admin:player} used {Command}: {message}");
        else
            _adminLog.Add(LogType.CMUCrash, LogImpact.High, $"The server console used {Command}: {message}");
    }
}
