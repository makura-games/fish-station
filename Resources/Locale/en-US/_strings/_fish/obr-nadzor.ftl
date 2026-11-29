ent-FishComputerObrNadzor = DSO surveillance console
    .desc = Special Operations console for remote station observation and systems control.
    .suffix = Fish

ent-FishObrNadzorComputerCircuitboard = DSO surveillance console board
    .desc = A circuit board for the Special Operations Department surveillance console.
    .suffix = Fish

ent-FishObrNadzorConsoleEye = DSO surveillance eye
    .desc = Remote observation eye of the Special Operations Department.
    .suffix = Fish, DO NOT MAP

obr-nadzor-window-title = DSO Surveillance Console
obr-nadzor-window-station = Surveillance: {$station}
obr-nadzor-window-control = Surveillance Control

obr-nadzor-ui-stations = Stations
obr-nadzor-ui-beacons = Beacons
obr-nadzor-ui-control = Control
obr-nadzor-ui-takeover = Take remote control
obr-nadzor-ui-stop-observe = Clear beacon selection
obr-nadzor-ui-release = Release control
obr-nadzor-ui-unnamed-beacon = Unnamed beacon

obr-nadzor-status-idle = Select a station and beacon. Station view opens only after remote control.
obr-nadzor-status-observing = Beacon selected. Confirm remote control to deploy the eye on the station.
obr-nadzor-status-session = Remote station control is active.

obr-nadzor-confirm-title = Confirm surveillance
obr-nadzor-confirm-text = Are you sure you want to take remote control of station systems? If lockdown is not active, this will cause a blackout, a Special Operations Department announcement, and lockdown activation in 30 seconds.
obr-nadzor-confirm-ok = Confirm
obr-nadzor-confirm-cancel = Cancel

obr-nadzor-console-occupied = This console is already in use.
obr-nadzor-session-active = A remote control session is already active.
obr-nadzor-need-observe = Select a station beacon first.
obr-nadzor-no-station = Target station was not found.

obr-nadzor-announcement-sender = Department of Special Operations
obr-nadzor-announcement = Attention. The Department of Special Operations declares a remote surveillance regime. All station systems are transferring to external control. Remain calm and follow Central Command directives.

ent-FishActionObrNadzorRelease = End remote control
    .desc = Leave the surveillance eye and return to your body view at the console.
    .suffix = Fish
