# CMU weather: map weather cycles, warnings, sirens and the cmuweather admin command.

cmu-weather-effect-dust = You feel dust blow into every crevice of your body, annoying.
cmu-weather-effect-sand = You feel sand scraping the upper layers of your exterior away!
cmu-weather-effect-ash = Hot ash stings your eyes and catches in your throat.
cmu-weather-effect-fire-storm = Burning ash sears your skin!

cmu-weather-name-light-rain = Light Rain
cmu-weather-name-heavy-rain = Heavy Rain
cmu-weather-name-snow = Snow
cmu-weather-name-snowstorm = Snowstorm
cmu-weather-name-duststorm = Duststorm
cmu-weather-name-sandstorm = Sandstorm
cmu-weather-name-rainstorm = Rainstorm
cmu-weather-name-tropical-storm = Tropical Storm
cmu-weather-name-monsoon-warning = Monsoon Warning
cmu-weather-name-very-light-rain = Very Light Rain
cmu-weather-name-light-ash-rain = Light Ash Rain
cmu-weather-name-ash-rain = Ash Rain
cmu-weather-name-heavy-ash-rain = Heavy Ash Rain
cmu-weather-name-ash-storm-warning = Ash Storm Warning

cmu-weather-warning-marine = [bold]Weather Alert:[/bold] Incoming {$weather}. Seek shelter from exterior conditions.
cmu-weather-warning-xeno = A distant roar echoes through the hive. {$weather} approaches.

cmu-weather-storm-siren-message = The {$siren} blares. ATTENTION. ATTENTION. INCOMING STORM DETECTED. SEEK SHELTER IMMEDIATELY.

cmu-weather-command-map-id-integer = Map id must be an integer.
cmu-weather-command-map-does-not-exist = Map {$map} does not exist.
cmu-weather-command-no-cycle = No weather cycle found on map {$map}.
cmu-weather-command-already-active = Weather is already {$state} on map {$map}. End it first.
cmu-weather-command-started = Started weather {$weather} on map {$map}.
cmu-weather-command-no-active = No active weather on map {$map}.
cmu-weather-command-ended = Ended the weather on map {$map}.
cmu-weather-command-status = Weather on map {$map}: {$state}
cmu-weather-command-status-event = {$status} - {$weather} ({$seconds}s remaining)
cmu-weather-command-status-first-drop-complete = {$status}; first drop complete
cmu-weather-command-status-waiting-first-drop = {$status}; waiting for first drop before decal cleaning
cmu-weather-command-event-index-integer = The weather event index must be an integer.
cmu-weather-command-index-out-of-range = Weather event index {$index} is out of range.

cmu-weather-admin-started = Weather event {$weather} starting on map {$map} with duration of {$seconds} seconds.
cmu-weather-admin-started-forced = Admin-forced weather event {$weather} starting on map {$map} with duration of {$seconds} seconds.
cmu-weather-admin-started-permanent = Weather event {$weather} starting on map {$map} with permanent duration.
cmu-weather-admin-started-forced-permanent = Admin-forced weather event {$weather} starting on map {$map} with permanent duration.
cmu-weather-admin-ended = The weather event {$weather} on map {$map} ended.
cmu-weather-admin-ended-forced = The admin-forced weather event {$weather} on map {$map} ended.
cmu-weather-admin-ended-after = The weather event {$weather} on map {$map} ended after {$seconds} seconds.
cmu-weather-admin-ended-forced-after = The admin-forced weather event {$weather} on map {$map} ended after {$seconds} seconds.

cmu-weather-admin-permanent = permanent
cmu-weather-admin-unknown-weather = '{$weather}' is not a weather prototype.

# Admin weather panel

cmd-cmuweather-desc = Controls CMU weather. With no arguments it opens the weather panel. Weather covers the map's whole z-network.
cmd-cmuweather-help = Usage: cmuweather [panel]
    cmuweather status <mapId>
    cmuweather start <mapId> <eventIndex> [now]
    cmuweather end|roll|pause|resume|addcycle <mapId>
    cmuweather set <mapId> <weather> [seconds]
    cmuweather clear <mapId>
    cmuweather siren <mapId> <Weather|Storm>
cmd-cmuweather-unknown-action = Unknown weather action '{$action}'.
cmd-cmuweather-missing-map = Give a map id.
cmd-cmuweather-missing-weather = Give a weather prototype.
cmd-cmuweather-bad-duration = The duration must be a positive number of seconds.
cmd-cmuweather-bad-siren = The siren must be Weather or Storm.
cmd-cmuweather-set-failed = Could not set the weather on map {$map}.
cmd-cmuweather-paused = Paused the weather cycle on map {$map}. A running event still finishes.
cmd-cmuweather-resumed = Resumed the weather cycle on map {$map}.
cmd-cmuweather-hint-action = action
cmd-cmuweather-hint-map = map id
cmd-cmuweather-hint-event = event index
cmd-cmuweather-hint-now = now (skip the warning)
cmd-cmuweather-hint-weather = weather
cmd-cmuweather-hint-duration = duration in seconds (empty = until cleared)
cmd-cmuweather-hint-siren = siren

cmu-weather-panel-title = Weather Panel
cmu-weather-panel-maps = Maps
cmu-weather-panel-map-entry = {$id}: {$name} ({$floors} {$floors ->
    [one] floor
   *[other] floors
}, cycle: {$cycle})
cmu-weather-panel-refresh = Refresh
cmu-weather-panel-add-cycle = Add weather cycle
cmu-weather-panel-none = none
cmu-weather-panel-no-map = Pick a map.
cmu-weather-panel-no-cycle = This map has no weather cycle. Add one to run cycle events here, or set plain weather.

cmu-weather-panel-tab-events = Map events
cmu-weather-panel-tab-custom = Custom event
cmu-weather-panel-tab-settings = Cycle settings
cmu-weather-panel-tab-direct = Plain weather

cmu-weather-panel-heading = Colonial Weather Control
cmu-weather-panel-subheading = Map {$id} - {$name} - {$floors} {$floors ->
    [one] floor
   *[other] floors
}
cmu-weather-panel-controls = Cycle control
cmu-weather-panel-log = Console log
cmu-weather-panel-log-empty = Awaiting input.
cmu-weather-panel-readout-event = Event
cmu-weather-panel-readout-time = Time left
cmu-weather-panel-readout-overlay = Screen overlay
cmu-weather-panel-readout-sirens = Sirens
cmu-weather-panel-sirens-value = {$weather} wx / {$storm} storm
cmu-weather-panel-events-count = {$count} map {$count ->
    [one] event
   *[other] events
} on file.
cmu-weather-panel-state-idle = IDLE
cmu-weather-panel-state-warning = WARNING
cmu-weather-panel-state-running = ACTIVE
cmu-weather-panel-state-cooldown = COOLDOWN
cmu-weather-panel-state-offline = NO CYCLE
cmu-weather-panel-flag-paused = CYCLE PAUSED
cmu-weather-panel-flag-cycling = CYCLE RUNNING
cmu-weather-panel-flag-dropped = FIRST DROP DONE
cmu-weather-panel-flag-not-dropped = AWAITING FIRST DROP
cmu-weather-panel-end = End weather
cmu-weather-panel-roll-now = Roll now
cmu-weather-panel-first-drop = First drop complete (rain cleans decals)
cmu-weather-panel-test-weather-siren = Test weather sirens

cmu-weather-panel-events-help = The events this map's cycle picks from. Start sends the warning first; Start now skips it.
cmu-weather-panel-event-entry = {$index}: {$name} - {$weather}, {$duration}, overlay {$overlay}, warning {$warning}, damaging: {$damaging}
cmu-weather-panel-start = Start
cmu-weather-panel-start-now = Start now

cmu-weather-panel-custom-help = Build a one-off event and run it through this map's cycle. Duration 0 lasts until ended.
cmu-weather-panel-weather = Weather
cmu-weather-panel-name = Name
cmu-weather-panel-duration = Duration (seconds)
cmu-weather-panel-overlay = Screen overlay
cmu-weather-panel-warning = Warning
cmu-weather-panel-siren = Sirens
cmu-weather-panel-siren-none = None
cmu-weather-panel-lightning = Lightning chance (0-1)
cmu-weather-panel-smothering = Fire smothering (0-10)
cmu-weather-panel-cleans-decals = Cleans decals
cmu-weather-panel-damage-type = Damage type
cmu-weather-panel-damage = Damage per second
cmu-weather-panel-xeno-multiplier = Xeno damage multiplier
cmu-weather-panel-message = Popup text
cmu-weather-panel-unknown-damage = '{$type}' is not a damage type.

cmu-weather-panel-paused = Pause the random cycle
cmu-weather-panel-warn-time = Warning time (seconds)
cmu-weather-panel-between-events = Cooldown after events (seconds)
cmu-weather-panel-between-checks = Delay after a failed roll (seconds)
cmu-weather-panel-check-variance = Roll delay variance (seconds)
cmu-weather-panel-start-chance = Start chance per roll (0-1)
cmu-weather-panel-settings-help = A paused cycle still finishes its current event; admin events still run.
cmu-weather-panel-save = Save

cmu-weather-panel-direct-help = Plain weather is set on the map and all its floors, outside the cycle. It has no warnings or effects beyond the weather's own hazards. The cycle clears it when its next event ends.
cmu-weather-panel-direct-duration = Duration (seconds, empty = until cleared)
cmu-weather-panel-direct-set-button = Set weather
cmu-weather-panel-direct-clear-button = Clear weather
cmu-weather-panel-active = Weather on this map now:
cmu-weather-panel-direct-set = Set the weather to {$weather}.
cmu-weather-panel-direct-cleared = Cleared the weather.

cmu-weather-panel-cycle-added = Added a weather cycle to map {$map}. It is paused until it has events; run custom events through it.
cmu-weather-panel-rolled = The cycle will roll on its next tick.
cmu-weather-panel-saved = Saved.
cmu-weather-panel-sirens-tested = Sounded {$count} {$count ->
    [one] siren
   *[other] sirens
}.
