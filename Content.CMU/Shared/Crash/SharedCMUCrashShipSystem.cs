using System.Diagnostics.CodeAnalysis;
using Content.Shared.CMU14.Dropship.MultiDeck;
using Content.Shared.Popups;

namespace Content.Shared.CMU14.Crash;

public abstract partial class SharedCMUCrashShipSystem : EntitySystem
{
    [Dependency] private SharedPopupSystem _popup = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCrashDoorButtonComponent, CMUDoorButtonAttemptEvent>(OnDoorButtonAttempt);
    }

    private void OnDoorButtonAttempt(Entity<CMUCrashDoorButtonComponent> ent, ref CMUDoorButtonAttemptEvent args)
    {
        if (!TryGetShip(ent, out var ship) || ship.Value.Comp.State == CMUCrashShipState.Landed)
            return;

        args.Cancelled = true;
        _popup.PopupEntity(Loc.GetString("cmu-crash-door-sealed"), ent, args.User, PopupType.SmallCaution);
    }

    /// <summary>The ship an entity is aboard, on whichever of its decks.</summary>
    public bool TryGetShip(EntityUid uid, [NotNullWhen(true)] out Entity<CMUCrashShipComponent>? ship)
    {
        ship = null;
        if (Transform(uid).GridUid is not { } grid)
            return false;

        if (TryComp(grid, out DropshipDeckComponent? deck))
            grid = deck.Ship;

        if (!TryComp(grid, out CMUCrashShipComponent? comp))
            return false;

        ship = (grid, comp);
        return true;
    }

    protected void SetState(Entity<CMUCrashShipComponent> ship, CMUCrashShipState state)
    {
        if (ship.Comp.State == state)
            return;

        ship.Comp.State = state;
        Dirty(ship);
    }
}
