# Spec Delta: Utility Logging

## Purpose
Централизованный журнал работы утилиты ART Spot для диагностики подключений к камере, работы стенда, разбора `.pcapng` и сохранения пруфов.

## ADDED Requirements

### Requirement: Persistent Rotating Utility Log File
The utility SHALL write timestamped log entries with severity levels (`INFO`, `WARN`, `ERROR`) and source module tags to a rotating log file under `%APPDATA%\DetectorQALab\logs\app.log` (or `data\logs\app.log` in portable mode).

#### Scenario: Log rotation when file exceeds size limit
- **WHEN** `app.log` exceeds 2 MB in size
- **THEN** the logger SHALL rotate the current file to `app.prev.log` (overwriting any older backup) and continue writing to a fresh `app.log`

#### Scenario: Sensitive credentials excluded from logs
- **WHEN** camera connection, configuration save, or API error events are logged
- **THEN** the log entry SHALL NOT contain raw camera passwords or authorization headers

### Requirement: In-Memory Log Ring Buffer and HTTP API
The local server SHALL keep recent log entries in a thread-safe ring buffer and expose `GET /api/logs` (with optional `level` and `q` query filters), `GET /api/logs/download`, and `POST /api/logs/clear`.

#### Scenario: Filtering logs by severity level
- **WHEN** a client requests `GET /api/logs?level=ERROR`
- **THEN** the server SHALL return only entries matching level `ERROR` along with the log file path

#### Scenario: Downloading the log file
- **WHEN** a client requests `GET /api/logs/download`
- **THEN** the server SHALL return the current log file content as a downloadable `.log` attachment

### Requirement: Web UI Log Viewer Tab
The WEB UI SHALL provide a «Журнал логов» navigation tab displaying recent entries with level badges, level filter, text search, auto-refresh toggle, manual refresh, download, and clear actions.

#### Scenario: Viewing and clearing logs from UI
- **WHEN** the user opens «Журнал логов» and clicks «Очистить»
- **THEN** the UI SHALL invoke `POST /api/logs/clear` and clear the displayed log list
