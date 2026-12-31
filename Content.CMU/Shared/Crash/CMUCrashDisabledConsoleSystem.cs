using Content.Shared.Access.Systems;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.UserInterface;

namespace Content.Shared.CMU14.Crash;

public sealed partial class CMUCrashDisabledConsoleSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCrashDisabledConsoleComponent, ActivateInWorldEvent>(OnActivate,
            before: [typeof(ActivatableUISystem), typeof(ActivatableUIRequiresAccessSystem)]);
        SubscribeLocalEvent<CMUCrashDisabledConsoleComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
    }

    private void OnActivate(Entity<CMUCrashDisabledConsoleComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled)
            return;

        args.Handled = true;
        _popup.PopupEntity(Loc.GetString("cmu-crash-dropship-console-disabled"), ent, args.User, PopupType.SmallCaution);
    }

    /// <summary>Also covers the other ways into its window, like the verb.</summary>
    private void OnOpenAttempt(Entity<CMUCrashDisabledConsoleComponent> ent, ref ActivatableUIOpenAttemptEvent args)
        => args.Cancel();
}
