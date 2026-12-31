using System.Linq;
using Content.Server.CMU14.Dropship.MultiDeck;
using Content.Server.CMU14.ZLevels.Core;
using Content.Server.Doors.Systems;
using Content.Server.GameTicking;
using Content.Server.Popups;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Events;
using Content.Server.Shuttles.Systems;
using Content.Shared._RMC14.Dialog;
using Content.Shared._RMC14.Doors;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Access.Systems;
using Content.Shared.CMU14.Crash;
using Content.Shared.CMU14.Dropship.MultiDeck;
using Content.Shared.Doors.Components;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Content.Shared.Shuttles.Components;
using Content.Shared.Station.Components;
using Robust.Server.Audio;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;

namespace Content.Server.CMU14.Crash;

/// <summary>
///     Flies the Crash ship: down to its crash site, and off the planet again from the console aboard.
/// </summary>
public sealed partial class CMUCrashShipSystem : SharedCMUCrashShipSystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private DialogSystem _dialog = default!;
    [Dependency] private DoorSystem _door = default!;
    [Dependency] private SharedInteractionSystem _interaction = default!;
    [Dependency] private MultiDeckDropshipSystem _multiDeck = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private ShuttleSystem _shuttle = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private CMUZLevelsSystem _zLevels = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<PostGameMapLoad>(OnGameMapLoad, after: [typeof(CMUZLevelsSystem)]);
        SubscribeLocalEvent<CMUCrashShipComponent, FTLStartedEvent>(OnFTLStarted);
        SubscribeLocalEvent<CMUCrashShipComponent, FTLCompletedEvent>(OnFTLCompleted);
        SubscribeLocalEvent<CMUCrashEvacuationConsoleComponent, ActivateInWorldEvent>(OnConsoleActivate);
        SubscribeLocalEvent<CMUCrashEvacuationConsoleComponent, CMUCrashEvacuationConfirmEvent>(OnConsoleConfirm);
    }

    /// <summary>Ties the levels a game map stacks on such a ship to it, so they fly and land as one.</summary>
    private void OnGameMapLoad(PostGameMapLoad ev)
    {
        foreach (var grid in ev.Grids)
        {
            if (!HasComp<CMUCrashShipComponent>(grid) || Transform(grid).MapUid is not { } map)
                continue;

            var decks = new List<EntityUid>();
            for (var offset = 1; _zLevels.TryMapOffset(map, offset, out var level); offset++)
            {
                if (GetDeck(level.Value) is not { } deck)
                    break;

                decks.Add(deck);
            }

            if (decks.Count > 0)
                _multiDeck.RegisterDecks(grid, decks);
        }
    }

    private EntityUid? GetDeck(EntityUid map)
    {
        var children = Transform(map).ChildEnumerator;
        while (children.MoveNext(out var child))
        {
            if (HasComp<MapGridComponent>(child) && HasComp<BecomesStationComponent>(child))
                return child;
        }

        return null;
    }

    /// <summary>Every deck of the ship, the one that lands on the ground first.</summary>
    public IEnumerable<EntityUid> GetDecks(EntityUid ship)
    {
        yield return ship;
        if (!TryComp(ship, out MultiDeckDropshipComponent? assembly))
            yield break;

        foreach (var (_, deck) in assembly.Decks.OrderBy(deck => deck.Key))
        {
            yield return deck;
        }
    }

    /// <summary>Whether something is on one of the ship's decks.</summary>
    public bool IsAboard(EntityUid uid, EntityUid ship)
        => TryGetShip(uid, out var found) && found.Value.Owner == ship;

    /// <summary>The size of the ship over all its decks, in its own coordinates.</summary>
    public Box2 GetBounds(EntityUid ship)
    {
        var bounds = Comp<MapGridComponent>(ship).LocalAABB;
        foreach (var deck in GetDecks(ship))
        {
            bounds = bounds.Union(Comp<MapGridComponent>(deck).LocalAABB);
        }

        return bounds;
    }

    /// <summary>
    ///     Loops the sound of flight aboard until the ship starts its descent, which brings its own.
    /// </summary>
    public void StartFlightSound(Entity<CMUCrashShipComponent> ship)
    {
        if (ship.Comp.State != CMUCrashShipState.InTransit || ship.Comp.FlightStream != null)
            return;

        // Sound carries between levels by itself, so one loop on every deck would be heard once for each of them.
        var audio = _audio.PlayPvs(ship.Comp.FlightSound, ship);
        _audio.SetGridAudio(audio);
        ship.Comp.FlightStream = audio?.Entity;
    }

    /// <summary>
    ///     Starts a flight, if the ship is free to make one.
    /// </summary>
    public bool TryFly(
        Entity<CMUCrashShipComponent> ship,
        EntityCoordinates target,
        CMUCrashShipState state,
        TimeSpan startup,
        TimeSpan travel)
    {
        if (!TryComp(ship, out ShuttleComponent? shuttle) || HasComp<FTLComponent>(ship))
            return false;

        _shuttle.FTLToCoordinates(ship, shuttle, target, Angle.Zero, (float) startup.TotalSeconds, (float) travel.TotalSeconds);
        if (!TryComp(ship, out FTLComponent? ftl))
            return false;

        // It is already in the air, so falling out of it does not sound like a takeoff.
        if (state == CMUCrashShipState.Descending)
            ftl.StartupStream = _audio.Stop(ftl.StartupStream);

        SetState(ship, state);
        return true;
    }

    private void OnFTLStarted(Entity<CMUCrashShipComponent> ent, ref FTLStartedEvent args)
    {
        ent.Comp.FlightStream = _audio.Stop(ent.Comp.FlightStream);
        QueueDel(ent.Comp.MapMarkerEntity);
        ent.Comp.MapMarkerEntity = null;

        var doors = EntityQueryEnumerator<RMCPodDoorComponent, DoorComponent, TransformComponent>();
        while (doors.MoveNext(out var uid, out var pod, out var door, out var xform))
        {
            if (IsOuterDoor(ent, pod, xform) && door.State == DoorState.Open)
                _door.StartClosing(uid, door);
        }
    }

    private void OnFTLCompleted(Entity<CMUCrashShipComponent> ent, ref FTLCompletedEvent args)
    {
        // The other decks may not have followed yet, and the crash needs the whole ship in place.
        if (TryComp(ent, out MultiDeckDropshipComponent? assembly))
            _multiDeck.Synchronize((ent, assembly));

        switch (ent.Comp.State)
        {
            case CMUCrashShipState.Descending:
                SetState(ent, CMUCrashShipState.Landed);
                OpenOuterDoors(ent);
                MarkOnMap(ent);
                break;
            case CMUCrashShipState.Evacuating:
                SetState(ent, CMUCrashShipState.Evacuated);
                break;
            default:
                return;
        }

        var ev = new CMUCrashShipArrivedEvent(ent);
        RaiseLocalEvent(ref ev);
    }

    private void MarkOnMap(Entity<CMUCrashShipComponent> ent)
    {
        if (Transform(ent).MapUid is not { } planet)
            return;

        // The tactical map only follows what stands on the planet itself, so it goes underneath the ship.
        var center = _transform.ToMapCoordinates(new EntityCoordinates(ent, GetBounds(ent).Center));
        ent.Comp.MapMarkerEntity = Spawn(ent.Comp.MapMarker, new EntityCoordinates(planet, center.Position));
    }

    public bool IsOuterDoor(Entity<CMUCrashShipComponent> ship, RMCPodDoorComponent pod, TransformComponent xform)
        => pod.Id is { } id && ship.Comp.OuterDoors.Contains(id) && GetDecks(ship).Contains(xform.GridUid ?? default);

    private void OpenOuterDoors(Entity<CMUCrashShipComponent> ship)
    {
        var doors = EntityQueryEnumerator<RMCPodDoorComponent, DoorComponent, TransformComponent>();
        while (doors.MoveNext(out var uid, out var pod, out var door, out var xform))
        {
            if (IsOuterDoor(ship, pod, xform) && door.State == DoorState.Closed)
                _door.StartOpening(uid, door);
        }
    }

    private bool TryGetLandedShip(EntityUid console, EntityUid user, out Entity<CMUCrashShipComponent> ship)
    {
        ship = default;
        if (!TryGetShip(console, out var found))
            return false;

        ship = found.Value;

        // The drive is still cooling down for a moment after the crash.
        if (ship.Comp.State == CMUCrashShipState.Landed && !HasComp<FTLComponent>(ship))
            return true;

        _popup.PopupEntity(Loc.GetString("cmu-crash-console-unavailable"), console, user, PopupType.SmallCaution);
        return false;
    }

    /// <summary>Only whoever carries command access gets to move the ship.</summary>
    public bool CanCommand(EntityUid console, EntityUid user)
    {
        if (_access.IsAllowed(user, console))
            return true;

        _popup.PopupEntity(Loc.GetString("cmu-crash-console-denied"), console, user, PopupType.SmallCaution);
        return false;
    }

    private void OnConsoleActivate(Entity<CMUCrashEvacuationConsoleComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || HasComp<XenoComponent>(args.User))
            return;

        args.Handled = true;
        if (!CanCommand(ent, args.User))
            return;

        if (!TryGetLandedShip(ent, args.User, out _))
            return;

        var attempt = new CMUCrashEvacuationPromptEvent("cmu-crash-console-confirm");
        RaiseLocalEvent(ref attempt);
        _dialog.OpenConfirmation(ent, args.User,
            Loc.GetString("cmu-crash-console-title"),
            Loc.GetString(attempt.Message),
            new CMUCrashEvacuationConfirmEvent(GetNetEntity(args.User)));
    }

    private void OnConsoleConfirm(Entity<CMUCrashEvacuationConsoleComponent> ent, ref CMUCrashEvacuationConfirmEvent args)
    {
        if (!TryGetEntity(args.User, out var user) || HasComp<XenoComponent>(user) ||
            !_interaction.InRangeUnobstructed(user.Value, ent.Owner) ||
            !CanCommand(ent, user.Value) ||
            !TryGetLandedShip(ent, user.Value, out var ship))
            return;

        var ev = new CMUCrashEvacuationRequestedEvent(ship, user.Value);
        RaiseLocalEvent(ref ev);
    }
}

/// <summary>Broadcast when the ship reaches the end of a flight. Its state says which one.</summary>
[ByRefEvent]
public readonly record struct CMUCrashShipArrivedEvent(Entity<CMUCrashShipComponent> Ship);

/// <summary>Broadcast to choose what the console warns the user about before launching.</summary>
[ByRefEvent]
public record struct CMUCrashEvacuationPromptEvent(LocId Message);

/// <summary>Broadcast once a user has confirmed the launch.</summary>
[ByRefEvent]
public readonly record struct CMUCrashEvacuationRequestedEvent(Entity<CMUCrashShipComponent> Ship, EntityUid User);
