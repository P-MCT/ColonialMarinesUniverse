using Content.Server.Administration.Logs;
using Content.Server.Chat.Managers;
using Content.Shared.CMU14.Weather;
using Content.Shared.Database;

namespace Content.Server.CMU14.Weather;

/// <summary>
///     Admin chat notices and admin logs for every weather warning, and every weather event that starts or ends,
///     whether the cycle rolled it or an admin forced it.
/// </summary>
public sealed partial class CMUWeatherAdminSystem : EntitySystem
{
    [Dependency] private IChatManager _chat = default!;
    [Dependency] private IAdminLogManager _adminLog = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<CMUWeatherStartedEvent>(OnWeatherStarted);
        SubscribeLocalEvent<CMUWeatherEndedEvent>(OnWeatherEnded);
        SubscribeLocalEvent<CMUWeatherFactionWarningEvent>(OnWeatherWarning);
    }

    private void OnWeatherWarning(ref CMUWeatherFactionWarningEvent ev)
    {
        _adminLog.Add(LogType.CMUWeather, LogImpact.Low,
            $"Weather warning for {ev.WeatherName} sent on map {ev.MapId}");
    }

    private void OnWeatherStarted(ref CMUWeatherStartedEvent ev)
    {
        if (ev.Duration is { } value)
        {
            _chat.SendAdminAnnouncement(Loc.GetString(ev.AdminForced
                    ? "cmu-weather-admin-started-forced"
                    : "cmu-weather-admin-started",
                ("weather", ev.Name),
                ("map", ev.MapId),
                ("seconds", (int) value.TotalSeconds)));
        }
        else
        {
            _chat.SendAdminAnnouncement(Loc.GetString(ev.AdminForced
                    ? "cmu-weather-admin-started-forced-permanent"
                    : "cmu-weather-admin-started-permanent",
                ("weather", ev.Name),
                ("map", ev.MapId)));
        }

        var length = ev.Duration is { } duration ? CMUWeatherSystem.FormatWeatherDuration(duration) : "permanent";
        _adminLog.Add(LogType.CMUWeather, LogImpact.Medium,
            $"{(ev.AdminForced ? "Admin-forced weather" : "Weather")} {ev.Name} started on map {ev.MapId} ({ToPrettyString(ev.Cycle):cycle}), lasting {length}");
    }

    private void OnWeatherEnded(ref CMUWeatherEndedEvent ev)
    {
        if (ev.Elapsed is { } value)
        {
            _chat.SendAdminAnnouncement(Loc.GetString(ev.AdminForced
                    ? "cmu-weather-admin-ended-forced-after"
                    : "cmu-weather-admin-ended-after",
                ("weather", ev.Name),
                ("map", ev.MapId),
                ("seconds", (int) value.TotalSeconds)));
        }
        else
        {
            _chat.SendAdminAnnouncement(Loc.GetString(ev.AdminForced
                    ? "cmu-weather-admin-ended-forced"
                    : "cmu-weather-admin-ended",
                ("weather", ev.Name),
                ("map", ev.MapId)));
        }

        _adminLog.Add(LogType.CMUWeather, LogImpact.Medium,
            $"{(ev.AdminForced ? "Admin-forced weather" : "Weather")} {ev.Name} ended on map {ev.MapId} ({ToPrettyString(ev.Cycle):cycle})");
    }
}
