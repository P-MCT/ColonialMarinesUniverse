using System.Linq;
using Content.Server.Administration.Logs;
using Content.Server.Explosion.EntitySystems;
using Content.Server.Popups;
using Content.Shared._RMC14.Explosion;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.CMU14.Crash;
using Content.Shared.Damage;
using Content.Shared.Database;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Explosion;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Interaction;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Content.Shared.UserInterface;
using Robust.Server.Audio;
using Robust.Server.Containers;
using Robust.Server.GameObjects;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Crash;

public sealed partial class CMUCrashNukeSystem : EntitySystem
{
    [Dependency] private IAdminLogManager _adminLog = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private AudioSystem _audio = default!;
    [Dependency] private ContainerSystem _container = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private ExplosionSystem _explosion = default!;
    [Dependency] private SharedHandsSystem _hands = default!;
    [Dependency] private CMUCrashPlacementSystem _placement = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private CMUCrashShipSystem _ship = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private UserInterfaceSystem _ui = default!;

    /// <summary>Kept apart from every other explosion, because this one turns every mob it reaches to ash.</summary>
    private static readonly ProtoId<ExplosionPrototype> BlastType = "CMUCrashNuke";
    private static readonly EntProtoId Ash = "Ash";
    private static readonly int DiskCount = Enum.GetValues<CMUCrashDiskColor>().Length;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCrashNukeComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<CMUCrashNukeComponent, InteractUsingEvent>(OnInteractUsing);
        SubscribeLocalEvent<CMUCrashNukeComponent, ActivatableUIOpenAttemptEvent>(OnOpenAttempt);
        SubscribeLocalEvent<CMUCrashNukeComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<CMUCrashNukeComponent, CMUCrashNukeDeployDoAfterEvent>(OnDeployDoAfter);
        SubscribeLocalEvent<CMUCrashNukeComponent, CMUCrashNukeDefuseDoAfterEvent>(OnDefuseDoAfter);
        SubscribeLocalEvent<CMUCrashNukeComponent, ExaminedEvent>(OnExamined);
        SubscribeLocalEvent<MobStateComponent, BeforeExplodeEvent>(OnMobBeforeExplode);
        SubscribeLocalEvent<MobStateComponent, ExplosionDamagePreparingEvent>(OnMobExplosionDamage);

        Subs.BuiEvents<CMUCrashNukeComponent>(CMUCrashNukeUiKey.Key, subs =>
        {
            subs.Event<BoundUIOpenedEvent>((Entity<CMUCrashNukeComponent> ent, ref BoundUIOpenedEvent _) => Refresh(ent));
            subs.Event<CMUCrashNukeToggleSafetyMsg>(OnToggleSafety);
            subs.Event<CMUCrashNukeToggleDeployMsg>(OnToggleDeploy);
            subs.Event<CMUCrashNukeToggleArmedMsg>(OnToggleArmed);
            subs.Event<CMUCrashNukeEjectDisksMsg>(OnEjectDisks);
        });
    }

    private void OnMapInit(Entity<CMUCrashNukeComponent> ent, ref MapInitEvent args)
    {
        Refresh(ent);
    }

    private BaseContainer GetDiskContainer(EntityUid nuke)
        => _container.EnsureContainer<Container>(nuke, CMUCrashNukeComponent.DiskContainerId);

    public List<CMUCrashDiskColor> GetDisks(EntityUid nuke)
    {
        var disks = new List<CMUCrashDiskColor>();
        foreach (var contained in GetDiskContainer(nuke).ContainedEntities)
        {
            if (TryComp(contained, out CMUCrashDiskComponent? disk))
                disks.Add(disk.Color);
        }

        return disks;
    }

    private void OnInteractUsing(Entity<CMUCrashNukeComponent> ent, ref InteractUsingEvent args)
    {
        if (args.Handled || !TryComp(args.Used, out CMUCrashDiskComponent? disk))
            return;

        args.Handled = true;
        if (GetDisks(ent).Contains(disk.Color))
        {
            _popup.PopupEntity(Loc.GetString("cmu-crash-nuke-disk-duplicate"), ent, args.User, PopupType.SmallCaution);
            return;
        }

        if (!_container.Insert(args.Used, GetDiskContainer(ent)))
            return;

        _adminLog.Add(LogType.CMUCrash, LogImpact.Medium,
            $"{args.User:player} inserted {args.Used:disk} into {ent.Owner:nuke} at {_placement.DescribeLocation(ent)}");
        _popup.PopupEntity(Loc.GetString("cmu-crash-nuke-disk-inserted", ("disk", args.Used)), ent, args.User);
        Refresh(ent);
    }

    private void OnOpenAttempt(Entity<CMUCrashNukeComponent> ent, ref ActivatableUIOpenAttemptEvent args)
    {
        if (HasComp<XenoComponent>(args.User))
            args.Cancel();
    }

    private void OnActivate(Entity<CMUCrashNukeComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || ent.Comp.DetonatesAt == null || ent.Comp.Detonated || !HasComp<XenoComponent>(args.User))
            return;

        args.Handled = true;
        var doAfter = new DoAfterArgs(EntityManager, args.User, ent.Comp.DefuseDelay, new CMUCrashNukeDefuseDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString("cmu-crash-nuke-defuse-start", ("user", args.User)), ent, PopupType.LargeCaution);
    }

    private void OnDefuseDoAfter(Entity<CMUCrashNukeComponent> ent, ref CMUCrashNukeDefuseDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled)
            return;

        args.Handled = true;
        Disarm(ent, args.User);
    }

    private void OnToggleSafety(Entity<CMUCrashNukeComponent> ent, ref CMUCrashNukeToggleSafetyMsg args)
    {
        if (ent.Comp.DetonatesAt != null || !HasAllDisks(ent, args.Actor))
            return;

        ent.Comp.Safety = !ent.Comp.Safety;
        _adminLog.Add(LogType.CMUCrash, LogImpact.Medium,
            $"{args.Actor:player} turned the safety of {ent.Owner:nuke} {(ent.Comp.Safety ? "on" : "off")} at {_placement.DescribeLocation(ent)}");
        Beep(ent, ent.Comp.Safety ? ent.Comp.PressSound : ent.Comp.ConfirmSound);
        Refresh(ent);
    }

    private void OnToggleDeploy(Entity<CMUCrashNukeComponent> ent, ref CMUCrashNukeToggleDeployMsg args)
    {
        if (ent.Comp.DetonatesAt != null || !CanDeployHere(ent, args.Actor))
            return;

        Beep(ent, ent.Comp.PressSound);
        _doAfter.TryStartDoAfter(new DoAfterArgs(EntityManager, args.Actor, ent.Comp.DeployDelay, new CMUCrashNukeDeployDoAfterEvent(), ent, ent)
        {
            BreakOnMove = true,
            NeedHand = true,
        });
    }

    private void Beep(Entity<CMUCrashNukeComponent> ent, SoundSpecifier sound)
        => _audio.PlayPvs(sound, ent);

    /// <summary>Tells the user why the device will not do as asked.</summary>
    private void Deny(Entity<CMUCrashNukeComponent> ent, EntityUid user, LocId reason)
    {
        Beep(ent, ent.Comp.DenySound);
        _popup.PopupEntity(Loc.GetString(reason), ent, user, PopupType.SmallCaution);
    }

    public bool CanDeployHere(Entity<CMUCrashNukeComponent> ent, EntityUid user)
    {
        var xform = Transform(ent);
        if (xform.Anchored)
            return true;

        if (xform.GridUid != null && !_ship.TryGetShip(ent, out _))
            return true;

        Deny(ent, user, "cmu-crash-nuke-deploy-ship");
        return false;
    }

    private void OnDeployDoAfter(Entity<CMUCrashNukeComponent> ent, ref CMUCrashNukeDeployDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.DetonatesAt != null || !CanDeployHere(ent, args.User))
            return;

        args.Handled = true;
        var xform = Transform(ent);
        if (xform.Anchored)
            _transform.Unanchor(ent, xform);
        else
            _transform.AnchorEntity(ent, xform);

        _adminLog.Add(LogType.CMUCrash, LogImpact.Medium,
            $"{args.User:player} {(xform.Anchored ? "deployed" : "packed up")} {ent.Owner:nuke} at {_placement.DescribeLocation(ent)}");
        Refresh(ent);
    }

    private void OnToggleArmed(Entity<CMUCrashNukeComponent> ent, ref CMUCrashNukeToggleArmedMsg args)
    {
        if (ent.Comp.DetonatesAt != null)
        {
            Beep(ent, ent.Comp.ConfirmSound);
            Disarm(ent, args.Actor);
            return;
        }

        if (!HasAllDisks(ent, args.Actor))
            return;

        if (ent.Comp.Safety)
        {
            Deny(ent, args.Actor, "cmu-crash-nuke-safety-on");
            return;
        }

        if (!Transform(ent).Anchored)
        {
            Deny(ent, args.Actor, "cmu-crash-nuke-not-deployed");
            return;
        }

        Beep(ent, ent.Comp.ConfirmSound);
        Arm(ent, args.Actor);
    }

    private bool HasAllDisks(Entity<CMUCrashNukeComponent> nuke, EntityUid user)
    {
        if (GetDisks(nuke).Distinct().Count() == DiskCount)
            return true;

        Deny(nuke, user, "cmu-crash-nuke-disks-missing");
        return false;
    }

    public void Arm(Entity<CMUCrashNukeComponent> ent, EntityUid? user)
    {
        if (ent.Comp.DetonatesAt != null)
            return;

        ent.Comp.DetonatesAt = _timing.CurTime + ent.Comp.Timer;

        // Do not call out a time the countdown already starts below.
        ent.Comp.WarningsGiven = ent.Comp.Warnings.Count(warning => warning >= ent.Comp.Timer);

        // Extreme tells the admins online as it happens.
        _adminLog.Add(LogType.CMUCrash, LogImpact.Extreme,
            $"{user:player} armed {ent.Owner:nuke} at {_placement.DescribeLocation(ent)}, detonation in {CMUCrashNukeComponent.FormatTime(ent.Comp.Timer)}");
        Refresh(ent);
        var ev = new CMUCrashNukeArmedEvent(ent, user);
        RaiseLocalEvent(ref ev);
    }

    public void Disarm(Entity<CMUCrashNukeComponent> ent, EntityUid? user)
    {
        if (ent.Comp.DetonatesAt is not { } end || ent.Comp.Detonated)
            return;

        _adminLog.Add(LogType.CMUCrash, LogImpact.High,
            $"{user:player} disarmed {ent.Owner:nuke} at {_placement.DescribeLocation(ent)} with {CMUCrashNukeComponent.FormatTime(end - _timing.CurTime)} left");
        ent.Comp.DetonatesAt = null;
        ent.Comp.Safety = true;
        Refresh(ent);
        var ev = new CMUCrashNukeDisarmedEvent(ent, user);
        RaiseLocalEvent(ref ev);
    }

    private void OnEjectDisks(Entity<CMUCrashNukeComponent> ent, ref CMUCrashNukeEjectDisksMsg args)
    {
        if (ent.Comp.DetonatesAt != null)
            return;

        Beep(ent, ent.Comp.PressSound);
        foreach (var disk in _container.EmptyContainer(GetDiskContainer(ent)))
        {
            _adminLog.Add(LogType.CMUCrash, LogImpact.Medium,
                $"{args.Actor:player} ejected {disk:disk} from {ent.Owner:nuke} at {_placement.DescribeLocation(ent)}");
            _hands.TryPickupAnyHand(args.Actor, disk);
        }

        ent.Comp.Safety = true;
        Refresh(ent);
    }

    private void OnExamined(Entity<CMUCrashNukeComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(CMUCrashNukeComponent)))
        {
            args.PushMarkup(Loc.GetString("cmu-crash-nuke-examine-disks", ("count", GetDisks(ent).Count), ("total", DiskCount)));
            if (ent.Comp.DetonatesAt is { } end)
                args.PushMarkup(Loc.GetString("cmu-crash-nuke-examine-armed", ("time", CMUCrashNukeComponent.FormatTime(end - _timing.CurTime))));
        }
    }

    public bool IsAnyArmed()
    {
        var query = EntityQueryEnumerator<CMUCrashNukeComponent>();
        while (query.MoveNext(out var nuke))
        {
            if (nuke.DetonatesAt != null)
                return true;
        }

        return false;
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<CMUCrashNukeComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.Detonated || comp.DetonatesAt is not { } end)
                continue;

            var left = end - time;
            if (left <= TimeSpan.Zero)
            {
                comp.Detonated = true;
                var detonated = new CMUCrashNukeDetonatedEvent(uid);
                RaiseLocalEvent(ref detonated);
                continue;
            }

            if (comp.WarningsGiven >= comp.Warnings.Count || left > comp.Warnings[comp.WarningsGiven])
                continue;

            var warning = comp.Warnings[comp.WarningsGiven++];
            var ev = new CMUCrashNukeWarningEvent(uid, warning);
            RaiseLocalEvent(ref ev);
        }
    }

    /// <summary>
    ///     Sets off the blast wave. It spreads outwards from the device, which goes with it.
    /// </summary>
    public void Explode(Entity<CMUCrashNukeComponent> ent)
    {
        // Breaking the planet open under everyone would only add holes to a site that is about to be wiped.
        _explosion.QueueExplosion(_transform.GetMapCoordinates(ent),
            BlastType,
            ent.Comp.TotalIntensity,
            ent.Comp.IntensitySlope,
            ent.Comp.MaxIntensity,
            null,
            canCreateVacuum: false);
        QueueDel(ent);
    }

    /// <summary>Before the damage, which would gib some of them first and leave more than ash.</summary>
    private void OnMobBeforeExplode(Entity<MobStateComponent> ent, ref BeforeExplodeEvent args)
    {
        if (args.Id == BlastType)
            AshMob(ent);
    }

    private void OnMobExplosionDamage(Entity<MobStateComponent> ent, ref ExplosionDamagePreparingEvent args)
    {
        // Already ash.
        if (EntityManager.IsQueuedForDeletion(ent))
            args.Damage = new DamageSpecifier();
    }

    /// <summary>
    ///     Turns mobs on these maps to ash: those the blast wave cannot hurt, or has not got to. Only does so many at a
    ///     time, because deleting a whole planet's worth with all they carry freezes the server.
    /// </summary>
    /// <returns>Whether that was everyone.</returns>
    public bool AshMobs(HashSet<MapId> maps, int limit)
    {
        var mobs = new List<EntityUid>();
        var query = EntityQueryEnumerator<MobStateComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out _, out var xform))
        {
            if (!maps.Contains(xform.MapID) || EntityManager.IsQueuedForDeletion(uid))
                continue;

            if (mobs.Count == limit)
                break;

            mobs.Add(uid);
        }

        foreach (var mob in mobs)
        {
            AshMob(mob);
        }

        return mobs.Count < limit;
    }

    /// <summary>Nothing is left but a pile of ash, not even what they carried.</summary>
    private void AshMob(EntityUid mob)
    {
        if (TerminatingOrDeleted(mob) || EntityManager.IsQueuedForDeletion(mob))
            return;

        Spawn(Ash, _transform.GetMoverCoordinates(mob));
        QueueDel(mob);
    }

    private void Refresh(Entity<CMUCrashNukeComponent> ent)
    {
        var deployed = Transform(ent).Anchored;
        _appearance.SetData(ent, CMUCrashNukeVisuals.Deployed, deployed);
        _appearance.SetData(ent, CMUCrashNukeVisuals.Unsafe, !ent.Comp.Safety);
        _appearance.SetData(ent, CMUCrashNukeVisuals.Armed, ent.Comp.DetonatesAt != null);
        _ui.SetUiState(ent.Owner, CMUCrashNukeUiKey.Key,
            new CMUCrashNukeBuiState(GetDisks(ent), ent.Comp.Safety, deployed, ent.Comp.Timer, ent.Comp.DetonatesAt));
    }
}

[ByRefEvent]
public readonly record struct CMUCrashNukeArmedEvent(Entity<CMUCrashNukeComponent> Nuke, EntityUid? User);

[ByRefEvent]
public readonly record struct CMUCrashNukeDisarmedEvent(Entity<CMUCrashNukeComponent> Nuke, EntityUid? User);

[ByRefEvent]
public readonly record struct CMUCrashNukeWarningEvent(EntityUid Nuke, TimeSpan Remaining);

[ByRefEvent]
public readonly record struct CMUCrashNukeDetonatedEvent(EntityUid Nuke);
