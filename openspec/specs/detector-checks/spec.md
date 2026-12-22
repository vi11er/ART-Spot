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
The utility SHALL maintain a 6-detector Rule matrix (`PID`, `LCD`, `SOD`, `Intrusion`, `Entrance`, `Exiting`), poll camera capabilities (`ON`/`OFF`/`Нет`), highlight `"rule"` fields, and support «Только заполненные» filtering.

#### Scenario: Filled-only filter on Rule tab
- **WHEN** the user enables «Только заполненные» on the Правила Rule tab
- **THEN** only events containing a non-empty `"rule"` field SHALL be displayed
