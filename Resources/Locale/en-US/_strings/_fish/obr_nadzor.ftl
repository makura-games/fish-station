ent-FishComputerObrNadzor = DSO surveillance console
    .desc = Special Operations console for remote station camera surveillance, crew monitoring, and radio interception.
    .suffix = Fish

ent-FishObrNadzorComputerCircuitboard = DSO console board
    .desc = A circuit board for the Special Operations Department surveillance console.
    .suffix = Fish

obr-nadzor-window-title = DSO Surveillance Console
obr-nadzor-window-station = Surveillance: {$station}

obr-nadzor-ui-tab-cameras = Cameras
obr-nadzor-ui-tab-crew = Crew Monitoring
obr-nadzor-ui-takeover = Take remote control
obr-nadzor-ui-release = Release control

obr-nadzor-status-idle = Select a target station. Cameras, crew monitoring, and radio interception will open after taking control.
obr-nadzor-status-station-selected = Selected station: {$station}. Confirm remote control to connect to station systems.

obr-nadzor-confirm-title = Confirm surveillance
obr-nadzor-confirm-text = Are you sure you want to take remote control of station systems? The operator will gain access to station radio interception (listen-only, without the ability to reply), crew health sensors, and station cameras. If the Surveillance code is not yet active, this will immediately trigger the warning sound and a 15-second blackout, activating the Surveillance additional code 5 seconds after power returns.
obr-nadzor-confirm-ok = Confirm
obr-nadzor-confirm-cancel = Cancel

obr-nadzor-session-active = A remote control session is already active.
obr-nadzor-no-station = Target station was not found.

ent-FishActionObrNadzorRelease = end remote control
    .desc = End the surveillance session and lift the Surveillance code on the station if no other active surveillance console remains on it. OOC: Also closes console menus.
    .suffix = Fish
