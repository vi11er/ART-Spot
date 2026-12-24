# Detector Checks Specification

## Purpose
Автоматизированная проверка событий детекторов IP-камер Raysharp / IPDROM / GRUNDIG (LPR BBox и матрица Rule) в реальном времени и по `.pcapng` дампам.

## Requirements

### Requirement: Live Camera Event Filtering by Active Detectors
When receiving live events from a connected camera (`/API/Event/Check`), the utility SHALL accept only events from detectors currently enabled (`ON`) on the camera, while keeping `.pcapng` imports, manual JSON checks, and Demo mode unfiltered.

#### Scenario: Disabled detector event ignored in live mode
- **WHEN** `LCD` is `ON` and `LPR` is `OFF` on the camera and a live `LPR` event arrives
- **THEN** the utility SHALL ignore the `LPR` live event and record only `LCD`

### Requirement: LPR BBox Automated Validation
The utility SHALL validate `PicCoordinateTopLeft`, `PicCoordinateBottomRight`, `BgImgWidth x BgImgHeight` match, and `PlateImg (256x256)` automatically, assigning `BBox OK` when all automatic checks pass.

#### Scenario: Filled-only filter on LPR BBox tab
- **WHEN** the user enables «Только заполненные» on the LPR BBox tab
- **THEN** events with empty coordinates `( , )` or missing BBox SHALL be hidden from the visible table and cards

### Requirement: Rule Matrix Validation
The utility SHALL maintain a 7-detector Rule matrix (`PID`, `LCD`, `SOD`, `Intrusion`, `Entrance`, `Exiting`, `PD&VD`), poll camera capabilities (`ON`/`OFF`/`Нет`) via `ChnSmart`/`SettingConfig` with `/API/AI/Setup/PVD/Get` fallback for `PD&VD`, evaluate only `int_alarm`/`int_alarm_ex` events (excluding `ai_snap_picture` snapshots), highlight `"rule"` fields, and support «Только заполненные» filtering.

#### Scenario: Filled-only filter on Rule tab
- **WHEN** the user enables «Только заполненные» on the Правила Rule tab
- **THEN** only events containing a non-empty `"rule"` field SHALL be displayed

#### Scenario: PD&VD Rule evaluation ignores snapshot-only events
- **WHEN** an `ai_snap_picture` snapshot event (such as `SnapedObjInfo`) mapped to `PD_VD` arrives without `int_alarm` / `int_alarm_ex`
- **THEN** the Rule matrix SHALL exclude the snapshot event from `PD_VD` rule status calculation so it does not report a false missing-`rule` failure

### Requirement: Remote Browser PCAP Upload
The server SHALL expose `POST /api/pcap/upload?name=<filename>` accepting raw `.pcapng` or `.pcap` bytes (up to 250 MB), parsing them inside the caller's session via the existing PCAP importer, and deleting temporary uploaded files immediately afterward. The WEB UI SHALL automatically use `<input type="file" multiple>` upload when accessed remotely.

#### Scenario: Uploading a capture file from a remote browser
- **WHEN** a remote client uploads a `.pcapng` capture to `POST /api/pcap/upload?name=sample.pcapng`
- **THEN** the server SHALL parse events only into that client's session, return the import summary JSON, and remove the temporary upload folder from `%TEMP%`

### Requirement: Remote Proof Pack ZIP Download
The server SHALL expose `POST /api/checks/lpr/download-proof` and `POST /api/checks/rules/download-proof` returning a valid `application/zip` archive containing the generated proof pack files and cleaning up all temporary files from `%TEMP%` afterward. The WEB UI SHALL trigger a browser download automatically when accessed remotely.

#### Scenario: Downloading LPR and Rule proof packs as ZIP archives
- **WHEN** a remote client requests `POST /api/checks/lpr/download-proof` or `POST /api/checks/rules/download-proof`
- **THEN** the server SHALL respond with HTTP `200`, `Content-Type: application/zip`, `Content-Disposition: attachment`, a valid ZIP containing the proof files, and leave no temporary `ART_Spot_Proof_*` folders behind
