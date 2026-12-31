using Content.Shared._RMC14.Dropship.Utility.Components;
using Content.Shared.NPC.Systems;
using Content.Shared.Popups;

namespace Content.Shared.CMU14.Crash;

public sealed partial class CMUCrashSentryDeployerSystem : EntitySystem
{
    [Dependency] private NpcFactionSystem _faction = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedCMUCrashShipSystem _ship = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCrashSentryDeployerComponent, RMCEquipmentDeployAttemptEvent>(OnDeployAttempt);
    }

    private void OnDeployAttempt(Entity<CMUCrashSentryDeployerComponent> ent, ref RMCEquipmentDeployAttemptEvent args)
    {
        if (args.User is not { } user)
            return;

        if (!_faction.IsMember(user, ent.Comp.Faction))
        {
            args.Cancel();
            _popup.PopupEntity(Loc.GetString("cmu-crash-sentry-denied"), ent, user, PopupType.SmallCaution);
            return;
        }

        if (!args.Deploy ||
            !_ship.TryGetShip(ent, out var ship) ||
            ship.Value.Comp.State is not (CMUCrashShipState.InTransit or CMUCrashShipState.Descending))
            return;

        args.Cancel();
        _popup.PopupEntity(Loc.GetString("cmu-crash-sentry-in-flight"), ent, user, PopupType.SmallCaution);
    }
}
