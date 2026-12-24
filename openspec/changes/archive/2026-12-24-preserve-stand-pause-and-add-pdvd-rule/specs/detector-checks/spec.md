## MODIFIED Requirements

### Requirement: Rule Matrix Validation
The utility SHALL maintain a 7-detector Rule matrix (`PID`, `LCD`, `SOD`, `Intrusion`, `Entrance`, `Exiting`, `PD&VD`), poll camera capabilities (`ON`/`OFF`/`Нет`) via `ChnSmart`/`SettingConfig` with `/API/AI/Setup/PVD/Get` fallback for `PD&VD`, evaluate only `int_alarm`/`int_alarm_ex` events (excluding `ai_snap_picture` snapshots), highlight `"rule"` fields, and support «Только заполненные» filtering.

#### Scenario: Filled-only filter on Rule tab
- **WHEN** the user enables «Только заполненные» on the Правила Rule tab
- **THEN** only events containing a non-empty `"rule"` field SHALL be displayed

#### Scenario: PD&VD Rule evaluation ignores snapshot-only events
- **WHEN** an `ai_snap_picture` snapshot event (such as `SnapedObjInfo`) mapped to `PD_VD` arrives without `int_alarm` / `int_alarm_ex`
- **THEN** the Rule matrix SHALL exclude the snapshot event from `PD&VD` rule status calculation so it does not report a false missing-`rule` failure
