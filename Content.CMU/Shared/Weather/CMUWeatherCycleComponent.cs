using Content.Shared.Damage;
using Content.Shared.Weather;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Shared.CMU14.Weather;

/// <summary>
///     A map's weather cycle. It rolls events from <see cref="WeatherEvents"/>, warns before each one, runs it across
///     the map's z-network, then cools down: idle -> warning -> running -> cooldown.
///     Config fields are DataFields; the running state is not, so map saves don't pick up timers.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(CMUWeatherSystem))]
public sealed partial class CMUWeatherCycleComponent : Component
{
    [DataField]
    public List<CMUWeatherEvent> WeatherEvents = new();

    /// <summary>
    ///     Cooldown after an event ends before random checks can resume.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan MinTimeBetweenEvents;

    /// <summary>
    ///     Warning window for sirens and faction announcements before the weather starts.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan WarnTime = TimeSpan.FromSeconds(30);

    /// <summary>
    ///     Base delay between idle random weather rolls. Only used after a roll fails.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan MinTimeBetweenChecks = TimeSpan.FromMinutes(15);

    /// <summary>
    ///     Random jitter applied around the check delay so weather does not feel clockwork.
    /// </summary>
    [DataField, AutoNetworkedField]
    public TimeSpan MinCheckVariance = TimeSpan.FromMinutes(10);

    /// <summary>
    ///     Chance that an idle check starts a configured weather event.
    /// </summary>
    [DataField, AutoNetworkedField]
    public float StartChance = 1;

    /// <summary>
    ///     CMU14: admins can hold the random cycle. Running or forced weather still plays out.
    /// </summary>
    [DataField, AutoNetworkedField]
    public bool CyclePaused;

    /// <summary>
    ///     Current lifecycle stage: idle, warning, running, or cooldown.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public CMUWeatherCycleState State = CMUWeatherCycleState.Idle;

    /// <summary>
    ///     Active fullscreen obstruction level; the client overlay and examine range both read it.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public CMUWeatherScreenOverlay CurrentScreenOverlay = CMUWeatherScreenOverlay.None;

    /// <summary>
    ///     Index into WeatherEvents for events the cycle rolled.
    /// </summary>
    [ViewVariables]
    public int? CurrentEventIndex;

    /// <summary>
    ///     Admin-started event, kept apart so admins can run events that aren't in the map's list.
    /// </summary>
    [ViewVariables]
    public CMUWeatherEvent? ForcedEvent;

    /// <summary>
    ///     Whether the queued or running event came from an admin, for the admin announcements.
    /// </summary>
    [ViewVariables]
    public bool AdminForcedEvent;

    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan CheckCooldown;

    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan WarningRemaining;

    [ViewVariables(VVAccess.ReadWrite)]
    public TimeSpan EventRemaining;

    [ViewVariables]
    public TimeSpan LightningCooldown;

    [ViewVariables]
    public TimeSpan EffectCooldown;

    [ViewVariables]
    public TimeSpan CleanCooldown;

    /// <summary>
    ///     Stops rain cleaning decals before the first dropship lands.
    /// </summary>
    [ViewVariables(VVAccess.ReadWrite)]
    public bool FirstDropComplete;

    [ViewVariables]
    public TimeSpan EventStartedAt;

    /// <summary>
    ///     Goes up whenever an event starts, so one-shot effects can mark entities once per storm.
    /// </summary>
    [ViewVariables]
    public int EventSequence;
}

/// <summary>
///     One weather event a cycle can run: the weather, how long it lasts, its lightning, warning and effects.
/// </summary>
[DataDefinition]
public sealed partial class CMUWeatherEvent
{
    [DataField]
    public string Name = "weatherEvent";

    [DataField]
    public TimeSpan Duration;

    [DataField]
    public EntProtoId<WeatherStatusEffectComponent> WeatherType;

    [DataField]
    public float LightningChance = 0.0f;

    [DataField]
    public TimeSpan LightningDuration = TimeSpan.FromSeconds(2);

    [DataField]
    public TimeSpan LightningCooldownDuration = TimeSpan.FromSeconds(5);

    [DataField]
    public List<string> LightningEffects = new(){"RMCColorSequenceLightningSharpPeak", "RMCColorSequenceLightningFlicker"};

    [DataField]
    public SoundSpecifier LightningSound = new SoundCollectionSpecifier("RMCThunder");

    /// <summary>
    ///     Name shown in warnings and admin tools. A locale id or plain text; falls back to <see cref="Name"/>.
    /// </summary>
    [DataField]
    public string? DisplayName;

    /// <summary>
    ///     Per-effect-tick strength for smothering fire and diluting exposed acid. CM uses 0 to 10.
    /// </summary>
    [DataField]
    public int FireSmotheringStrength;

    /// <summary>
    ///     Acid lifetime and damage reduction applied per fire smothering strength point.
    /// </summary>
    [DataField]
    public float AcidDilutionPerFireSmotheringStrength = 0.1f;

    [DataField]
    public bool CleansDecals = true;

    /// <summary>
    ///     Damage applied every second to exposed living mobs. CMU14: weather prototypes can also carry
    ///     a <c>WeatherHazard</c>, which works for admin-set weather too; use one or the other.
    /// </summary>
    [DataField]
    public DamageSpecifier ExposureDamage = new();

    /// <summary>
    ///     Extra exposure damage multiplier for xenos.
    /// </summary>
    [DataField]
    public float XenoExposureDamageMultiplier = 3f;

    [DataField]
    public LocId? EffectMessage;

    /// <summary>
    ///     Chance per effect tick before the per-mob popup cooldown applies.
    /// </summary>
    [DataField]
    public float EffectMessageChance = 1f / 30f;

    [DataField]
    public CMUWeatherWarningMode WarningMode = CMUWeatherWarningMode.Default;

    /// <summary>
    ///     CMU14: which alarm the map's weather sirens sound. Unset means the sirens stay quiet,
    ///     except in <see cref="CMUWeatherWarningMode.SirenOnly"/>, which uses the weather alarm.
    /// </summary>
    [DataField]
    public CMUWeatherSirenKind? WarningSirenKind;

    /// <summary>
    ///     Sound played to the whole z-network when the warning goes out, or when siren-only weather finds no sirens.
    /// </summary>
    [DataField]
    public SoundSpecifier? WarningSound;

    /// <summary>
    ///     CM fullscreen obstruction severity, for the local overlay, examine range and click-through checks.
    /// </summary>
    [DataField]
    public CMUWeatherScreenOverlay ScreenOverlay = CMUWeatherScreenOverlay.None;

    /// <summary>
    ///     CMU14: a copy for an admin-forced event, so admin edits never touch the map's own list.
    /// </summary>
    public CMUWeatherEvent Clone()
    {
        var copy = (CMUWeatherEvent) MemberwiseClone();
        copy.LightningEffects = new List<string>(LightningEffects);
        copy.ExposureDamage = new DamageSpecifier(ExposureDamage);
        return copy;
    }
}

[RegisterComponent]
[Access(typeof(CMUWeatherSystem))]
public sealed partial class CMUWeatherDilutedAcidComponent : Component
{
    /// <summary>
    ///     Last event sequence that diluted this acid, so it is not scaled again every effect tick.
    /// </summary>
    [DataField]
    public int LastWeatherSequence;
}

/// <summary>
///     Per-mob cooldown for random weather flavour popups.
/// </summary>
[RegisterComponent]
[Access(typeof(CMUWeatherSystem))]
public sealed partial class CMUWeatherEffectPopupCooldownComponent : Component
{
    [ViewVariables]
    public TimeSpan NextPopupAt;
}

[Serializable, NetSerializable]
public enum CMUWeatherCycleState : byte
{
    Idle,
    Warning,
    Running,
    Cooldown,
}

[Serializable, NetSerializable]
public enum CMUWeatherWarningMode : byte
{
    /// <summary>
    ///     Faction announcements (and the warning sound, if set).
    /// </summary>
    Default,

    /// <summary>
    ///     Only the map's sirens. Falls back to announcements on maps with no sirens.
    /// </summary>
    SirenOnly,

    None,
}

[Serializable, NetSerializable]
public enum CMUWeatherScreenOverlay : byte
{
    None,
    Low,
    Medium,
    High,
}

/// <summary>
///     Turns weather severity into the clear/full radii used by drawing and examine checks.
/// </summary>
public static class CMUWeatherScreenOverlayData
{
    public const float FullscreenTiles = 15f;

    /// <summary>
    ///     Tiny lookup box used for point-in-sprite checks against <see cref="CMUBlockWeatherComponent"/>.
    /// </summary>
    public const float BlockerLookupRadius = 0.05f;

    public static CMUWeatherScreenOverlayRadii GetRadii(CMUWeatherScreenOverlay overlay)
    {
        return overlay switch
        {
            // CM uses 15x15 fullscreen states stretched to the view; the vertical frame is a little
            // stronger for widescreen clients.
            CMUWeatherScreenOverlay.Low => new(13f, 11f, 13.4f, 11.6f),
            CMUWeatherScreenOverlay.Medium => new(11f, 9f, 11.5f, 9.6f),
            CMUWeatherScreenOverlay.High => new(9f, 7.5f, 9.5f, 8.1f),
            _ => new(FullscreenTiles, FullscreenTiles, FullscreenTiles, FullscreenTiles),
        };
    }

    public static float GetClearRange(CMUWeatherScreenOverlay overlay)
    {
        return GetRadii(overlay).ClearY;
    }
}

public readonly record struct CMUWeatherScreenOverlayRadii(float ClearX, float ClearY, float FullX, float FullY);

/// <summary>
///     Raised when a cycle's weather starts. <see cref="AdminForced"/> marks events an admin started.
/// </summary>
[ByRefEvent]
public readonly record struct CMUWeatherStartedEvent(
    EntityUid Cycle,
    MapId MapId,
    string Name,
    TimeSpan? Duration,
    bool AdminForced);

[ByRefEvent]
public readonly record struct CMUWeatherEndedEvent(
    EntityUid Cycle,
    MapId MapId,
    string Name,
    TimeSpan? Elapsed,
    bool AdminForced);

[ByRefEvent]
public readonly record struct CMUWeatherFactionWarningEvent(EntityUid Cycle, MapId MapId, string WeatherName);
