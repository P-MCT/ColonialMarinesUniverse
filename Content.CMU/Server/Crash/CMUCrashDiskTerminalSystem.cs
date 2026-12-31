using Content.Server.Popups;
using Content.Shared._RMC14.Power;
using Content.Shared._RMC14.Xenonids;
using Content.Shared.Chat;
using Content.Shared.CMU14.Crash;
using Content.Shared.DoAfter;
using Content.Shared.Examine;
using Content.Shared.Interaction;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Random;
using Robust.Shared.Timing;

namespace Content.Server.CMU14.Crash;

public sealed partial class CMUCrashDiskTerminalSystem : EntitySystem
{
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private SharedChatSystem _chat = default!;
    [Dependency] private SharedDoAfterSystem _doAfter = default!;
    [Dependency] private PopupSystem _popup = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private SharedRMCPowerSystem _rmcPower = default!;
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<CMUCrashDiskTerminalComponent, ActivateInWorldEvent>(OnActivate);
        SubscribeLocalEvent<CMUCrashDiskTerminalComponent, CMUCrashDiskSegmentDoAfterEvent>(OnSegmentDoAfter);
        SubscribeLocalEvent<CMUCrashDiskTerminalComponent, CMUCrashDiskPrintDoAfterEvent>(OnPrintDoAfter);
        SubscribeLocalEvent<CMUCrashDiskTerminalComponent, ExaminedEvent>(OnExamined);
    }

    /// <summary>
    ///     Lets a terminal run on its own battery, for planets with nowhere powered to put it.
    /// </summary>
    public void SetRequiresPower(Entity<CMUCrashDiskTerminalComponent> ent, bool requiresPower)
    {
        ent.Comp.RequiresPower = requiresPower;
        Dirty(ent);
    }

    private bool HasPower(Entity<CMUCrashDiskTerminalComponent> ent)
        => !ent.Comp.RequiresPower || _rmcPower.IsPowered(ent);

    private string GetBusyMessage(TimeSpan end)
        => Loc.GetString("cmu-crash-terminal-busy", ("seconds", Math.Max((int) Math.Ceiling((end - _timing.CurTime).TotalSeconds), 0)));

    private void OnActivate(Entity<CMUCrashDiskTerminalComponent> ent, ref ActivateInWorldEvent args)
    {
        if (args.Handled || !args.Complex || HasComp<XenoComponent>(args.User))
            return;

        args.Handled = true;
        if (!HasPower(ent))
        {
            _popup.PopupEntity(Loc.GetString("rmc-machines-unpowered"), ent, args.User, PopupType.SmallCaution);
            return;
        }

        if (ent.Comp.SegmentEndsAt is { } end)
        {
            _popup.PopupEntity(GetBusyMessage(end), ent, args.User);
            return;
        }

        var printing = ent.Comp.CompletedSegments >= ent.Comp.Segments;
        DoAfterEvent ev = printing ? new CMUCrashDiskPrintDoAfterEvent() : new CMUCrashDiskSegmentDoAfterEvent();
        var delay = printing ? ent.Comp.PrintDelay : ent.Comp.StartDelay;
        var doAfter = new DoAfterArgs(EntityManager, args.User, delay, ev, ent, ent)
        {
            BreakOnMove = true,
            BreakOnDamage = true,
            NeedHand = true,
        };

        if (_doAfter.TryStartDoAfter(doAfter))
            _popup.PopupEntity(Loc.GetString(printing ? "cmu-crash-terminal-print-start" : "cmu-crash-terminal-segment-start"), ent, args.User);
    }

    private void OnSegmentDoAfter(Entity<CMUCrashDiskTerminalComponent> ent, ref CMUCrashDiskSegmentDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.SegmentEndsAt != null ||
            ent.Comp.CompletedSegments >= ent.Comp.Segments || !HasPower(ent))
            return;

        args.Handled = true;
        ent.Comp.SegmentEndsAt = _timing.CurTime + ent.Comp.SegmentDuration;
        ent.Comp.NextChatter = _timing.CurTime + ent.Comp.ChatterInterval;
        Dirty(ent);
        Say(ent, Loc.GetString("cmu-crash-terminal-segment-running",
            ("segment", ent.Comp.CompletedSegments + 1),
            ("total", ent.Comp.Segments)));

        if (ent.Comp.Started)
            return;

        ent.Comp.Started = true;
        var ev = new CMUCrashDiskTerminalStartedEvent(ent);
        RaiseLocalEvent(ref ev);
    }

    private void OnPrintDoAfter(Entity<CMUCrashDiskTerminalComponent> ent, ref CMUCrashDiskPrintDoAfterEvent args)
    {
        if (args.Cancelled || args.Handled || ent.Comp.CompletedSegments < ent.Comp.Segments || !HasPower(ent))
            return;

        args.Handled = true;

        // The segments stay decrypted, so a lost disk can always be printed again.
        var disk = Spawn(ent.Comp.Disk, Transform(ent).Coordinates);
        _audio.PlayPvs(ent.Comp.SegmentSound, ent);
        Say(ent, Loc.GetString("cmu-crash-terminal-printed", ("disk", disk)));
        var ev = new CMUCrashDiskPrintedEvent(ent, disk, args.User, ent.Comp.Printed);
        ent.Comp.Printed = true;
        RaiseLocalEvent(ref ev);
    }

    private void OnExamined(Entity<CMUCrashDiskTerminalComponent> ent, ref ExaminedEvent args)
    {
        using (args.PushGroup(nameof(CMUCrashDiskTerminalComponent)))
        {
            args.PushMarkup(Loc.GetString("cmu-crash-terminal-examine",
                ("done", ent.Comp.CompletedSegments),
                ("total", ent.Comp.Segments)));

            if (!HasPower(ent))
                args.PushMarkup(Loc.GetString("cmu-crash-terminal-examine-unpowered"));
            else if (ent.Comp.SegmentEndsAt is { } end)
                args.PushMarkup(GetBusyMessage(end));
            else if (ent.Comp.CompletedSegments >= ent.Comp.Segments)
                args.PushMarkup(Loc.GetString("cmu-crash-terminal-examine-ready"));
            else
                args.PushMarkup(Loc.GetString("cmu-crash-terminal-examine-idle"));
        }
    }

    public override void Update(float frameTime)
    {
        var time = _timing.CurTime;
        var query = EntityQueryEnumerator<CMUCrashDiskTerminalComponent>();
        while (query.MoveNext(out var uid, out var comp))
        {
            if (comp.SegmentEndsAt is not { } end)
                continue;

            var ent = new Entity<CMUCrashDiskTerminalComponent>(uid, comp);
            if (!HasPower(ent))
            {
                comp.SegmentEndsAt = null;
                Dirty(ent);
                _popup.PopupEntity(Loc.GetString("cmu-crash-terminal-power-lost"), uid, PopupType.MediumCaution);
                continue;
            }

            if (time >= end)
            {
                comp.SegmentEndsAt = null;
                comp.CompletedSegments++;
                Dirty(ent);
                _audio.PlayPvs(comp.SegmentSound, uid);
                Say(ent, Loc.GetString(comp.CompletedSegments >= comp.Segments
                    ? "cmu-crash-terminal-ready"
                    : "cmu-crash-terminal-segment-done",
                    ("segment", comp.CompletedSegments),
                    ("total", comp.Segments)));
                continue;
            }

            if (time < comp.NextChatter || comp.ChatterLines <= 0)
                continue;

            comp.NextChatter = time + comp.ChatterInterval;
            Say(ent, Loc.GetString($"cmu-crash-terminal-chatter-{_random.Next(1, comp.ChatterLines + 1)}"));
        }
    }

    private void Say(EntityUid terminal, string message)
        => _chat.TrySendInGameICMessage(terminal, message, InGameICChatType.Speak, hideChat: true, hideLog: true, checkRadioPrefix: false);
}

/// <summary>Broadcast the first time a terminal starts decrypting.</summary>
[ByRefEvent]
public readonly record struct CMUCrashDiskTerminalStartedEvent(EntityUid Terminal);

/// <summary>
///     Broadcast when a terminal prints an authentication disk.
/// </summary>
[ByRefEvent]
public readonly record struct CMUCrashDiskPrintedEvent(EntityUid Terminal, EntityUid Disk, EntityUid User, bool Reprint);
