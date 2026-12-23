# web-ui-server Specification

## Purpose

Явный консольный режим запуска локального HTTP/SSE-сервера для WEB UI с отображением локальных и сетевых адресов, живых логов утилиты, диагностического API и безопасной обработкой доступа по LAN.

## Requirements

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
When `--lan` or `--host <IP>` is requested, the server SHALL expose the public port via a user-mode TCP/HTTP bridge forwarding to an internal loopback HTTP listener without requiring administrator rights or URL ACL reservation. If LAN socket binding fails, the server SHALL log a warning and fall back to serving on `127.0.0.1`.

#### Scenario: Running with --lan or --host without administrator rights
- **WHEN** the server is started with `--lan` or `--host 192.168.1.10` from a standard non-elevated user account
- **THEN** the server SHALL bind both `127.0.0.1` and the target network interface on the requested port, set `lanActive` to `true`, report reachable URLs in `lanUrls`, and forward HTTP, POST, and SSE traffic transparently

#### Scenario: Fallback when LAN binding fails
- **WHEN** the requested `--host` IP is invalid or the LAN socket cannot be bound
- **THEN** the server SHALL set `lanActive` to `false`, populate `lanWarning` with the error reason, and keep serving local requests on `127.0.0.1`

### Requirement: Per-Client Isolated Sessions for Remote WEB Clients
The HTTP server SHALL isolate camera connections, detector events, checks, stand state, and SSE streams per remote LAN browser using the `artspot_sid` cookie (or explicit `?sid=` query parameter), while preserving a shared `default` session for local `127.0.0.1` clients (`GUI`, `TUI`, local browser). Inactive non-default sessions with no active SSE connections SHALL be disposed automatically after 30 minutes.

#### Scenario: Two LAN clients working independently
- **WHEN** two separate LAN browsers connect to `http://<IP>:18760/`
- **THEN** the server SHALL assign distinct `sessionId` values with `isRemoteClient: true`, isolate their demo/live events and stand states, and keep the local `127.0.0.1` `default` session unaffected

#### Scenario: Sharing a stand view via explicit session query parameter
- **WHEN** a user opens `/stand?sid=<sessionId>` or requests `/api/stand/state?sid=<sessionId>`
- **THEN** the server SHALL serve the stand state and SSE updates for that specific session

#### Scenario: Guarding host-only dialogs and theme hooks for remote clients
- **WHEN** a remote LAN client invokes `/api/dialog/*` or `/api/shell/open-folder`
- **THEN** the server SHALL reject the request with HTTP `400` without opening dialogs or folders on the host machine
