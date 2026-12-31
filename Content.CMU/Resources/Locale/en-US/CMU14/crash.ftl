cmu-profile-editor-crash-tab = Crash
cmu-profile-editor-crash-explanation = Until you change something here, Crash uses your Distress Signal roles. Threat jobs are always taken from the Threat Jobs tab.

cmu-job-name-field-commander = Field Commander
cmu-job-description-field-commander = Lead the crew from the crash site to the nuke and back aboard.
cmu-job-prefix-field-commander = FC
cmu-spawn-role-field-commander = Field Commander (GOVFOR)

cmu-crash-door-sealed = The outer doors are sealed until the ship is on the ground.

cmu-crash-sentry-denied = It does not respond to you.
cmu-crash-sentry-in-flight = The sentry stays locked down until the ship is on the ground.

cmu-crash-console-title = Launch the ship
cmu-crash-console-confirm = Are you sure you want to launch? The ship can only do this once, and everyone still outside will be left behind.
cmu-crash-console-confirm-early = Are you sure you want to launch? The nuke is not armed, so leaving now would be a direct violation of your orders!
cmu-crash-console-denied = Access denied. The flight controls only answer to a command ID.
cmu-crash-console-unavailable = The flight controls do not respond.
cmu-crash-dropship-console-disabled = There are no dropships in range. The computer does not respond.

cmu-crash-warning-far = Something huge is falling out of the sky to the {$direction}!
cmu-crash-warning-far-above = Something huge is falling out of the sky right above you!
cmu-crash-warning-near = The roar overhead grows deafening to the {$direction}!
cmu-crash-warning-near-above = A burning ship is coming down right on top of you! RUN!
cmu-crash-warning-last = BRACE! The ship is about to hit to the {$direction}!
cmu-crash-warning-last-above = THE SHIP IS ABOUT TO CRUSH YOU!

cmu-crash-terminal-segment-start = You start running the decryption program.
cmu-crash-terminal-print-start = You start printing the disk.
cmu-crash-terminal-busy = It will be busy for another {$seconds} seconds.
cmu-crash-terminal-power-lost = The terminal goes dark and loses the segment it was running.
cmu-crash-terminal-segment-running = Decrypting segment {$segment} of {$total}.
cmu-crash-terminal-segment-done = Segment {$segment} of {$total} decrypted. Run the next segment.
cmu-crash-terminal-ready = All segments decrypted. The disk is ready to print.
cmu-crash-terminal-printed = Printed: {$disk}.
cmu-crash-terminal-examine = It has decrypted [color=cyan]{$done}[/color] of [color=cyan]{$total}[/color] segments.
cmu-crash-terminal-examine-unpowered = [color=red]It has no power.[/color]
cmu-crash-terminal-examine-idle = It is waiting for someone to run the next segment.
cmu-crash-terminal-examine-ready = [color=green]The disk is ready to print.[/color]
cmu-crash-terminal-chatter-1 = Reticulating launch codes.
cmu-crash-terminal-chatter-2 = Negotiating with the authentication server.
cmu-crash-terminal-chatter-3 = Discarding expired certificates.
cmu-crash-terminal-chatter-4 = Checksum mismatch. Trying again.
cmu-crash-terminal-chatter-5 = Bypassing two-officer rule.
cmu-crash-terminal-chatter-6 = Defragmenting key storage.
cmu-crash-terminal-chatter-7 = Warming up the print head.
cmu-crash-terminal-chatter-8 = Rebuilding the key table.

cmu-crash-disk-color-red = Red
cmu-crash-disk-color-green = Green
cmu-crash-disk-color-blue = Blue

cmu-crash-nuke-disk-duplicate = That disk is already in.
cmu-crash-nuke-disk-inserted = You insert {THE($disk)}.
cmu-crash-nuke-disks-missing = It needs all three authentication disks.
cmu-crash-nuke-safety-on = The safety is still on.
cmu-crash-nuke-not-deployed = It has to be deployed first.
cmu-crash-nuke-deploy-ship = It cannot be deployed here.
cmu-crash-nuke-defuse-start = {CAPITALIZE(THE($user))} starts tearing into the nuke!
cmu-crash-nuke-examine-disks = It holds [color=cyan]{$count}[/color] of [color=cyan]{$total}[/color] disks.
cmu-crash-nuke-examine-armed = [color=red]It is armed! {$time} left.[/color]

cmu-crash-nuke-window-title = Nuclear Fission Explosive
cmu-crash-nuke-window-status-idle = Timer
cmu-crash-nuke-window-status-armed = ARMED
cmu-crash-nuke-window-disk-in = Inserted
cmu-crash-nuke-window-disk-out = Missing
cmu-crash-nuke-window-eject = Eject disks
cmu-crash-nuke-window-deploy = Deploy
cmu-crash-nuke-window-undeploy = Pack up
cmu-crash-nuke-window-safety-off = Turn safety off
cmu-crash-nuke-window-safety-on = Turn safety on
cmu-crash-nuke-window-arm = Arm
cmu-crash-nuke-window-disarm = Disarm

cmu-crash-location = {$area} ({$x}, {$y})
cmu-crash-location-unknown = an unknown location

cmu-crash-announce-briefing = Scheduled for landing in T-{$minutes} minutes. Prepare for landing. Known hostiles near the landing zone. Detonation protocol active: the planet is disposable. Personnel are disposable.
cmu-crash-announce-descent = Warning: main drive failure. The ship is coming down hard. Strap in and brace for impact.
cmu-crash-announce-landed = The ship is down at {$location}. Print the three authentication disks, arm the nuke, then get back aboard and launch. The hull has dispersed C10-W weedkiller, which keeps the site clear for {$weedkiller} minutes.
    {$objectives}
cmu-crash-announce-landed-item = - {$name}: {$location}
cmu-crash-announce-disk = {CAPITALIZE(THE($disk))} has been printed at {$location}.
cmu-crash-announce-armed = Nuclear device armed at {$location}. Detonation in {$time}. All personnel return to the ship.
cmu-crash-announce-disarmed = The nuclear device has been disarmed.
cmu-crash-announce-countdown = Nuclear detonation in {$time}.
cmu-crash-announce-evacuation = {$ship} is launching in {$seconds} seconds. Anyone still outside will be left behind.

cmu-crash-announce-hive-briefing = Tallhosts are coming from the sky. Grow the hive, and make ready.
cmu-crash-announce-hive-descent = A metal bird falls from the sky towards {$location}! Do not let the tallhosts spread!
cmu-crash-announce-hive-terminal = The tallhosts have woken one of their machines at {$location}! It feeds the terrible fire. Silence it!
cmu-crash-announce-hive-armed = The tallhosts have woken a terrible fire at {$location}! Tear it apart before it consumes the hive in {$time}!
cmu-crash-announce-hive-disarmed = The terrible fire sleeps again.
cmu-crash-announce-hive-countdown = The terrible fire consumes the hive in {$time}!
cmu-crash-announce-hive-evacuation = The metal bird is trying to flee! Stop it!

cmu-crash-admin-no-ship = Crash has no ship, so nothing will land. The round needs an admin.
cmu-crash-admin-no-site = Crash found no room on the planet for its ship, so it will not land. The round needs an admin.
cmu-crash-admin-no-descent = The Crash ship could not start its descent, so it will not land. The round needs an admin.
cmu-crash-admin-no-objectives = Crash found no room for its disk terminals and nuke, so the marines cannot win. The round needs an admin.

cmu-crash-land-command-description = Makes the Crash ship start its crash landing now.
cmu-crash-land-command-help = Usage: crashland
cmu-crash-land-command-success = The ship hits the ground in {$seconds} seconds.
cmu-crash-land-command-no-round = There is no Crash round running.
cmu-crash-land-command-not-in-flight = The ship is no longer in flight, so it cannot crash land.

cmu-crash-end-marine-major = Marine major victory! The nuke went off and the ship got away with its survivors.
cmu-crash-end-marine-minor = Marine minor victory! The nuke went off, but nobody got away on the ship.
cmu-crash-end-xeno-minor = Xeno minor victory! The marines fled and left the hive standing.
cmu-crash-end-xeno-major = Xeno major victory! The hive has wiped out the marines and lives on.
