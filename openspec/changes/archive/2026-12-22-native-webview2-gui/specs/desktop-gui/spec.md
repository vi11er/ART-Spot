# Spec Delta: Desktop GUI

## Purpose
Нативная оконная оболочка Windows для ART Spot на базе WinForms и встроенного WebView2 без консольного окна и без зависимости от внешнего окна браузера.

## ADDED Requirements

### Requirement: Native Windows GUI Main Window
The application SHALL launch as a Windows GUI executable (`/target:winexe`) without opening a console window and display the main interface inside a native WinForms window embedding `WebView2` with the application icon.

#### Scenario: Normal GUI launch with WebView2 available
- **WHEN** the user launches `DetectorQALab.exe` without `--no-open` or `--browser` on a machine with WebView2 Runtime
- **THEN** a native `ART Spot` Windows window SHALL open displaying the local UI without spawning a console window or external Edge window

#### Scenario: Headless server mode preserved
- **WHEN** `DetectorQALab.exe` is started with `--no-open`
- **THEN** the local HTTP server SHALL start without creating GUI windows until terminated

### Requirement: Native Stand Window and Fullscreen Support
When `/stand` is opened from the main window (`window.open`), the GUI shell SHALL host it in a dedicated native WinForms window (`ART Spot — Стенд`) and toggle borderless maximized fullscreen when HTML5 fullscreen is requested.

#### Scenario: Opening stand on second monitor
- **WHEN** the user triggers «Открыть окно стенда» or selects a detector preset
- **THEN** the stand view SHALL open inside a dedicated native GUI window that can be moved to another monitor and toggled fullscreen with `F`

### Requirement: Graceful Browser Fallback
If WebView2 Runtime is unavailable or `--browser` is passed, the application SHALL fall back to opening the local URL in the default browser while keeping the server running.

#### Scenario: Fallback when WebView2 runtime is missing
- **WHEN** WebView2 initialization fails or `--browser` is specified
- **THEN** the utility SHALL log a warning and launch the external browser without crashing
