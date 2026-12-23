# Spec Delta

## ADDED Requirements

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
