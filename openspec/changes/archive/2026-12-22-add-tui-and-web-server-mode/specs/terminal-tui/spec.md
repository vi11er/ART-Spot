# terminal-tui Specification

## Purpose

Интерактивный консольный интерфейс TUI для управления камерой, стендом прогона, событиями детекторов (LPR BBox, Rule, `.pcapng`) и журналом логов утилиты без зависимости от WebView2 и браузера.

## ADDED Requirements

### Requirement: Four-Tab Interactive Console Interface
The utility SHALL provide a dedicated console executable (`bin\DetectorQALab.Tui.exe` launched via `ART Spot — TUI.lnk` or CLI) with four keyboard-navigable tabs (`1`–`4` or `Tab`): Camera & Server, QA Stand, Events/LPR/Rule, and Utility Logs, with zero dependency on WebView2 Runtime.

#### Scenario: Launching TUI standalone
- **WHEN** the user launches `ART Spot — TUI.lnk` or `bin\DetectorQALab.Tui.exe --tui` while no local server is running
- **THEN** the TUI SHALL start an embedded local HTTP/SSE server and display the interactive four-tab console interface

#### Scenario: Keyboard tab switching and clean exit
- **WHEN** the user presses keys `1` through `4` or `Tab` inside the TUI and then presses `Q` or `Esc`
- **THEN** the TUI SHALL switch between the corresponding tabs and exit cleanly while restoring console colors and cursor visibility

### Requirement: Shared Server Auto-Attach and Snapshot Mode
When an ART Spot HTTP server is already reachable on the target port, the TUI SHALL attach to that running server instead of starting a duplicate instance, and SHALL support a non-interactive `--status` snapshot mode.

#### Scenario: Attaching to an existing server
- **WHEN** `bin\DetectorQALab.Tui.exe --tui --port 18791` is launched while a WEB server or GUI already serves `http://127.0.0.1:18791/`
- **THEN** the TUI SHALL attach as an external client to that server and stay synchronized with all other interfaces

#### Scenario: Non-interactive status snapshot
- **WHEN** `DetectorQALab.Tui.exe --tui --port 18791 --status` is executed against a running server
- **THEN** the utility SHALL print concise UTF-8 summary counts for server info, camera, stand, events, and logs and exit with code `0`

### Requirement: Camera, Stand, Event, and Log Operations in TUI
The TUI SHALL allow connecting/disconnecting cameras, probing capabilities, launching and controlling stand presets, generating demo events, importing `.pcapng` files, saving LPR proof packs, and filtering or clearing utility logs via the HTTP API.

#### Scenario: Controlling QA stand and filtering logs from TUI
- **WHEN** the user launches a preset on the Stand tab or cycles log severity filters (`ALL`, `INFO`, `WARN`, `ERROR`) on the Logs tab
- **THEN** the TUI SHALL invoke the corresponding HTTP API endpoint and reflect the updated state in real time
