# web-ui-server Specification

## Purpose

Явный консольный режим запуска локального HTTP/SSE-сервера для WEB UI с отображением локальных и сетевых адресов, живых логов утилиты, диагностического API и безопасной обработкой доступа по LAN.

## ADDED Requirements

### Requirement: Explicit WEB Server Console Mode
The utility SHALL provide an explicit WEB server console mode (`ART Spot — WEB.lnk` / `--web` / `--server`) that starts the local HTTP/SSE server (or attaches to an already-running instance), displays local, stand, and LAN URLs plus config/log paths, streams live utility logs, and exposes hotkeys for launching the browser, stand, TUI, and GUI.

#### Scenario: Starting WEB server console without auto-opening browser
- **WHEN** `DetectorQALab.Tui.exe --web --no-open --port 18791` is executed
- **THEN** the console SHALL print the server banner with `http://127.0.0.1:18791/` and `http://127.0.0.1:18791/stand`, keep serving HTTP/SSE requests, and stream new utility log entries until terminated

### Requirement: Server Information Endpoint
The local HTTP server SHALL expose `GET /api/server/info` returning `baseUrl`, `standUrl`, `port`, `lanRequested`, `lanActive`, `lanWarning`, `lanUrls`, `portableMode`, `configPath`, `logPath`, `startedAt`, and `pid`.

#### Scenario: Querying server info endpoint
- **WHEN** a client sends `GET /api/server/info`
- **THEN** the server SHALL respond with HTTP `200` and JSON containing the active server URLs, LAN status, file paths, start timestamp, and process identifier

### Requirement: Safe LAN Binding Fallback
When `--lan` is requested and Windows refuses to bind `http://+:<port>/` with Access Denied (`Win32` error `5`), the server SHALL log a clear warning containing the `netsh http add urlacl` command and automatically fall back to binding on `127.0.0.1`.

#### Scenario: Running with --lan without elevated URL ACL permissions
- **WHEN** the server is started with `--lan` without administrator rights or URL reservation
- **THEN** the server SHALL start cleanly on `127.0.0.1`, set `lanActive` to `false`, expose actionable `netsh` instructions in `lanWarning`, and keep serving local requests
