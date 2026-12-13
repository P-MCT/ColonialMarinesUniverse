using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     A map siren that sounds weather warnings locally instead of across the map.
///     One siren covers every kind of warning: it carries an alarm for each kind.
/// </summary>
[RegisterComponent, NetworkedComponent]
[Access(typeof(CMUWeatherSystem), Other = AccessPermissions.ReadExecute)]
public sealed partial class CMUWeatherSirenComponent : Component
{
    /// <summary>
    ///     The alarm for each warning kind. A siren with no alarm for a kind stays quiet for it.
    ///     The weather and storm sirens are one siren now: both kinds sound the storm alarm.
    /// </summary>
    [DataField]
    public Dictionary<CMUWeatherSirenKind, CMUWeatherSirenAlarm> Alarms = new()
    {
        [CMUWeatherSirenKind.Weather] = new CMUWeatherSirenAlarm
        {
            Sound = new SoundPathSpecifier("/Audio/CMU14/Weather/weather_warning_varadero.wav"),
            Message = "cmu-weather-storm-siren-message",
        },
        [CMUWeatherSirenKind.Storm] = new CMUWeatherSirenAlarm
        {
            Sound = new SoundPathSpecifier("/Audio/CMU14/Weather/weather_warning_varadero.wav"),
            Message = "cmu-weather-storm-siren-message",
        },
    };

    /// <summary>
    ///     Players this close see the siren's popup; the nearest siren wins when several are in range.
    /// </summary>
    [DataField]
    public float PopupRange = 7f;
}

[DataDefinition]
public sealed partial class CMUWeatherSirenAlarm
{
    [DataField(required: true)]
    public SoundSpecifier Sound = default!;

    [DataField(required: true)]
    public LocId Message;
}

[Serializable, NetSerializable]
public enum CMUWeatherSirenKind : byte
{
    Weather,
    Storm,
}
