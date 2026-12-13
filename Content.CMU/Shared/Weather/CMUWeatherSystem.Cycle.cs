using System.Diagnostics.CodeAnalysis;
using System.Numerics;
using Content.Shared._RMC14.Dropship;
using Content.Shared._RMC14.Light;
using Content.Shared._RMC14.Marines.Announce;
using Content.Shared._RMC14.Xenonids;
using Content.Shared._RMC14.Xenonids.Announce;
using Content.Shared.Ghost.Components;
using Content.Shared.Light.Components;
using Content.Shared.Mobs.Components;
using Content.Shared.Popups;
using Robust.Shared.Audio;
using Robust.Shared.Containers;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     The weather cycle, on top of the status-effect weather.
///     A cycle runs idle -> warning -> running -> cooldown. It lives on the ground map of a z-network
///     (see <c>CMUZLevelWeatherSystem</c>) and its weather, warnings, sirens and effects cover every floor.
/// </summary>
public sealed partial class CMUWeatherSystem
{
    private static readonly TimeSpan WeatherEffectInterval = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan WeatherCleanInterval = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan WeatherEffectMessageMinDelay = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan WeatherEffectMessageMaxDelay = TimeSpan.FromSeconds(120);

    private static readonly SoundSpecifier MarineWeatherWarningSound =
        new SoundPathSpecifier("/Audio/_RMC14/Effects/radiostatic.ogg", AudioParams.Default.WithVolume(-4));

    private static readonly SoundSpecifier XenoWeatherWarningSound =
        new SoundPathSpecifier("/Audio/_RMC14/Xeno/alien_distantroar_3.ogg", AudioParams.Default.WithVolume(-4));

    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedMarineAnnounceSystem _marineAnnounce = default!;
    [Dependency] private SharedXenoAnnounceSystem _xenoAnnounce = default!;
    [Dependency] private EntityLookupSystem _lookup = default!;
    [Dependency] private SharedContainerSystem _container = default!;

    // Weather blockers can cover part of a tile, so they are checked by point against sprite bounds.
    private readonly HashSet<Entity<CMUBlockWeatherComponent>> _weatherBlockers = new();

    private void InitializeCycle()
    {
        SubscribeLocalEvent<CMUWeatherCycleComponent, ComponentShutdown>(OnCycleShutdown);
        SubscribeLocalEvent<DropshipLandedOnPlanetEvent>(OnDropshipLandedOnPlanet);
    }

    private void ResetCycle(Entity<CMUWeatherCycleComponent> ent)
    {
        EnsureComp<RMCAmbientLightComponent>(ent);
        EnsureComp<RMCAmbientLightEffectsComponent>(ent);

        ent.Comp.State = CMUWeatherCycleState.Idle;
        ent.Comp.CurrentScreenOverlay = CMUWeatherScreenOverlay.None;
        ent.Comp.CurrentEventIndex = null;
        ent.Comp.ForcedEvent = null;
        ent.Comp.AdminForcedEvent = false;
        ent.Comp.CheckCooldown = ent.Comp.MinTimeBetweenEvents > TimeSpan.Zero
            ? _random.Next(ent.Comp.MinTimeBetweenEvents)
            : TimeSpan.Zero;
        ent.Comp.WarningRemaining = TimeSpan.Zero;
        ent.Comp.EventRemaining = TimeSpan.Zero;
        ent.Comp.LightningCooldown = TimeSpan.Zero;
        ent.Comp.EffectCooldown = WeatherEffectInterval;
        ent.Comp.CleanCooldown = WeatherCleanInterval;
        ent.Comp.FirstDropComplete = false;
        ent.Comp.EventStartedAt = TimeSpan.Zero;
        Dirty(ent);
    }

    private void OnDropshipLandedOnPlanet(ref DropshipLandedOnPlanetEvent ev)
    {
        if (_net.IsClient)
            return;

        var mapId = Transform(ev.Dropship.Owner).MapID;
        var weatherQuery = EntityQueryEnumerator<CMUWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var cycle))
        {
            if (cycle.FirstDropComplete || !_zLevels.IsSameZNetwork(mapId, Transform(uid).MapID))
                continue;

            cycle.FirstDropComplete = true;
            Dirty(uid, cycle);
        }
    }

    private void UpdateCycles(float frameTime)
    {
        if (_net.IsClient)
            return;

        var delta = TimeSpan.FromSeconds(frameTime);
        var weatherQuery = EntityQueryEnumerator<CMUWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var cycle))
        {
            switch (cycle.State)
            {
                case CMUWeatherCycleState.Idle:
                    UpdateIdle((uid, cycle), delta);
                    break;
                case CMUWeatherCycleState.Warning:
                    UpdateWarning((uid, cycle), delta);
                    break;
                case CMUWeatherCycleState.Running:
                    UpdateRunning((uid, cycle), delta);
                    break;
                case CMUWeatherCycleState.Cooldown:
                    UpdateCooldown((uid, cycle), delta);
                    break;
            }
        }
    }

    private void UpdateIdle(Entity<CMUWeatherCycleComponent> ent, TimeSpan delta)
    {
        // A held cycle, or one with nothing to roll, waits for an admin.
        if (ent.Comp.CyclePaused || ent.Comp.WeatherEvents.Count == 0)
            return;

        ent.Comp.CheckCooldown -= delta;
        if (ent.Comp.CheckCooldown > TimeSpan.Zero)
            return;

        if (!_random.Prob(Math.Clamp(ent.Comp.StartChance, 0, 1)))
        {
            ent.Comp.CheckCooldown = GetCheckDelay(ent.Comp);
            Dirty(ent);
            return;
        }

        StartWarning(ent, _random.Next(ent.Comp.WeatherEvents.Count), null, false, false);
    }

    private void UpdateWarning(Entity<CMUWeatherCycleComponent> ent, TimeSpan delta)
    {
        // The warning gives sirens and announcements time to play before the weather starts.
        ent.Comp.WarningRemaining -= delta;
        if (ent.Comp.WarningRemaining > TimeSpan.Zero)
            return;

        StartWeather(ent);
    }

    private void UpdateRunning(Entity<CMUWeatherCycleComponent> ent, TimeSpan delta)
    {
        if (!TryGetCurrentEvent(ent.Comp, out var weatherEvent))
        {
            EndWeather(ent);
            return;
        }

        if (weatherEvent.Duration > TimeSpan.Zero)
        {
            ent.Comp.EventRemaining -= delta;
            if (ent.Comp.EventRemaining <= TimeSpan.Zero)
            {
                EndWeather(ent);
                return;
            }
        }

        ent.Comp.LightningCooldown -= delta;
        if (ent.Comp.LightningCooldown <= TimeSpan.Zero)
        {
            HandleLightning(ent, weatherEvent);
            ent.Comp.LightningCooldown = weatherEvent.LightningCooldownDuration;
        }

        UpdateWeatherWork(ent, weatherEvent, delta);
    }

    private void UpdateCooldown(Entity<CMUWeatherCycleComponent> ent, TimeSpan delta)
    {
        // Cooldown keeps random weather from restarting right after an event ends.
        ent.Comp.CheckCooldown -= delta;
        if (ent.Comp.CheckCooldown > TimeSpan.Zero)
            return;

        ent.Comp.State = CMUWeatherCycleState.Idle;
        ent.Comp.CheckCooldown = TimeSpan.Zero;
        Dirty(ent);
    }

    private void StartWarning(
        Entity<CMUWeatherCycleComponent> ent,
        int? eventIndex,
        CMUWeatherEvent? forcedEvent,
        bool skipWarning,
        bool adminForced)
    {
        ent.Comp.CurrentEventIndex = eventIndex;
        ent.Comp.ForcedEvent = forcedEvent;
        ent.Comp.AdminForcedEvent = adminForced;
        ent.Comp.WarningRemaining = skipWarning ? TimeSpan.Zero : ent.Comp.WarnTime;
        ent.Comp.State = CMUWeatherCycleState.Warning;

        if (ent.Comp.WarningRemaining > TimeSpan.Zero && TryGetCurrentEvent(ent.Comp, out var weatherEvent))
            SendWeatherWarning(ent, weatherEvent);

        Dirty(ent);

        if (ent.Comp.WarningRemaining <= TimeSpan.Zero)
            StartWeather(ent);
    }

    private void StartWeather(Entity<CMUWeatherCycleComponent> ent)
    {
        if (!TryGetCurrentEvent(ent.Comp, out var weatherEvent) ||
            !_proto.HasIndex(weatherEvent.WeatherType))
        {
            if (weatherEvent != null)
                Log.Error($"Unable to find weather prototype {weatherEvent.WeatherType} for {ToPrettyString(ent)}.");

            ent.Comp.State = CMUWeatherCycleState.Idle;
            ent.Comp.CurrentScreenOverlay = CMUWeatherScreenOverlay.None;
            ent.Comp.CurrentEventIndex = null;
            ent.Comp.ForcedEvent = null;
            ent.Comp.CheckCooldown = GetCheckDelay(ent.Comp);
            Dirty(ent);
            return;
        }

        var duration = weatherEvent.Duration > TimeSpan.Zero ? weatherEvent.Duration : (TimeSpan?) null;
        ent.Comp.State = CMUWeatherCycleState.Running;
        ent.Comp.CurrentScreenOverlay = weatherEvent.ScreenOverlay;
        ent.Comp.EventRemaining = weatherEvent.Duration;
        ent.Comp.LightningCooldown = TimeSpan.Zero;
        ent.Comp.EffectCooldown = WeatherEffectInterval;
        ent.Comp.CleanCooldown = WeatherCleanInterval;
        ent.Comp.EventStartedAt = _timing.CurTime;
        // One-shot interactions such as acid dilution key off this so they don't shrink every tick.
        ent.Comp.EventSequence++;
        SetNetworkWeather(ent, weatherEvent.WeatherType, duration);
        Dirty(ent);

        var ev = new CMUWeatherStartedEvent(ent,
            Transform(ent).MapID,
            GetEventDisplayName(weatherEvent),
            duration,
            ent.Comp.AdminForcedEvent);
        RaiseLocalEvent(ref ev);
    }

    private void EndWeather(Entity<CMUWeatherCycleComponent> ent)
    {
        _weatherWork.Remove(ent);
        var hasEvent = TryGetCurrentEvent(ent.Comp, out var weatherEvent);
        var running = ent.Comp.State == CMUWeatherCycleState.Running;
        var elapsed = hasEvent && running && ent.Comp.EventStartedAt > TimeSpan.Zero
            ? _timing.CurTime - ent.Comp.EventStartedAt
            : (TimeSpan?) null;
        var adminForced = ent.Comp.AdminForcedEvent;

        // A warning that never started its weather has nothing to clear.
        if (running)
            SetNetworkWeather(ent, null, null);

        ent.Comp.State = CMUWeatherCycleState.Cooldown;
        ent.Comp.CurrentScreenOverlay = CMUWeatherScreenOverlay.None;
        ent.Comp.CurrentEventIndex = null;
        ent.Comp.ForcedEvent = null;
        ent.Comp.AdminForcedEvent = false;
        ent.Comp.CheckCooldown = ent.Comp.MinTimeBetweenEvents;
        ent.Comp.WarningRemaining = TimeSpan.Zero;
        ent.Comp.EventRemaining = TimeSpan.Zero;
        ent.Comp.LightningCooldown = TimeSpan.Zero;
        ent.Comp.EffectCooldown = WeatherEffectInterval;
        ent.Comp.CleanCooldown = WeatherCleanInterval;
        ent.Comp.EventStartedAt = TimeSpan.Zero;
        Dirty(ent);

        if (hasEvent && running)
        {
            var ev = new CMUWeatherEndedEvent(ent, Transform(ent).MapID, GetEventDisplayName(weatherEvent!), elapsed, adminForced);
            RaiseLocalEvent(ref ev);
        }
    }

    #region Admin API

    /// <summary>
    ///     Queues one of the cycle's own events. <paramref name="skipWarning"/> starts it straight away.
    /// </summary>
    public bool TryStartWeatherEvent(Entity<CMUWeatherCycleComponent> ent, int eventIndex, bool skipWarning, out string message)
    {
        if (eventIndex < 0 || eventIndex >= ent.Comp.WeatherEvents.Count)
        {
            message = Loc.GetString("cmu-weather-command-index-out-of-range", ("index", eventIndex));
            return false;
        }

        return TryStartWeatherEvent(ent, ent.Comp.WeatherEvents[eventIndex].Clone(), skipWarning, out message);
    }

    /// <summary>
    ///     Queues an event that does not need to be in the cycle's list, such as one built in the admin panel.
    /// </summary>
    public bool TryStartWeatherEvent(Entity<CMUWeatherCycleComponent> ent, CMUWeatherEvent weatherEvent, bool skipWarning, out string message)
    {
        var mapId = Transform(ent).MapID;
        if (ent.Comp.State is CMUWeatherCycleState.Warning or CMUWeatherCycleState.Running)
        {
            message = Loc.GetString("cmu-weather-command-already-active", ("state", ent.Comp.State), ("map", mapId));
            return false;
        }

        if (!_proto.HasIndex(weatherEvent.WeatherType))
        {
            message = Loc.GetString("cmu-weather-admin-unknown-weather", ("weather", weatherEvent.WeatherType.Id));
            return false;
        }

        StartWarning(ent, null, weatherEvent, skipWarning, true);
        message = Loc.GetString("cmu-weather-command-started", ("weather", GetEventDisplayName(weatherEvent)), ("map", mapId));
        return true;
    }

    public bool TryEndWeather(Entity<CMUWeatherCycleComponent> ent, out string message)
    {
        var mapId = Transform(ent).MapID;
        if (ent.Comp.State is not (CMUWeatherCycleState.Warning or CMUWeatherCycleState.Running))
        {
            message = Loc.GetString("cmu-weather-command-no-active", ("map", mapId));
            return false;
        }

        EndWeather(ent);
        message = Loc.GetString("cmu-weather-command-ended", ("map", mapId));
        return true;
    }

    /// <summary>
    ///     Sends the cycle back to idle with its next roll due now, skipping any cooldown.
    /// </summary>
    public void RollNow(Entity<CMUWeatherCycleComponent> ent)
    {
        if (ent.Comp.State is CMUWeatherCycleState.Warning or CMUWeatherCycleState.Running)
            return;

        ent.Comp.State = CMUWeatherCycleState.Idle;
        ent.Comp.CheckCooldown = TimeSpan.Zero;
        Dirty(ent);
    }

    public void SetCycleSettings(
        Entity<CMUWeatherCycleComponent> ent,
        bool paused,
        TimeSpan warnTime,
        TimeSpan minTimeBetweenEvents,
        TimeSpan minTimeBetweenChecks,
        TimeSpan minCheckVariance,
        float startChance)
    {
        ent.Comp.CyclePaused = paused;
        ent.Comp.WarnTime = Max(warnTime, TimeSpan.Zero);
        ent.Comp.MinTimeBetweenEvents = Max(minTimeBetweenEvents, TimeSpan.Zero);
        ent.Comp.MinTimeBetweenChecks = Max(minTimeBetweenChecks, TimeSpan.Zero);
        ent.Comp.MinCheckVariance = Max(minCheckVariance, TimeSpan.Zero);
        ent.Comp.StartChance = Math.Clamp(startChance, 0, 1);

        // Shorten a pending wait that is now longer than the new settings allow.
        if (ent.Comp.State == CMUWeatherCycleState.Cooldown && ent.Comp.CheckCooldown > ent.Comp.MinTimeBetweenEvents)
            ent.Comp.CheckCooldown = ent.Comp.MinTimeBetweenEvents;

        Dirty(ent);

        static TimeSpan Max(TimeSpan a, TimeSpan b) => a > b ? a : b;
    }

    public void SetFirstDropComplete(Entity<CMUWeatherCycleComponent> ent, bool complete)
    {
        ent.Comp.FirstDropComplete = complete;
        Dirty(ent);
    }

    /// <summary>
    ///     Sounds every siren on the cycle's z-network for the given kind. Returns how many sounded.
    /// </summary>
    public int TestSirens(Entity<CMUWeatherCycleComponent> ent, CMUWeatherSirenKind kind)
    {
        return PlayWeatherSirens(GetCycleMapIds(ent), kind);
    }

    /// <summary>
    ///     Adds an empty cycle to a map, so admins can run weather on maps that shipped without one.
    ///     Floors of a z-network share their ground map's cycle.
    /// </summary>
    public Entity<CMUWeatherCycleComponent> EnsureCycle(EntityUid mapUid)
    {
        foreach (var map in _zLevels.GetAllNetworkMaps(mapUid))
        {
            if (TryComp(map, out CMUWeatherCycleComponent? existing))
                return (map, existing);
        }

        var cycle = EnsureComp<CMUWeatherCycleComponent>(mapUid);
        // An empty cycle must not roll on its own; admins start its weather.
        cycle.CyclePaused = cycle.WeatherEvents.Count == 0;
        Dirty(mapUid, cycle);
        return (mapUid, cycle);
    }

    public bool TryGetCycle(MapId mapId, out Entity<CMUWeatherCycleComponent> cycle)
    {
        var weatherQuery = EntityQueryEnumerator<CMUWeatherCycleComponent>();
        while (weatherQuery.MoveNext(out var uid, out var comp))
        {
            if (!_zLevels.IsSameZNetwork(mapId, Transform(uid).MapID))
                continue;

            cycle = (uid, comp);
            return true;
        }

        cycle = default;
        return false;
    }

    public string GetWeatherStatus(Entity<CMUWeatherCycleComponent> ent)
    {
        var status = Loc.GetString("cmu-weather-command-status",
            ("map", Transform(ent).MapID),
            ("state", ent.Comp.State));

        if (TryGetCurrentEvent(ent.Comp, out var weatherEvent))
        {
            var seconds = ent.Comp.State == CMUWeatherCycleState.Warning
                ? ent.Comp.WarningRemaining
                : ent.Comp.EventRemaining;
            status = Loc.GetString("cmu-weather-command-status-event",
                ("status", status),
                ("weather", GetEventDisplayName(weatherEvent)),
                ("seconds", (int) Math.Max(seconds.TotalSeconds, 0)));
        }

        return Loc.GetString(ent.Comp.FirstDropComplete
                ? "cmu-weather-command-status-first-drop-complete"
                : "cmu-weather-command-status-waiting-first-drop",
            ("status", status));
    }

    public bool TryGetCurrentEvent(CMUWeatherCycleComponent cycle, [NotNullWhen(true)] out CMUWeatherEvent? weatherEvent)
    {
        weatherEvent = null;
        if (cycle.ForcedEvent != null)
        {
            weatherEvent = cycle.ForcedEvent;
            return true;
        }

        if (cycle.CurrentEventIndex is not { } index || index < 0 || index >= cycle.WeatherEvents.Count)
            return false;

        weatherEvent = cycle.WeatherEvents[index];
        return true;
    }

    public string GetEventDisplayName(CMUWeatherEvent weatherEvent)
    {
        if (weatherEvent.DisplayName == null)
            return weatherEvent.Name;

        return Loc.TryGetString(weatherEvent.DisplayName, out var localized)
            ? localized
            : weatherEvent.DisplayName;
    }

    public static string FormatWeatherDuration(TimeSpan duration)
    {
        if (duration <= TimeSpan.Zero)
            return Robust.Shared.Localization.Loc.GetString("cmu-weather-admin-permanent");

        var totalSeconds = (int) Math.Ceiling(duration.TotalSeconds);
        var minutes = totalSeconds / 60;
        var seconds = totalSeconds % 60;

        if (minutes > 0 && seconds > 0)
            return $"{minutes}m {seconds}s";

        return minutes > 0 ? $"{minutes}m" : $"{seconds}s";
    }

    #endregion

    #region Screen overlay and exposure

    /// <summary>
    ///     The strongest screen overlay from any running cycle on this map's z-network.
    /// </summary>
    public bool TryGetCurrentScreenOverlay(MapId mapId, out CMUWeatherScreenOverlay overlay)
    {
        overlay = CMUWeatherScreenOverlay.None;

        var weatherQuery = EntityQueryEnumerator<CMUWeatherCycleComponent, TransformComponent>();
        while (weatherQuery.MoveNext(out _, out var cycle, out var xform))
        {
            if (cycle.State != CMUWeatherCycleState.Running ||
                cycle.CurrentScreenOverlay == CMUWeatherScreenOverlay.None ||
                (byte) cycle.CurrentScreenOverlay <= (byte) overlay ||
                !_zLevels.IsSameZNetwork(mapId, xform.MapID))
            {
                continue;
            }

            overlay = cycle.CurrentScreenOverlay;
        }

        return overlay != CMUWeatherScreenOverlay.None;
    }

    /// <summary>
    ///     How far an exposed mob can examine, from the clear part of the screen overlay.
    /// </summary>
    public bool TryGetCurrentExamineRange(MapId mapId, out float range)
    {
        range = float.MaxValue;
        if (!TryGetCurrentScreenOverlay(mapId, out var overlay))
            return false;

        range = CMUWeatherScreenOverlayData.GetClearRange(overlay);
        return true;
    }

    /// <summary>
    ///     Whether weather reaches this entity: its tile is open to the sky, no weather blocker is over it,
    ///     and it is not inside anything.
    /// </summary>
    public bool IsWeatherExposed(EntityUid uid)
    {
        if (!TryComp(uid, out TransformComponent? xform) || _container.IsEntityInContainer(uid))
            return false;

        if (!TryGetWeatherTile(uid, xform, out var grid, out var tile))
            return false;

        if (IsUnderWeatherBlocker(xform.MapID, _transform.GetMapCoordinates(uid, xform).Position))
            return false;

        return _weather.CanWeatherAffect(new Entity<MapGridComponent?, RoofComponent?>(grid.Owner, grid.Comp, null), tile);
    }

    private bool IsUnderWeatherBlocker(MapId mapId, Vector2 position)
    {
        // Blockers use sprite bounds, so small shelters can block weather without changing whole tiles.
        _weatherBlockers.Clear();
        var radius = CMUWeatherScreenOverlayData.BlockerLookupRadius;
        var bounds = new Box2(position - new Vector2(radius, radius), position + new Vector2(radius, radius));
        _lookup.GetEntitiesIntersecting(mapId, bounds, _weatherBlockers, LookupFlags.Uncontained);

        foreach (var blocker in _weatherBlockers)
        {
            if (!TryComp(blocker.Owner, out TransformComponent? xform))
                continue;

            var blockerBounds = _lookup.GetAABBNoContainer(blocker.Owner,
                _transform.GetWorldPosition(xform),
                _transform.GetWorldRotation(xform));

            if (blockerBounds.Contains(position))
                return true;
        }

        return false;
    }

    private bool TryGetWeatherTile(EntityUid uid, TransformComponent xform, out Entity<MapGridComponent> grid, out TileRef tile)
    {
        grid = default;
        tile = default;

        var coords = _transform.GetMoverCoordinates(uid, xform);
        if (_transform.GetGrid(coords) is not { } gridUid ||
            !TryComp(gridUid, out MapGridComponent? gridComp) ||
            !_mapSystem.TryGetTileRef(gridUid, gridComp, coords, out tile))
        {
            return false;
        }

        grid = (gridUid, gridComp);
        return true;
    }

    /// <summary>
    ///     Every map the cycle's weather covers: its own map and the rest of its z-network.
    /// </summary>
    public HashSet<MapId> GetCycleMapIds(EntityUid cycle)
    {
        return _zLevels.GetAllNetworkMapIds(Transform(cycle).MapID);
    }

    #endregion

    #region Warnings

    private TimeSpan GetCheckDelay(CMUWeatherCycleComponent cycle)
    {
        var delay = cycle.MinTimeBetweenChecks;
        if (cycle.MinCheckVariance > TimeSpan.Zero)
            delay += _random.Next(cycle.MinCheckVariance) - TimeSpan.FromTicks(cycle.MinCheckVariance.Ticks / 2);

        return delay > TimeSpan.Zero ? delay : TimeSpan.Zero;
    }

    private void SendWeatherWarning(Entity<CMUWeatherCycleComponent> ent, CMUWeatherEvent weatherEvent)
    {
        if (weatherEvent.WarningMode == CMUWeatherWarningMode.None)
            return;

        var mapIds = GetCycleMapIds(ent);
        var sirenKind = weatherEvent.WarningSirenKind ??
                        (weatherEvent.WarningMode == CMUWeatherWarningMode.SirenOnly ? CMUWeatherSirenKind.Weather : null);
        var sirens = sirenKind is { } kind ? PlayWeatherSirens(mapIds, kind) : 0;

        if (weatherEvent.WarningMode == CMUWeatherWarningMode.SirenOnly && sirens > 0)
            return;

        if (weatherEvent.WarningSound is { } warningSound)
            _audio.PlayGlobal(_audio.ResolveSound(warningSound), NetworkFilter(mapIds), true);

        SendFactionWeatherWarnings(ent, mapIds, weatherEvent);
    }

    private void SendFactionWeatherWarnings(EntityUid cycle, HashSet<MapId> mapIds, CMUWeatherEvent weatherEvent)
    {
        var displayName = GetEventDisplayName(weatherEvent);
        var ev = new CMUWeatherFactionWarningEvent(cycle, Transform(cycle).MapID, displayName);
        RaiseLocalEvent(ref ev);

        bool OnNetwork(EntityUid uid) =>
            TryComp(uid, out TransformComponent? xform) && mapIds.Contains(xform.MapID);

        // CMU14: weather reaches everyone on the planet, not only marines, so colonists and survivors hear it too.
        var marineMessage = Loc.GetString("cmu-weather-warning-marine", ("weather", displayName));
        var marineFilter = Filter.Empty().AddWhereAttachedEntity(e =>
            OnNetwork(e) &&
            HasComp<MobStateComponent>(e) &&
            !HasComp<XenoComponent>(e) &&
            !HasComp<GhostComponent>(e));

        _marineAnnounce.AnnounceToMarines(marineMessage, MarineWeatherWarningSound, marineFilter, excludeSurvivors: false);

        var xenoMessage = Loc.GetString("cmu-weather-warning-xeno", ("weather", displayName));
        var xenoFilter = Filter.Empty().AddWhereAttachedEntity(e => OnNetwork(e) && HasComp<XenoComponent>(e));

        _xenoAnnounce.Announce(default,
            xenoFilter,
            xenoMessage,
            _xenoAnnounce.WrapHive(xenoMessage),
            XenoWeatherWarningSound,
            includeGhosts: false);
    }

    private int PlayWeatherSirens(HashSet<MapId> mapIds, CMUWeatherSirenKind kind)
    {
        var played = 0;
        var popupRecipients = new Dictionary<ICommonSession, (EntityUid Recipient, string Message, float DistanceSquared)>();
        var query = EntityQueryEnumerator<CMUWeatherSirenComponent, TransformComponent>();
        while (query.MoveNext(out var uid, out var siren, out var xform))
        {
            if (!mapIds.Contains(xform.MapID) || !siren.Alarms.TryGetValue(kind, out var alarm))
                continue;

            _audio.PlayPvs(alarm.Sound, uid);
            AddWeatherSirenPopupRecipients(uid, siren, alarm, xform, popupRecipients);
            played++;
        }

        foreach (var (session, popup) in popupRecipients)
        {
            _popup.PopupEntity(popup.Message, popup.Recipient, session, PopupType.LargeCaution);
        }

        return played;
    }

    private void AddWeatherSirenPopupRecipients(
        EntityUid sirenUid,
        CMUWeatherSirenComponent siren,
        CMUWeatherSirenAlarm alarm,
        TransformComponent sirenXform,
        Dictionary<ICommonSession, (EntityUid Recipient, string Message, float DistanceSquared)> popupRecipients)
    {
        var sirenCoords = _transform.GetMapCoordinates(sirenXform);
        var filter = Filter.Empty()
            .AddInRange(sirenCoords, siren.PopupRange, entMan: EntityManager)
            .RemoveWhereAttachedEntity(HasComp<GhostComponent>);

        foreach (var session in filter.Recipients)
        {
            if (session.AttachedEntity is not { } recipient ||
                !TryComp(recipient, out TransformComponent? recipientXform) ||
                recipientXform.MapID != sirenXform.MapID)
            {
                continue;
            }

            var distanceSquared = (_transform.GetWorldPosition(recipientXform) - sirenCoords.Position).LengthSquared();
            if (popupRecipients.TryGetValue(session, out var existing) && existing.DistanceSquared <= distanceSquared)
                continue;

            popupRecipients[session] = (recipient, Loc.GetString(alarm.Message, ("siren", sirenUid)), distanceSquared);
        }
    }

    private Filter NetworkFilter(HashSet<MapId> mapIds)
    {
        var filter = Filter.Empty();
        foreach (var mapId in mapIds)
        {
            filter.AddInMap(mapId);
        }

        return filter;
    }

    #endregion
}
