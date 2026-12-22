# Spec Delta

## ADDED Requirements

### Requirement: Native Menu Bar and System Tray Integration
The native GUI window SHALL provide a theme-synchronized WinForms `MenuStrip` (Modes, Tools, About, and server URL status item) and a Windows System Tray `NotifyIcon` with quick actions to restore the window, open the stand, launch WEB UI, launch TUI, or exit cleanly.

#### Scenario: Switching modes from native GUI menu and tray
- **WHEN** the user opens the GUI menu or tray context menu
- **THEN** the user SHALL be able to open WEB UI in the browser, open the native stand window, launch `DetectorQALab.Tui.exe --tui`, open logs/profile folders, copy the server URL, and close the app with full tray icon disposal

### Requirement: Attaching Native GUI to an External Local Server
When `DetectorQALab.exe` starts in GUI mode and an ART Spot HTTP server is already running on the target port while no native GUI window is open, the application SHALL open the native GUI window attached to that existing server rather than starting a duplicate server or only spawning an external browser.

#### Scenario: Launching GUI after WEB server is already started
- **WHEN** `ART Spot — WEB.lnk` is already serving `http://127.0.0.1:18760/` and the user launches `ART Spot.lnk`
- **THEN** the native WinForms/WebView2 GUI SHALL attach to `http://127.0.0.1:18760/` as a client without duplicating the server process
