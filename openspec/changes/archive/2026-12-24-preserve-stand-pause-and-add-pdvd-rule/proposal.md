# Proposal: Preserve Stand Pause and Add PD&VD to Rule Checks

## Why
1. When the QA stand is paused and the user steps to the next/previous item (`next`, `prev`, or `goto`), the backend resets `Paused = false`, forcing playback to resume immediately. Testers need the stand to remain paused so they can inspect videos frame-by-frame or step between test clips without unexpected playback.
2. Rule checks currently track 6 detectors (`PID`, `LCD`, `SOD`, `Intrusion`, `Entrance`, `Exiting`). Raysharp / IPDROM / GRUNDIG cameras also expose `PD&VD` (Human & Vehicle Detection, `int_subtype: "pd_vd"`, `/API/AI/Setup/PVD/Get`), which needs to be verified in the same Rule matrix.

## What Changes
- **QA Stand (`qa-stand`):**
  - Preserve `Paused` state when handling `next`, `prev`, and `goto` stand commands.
  - Ensure `/stand` video playback stays paused and renders the first frame cleanly when switching video sources while paused; add `preload="auto"` to the main UI preview thumbnail video.
- **Detector Checks (`detector-checks`):**
  - Expand the Rule matrix from 6 to 7 detectors by adding `PD&VD (Люди и авто)` (`PD_VD`).
  - Probe `PD&VD` through `ChnSmart` / `SettingConfig` (passing the matched ability key) with `/API/AI/Setup/PVD/Get` fallback, and resolve active rules even when `rule_info` omits per-rule `rule_switch` and relies on channel `switch`.
  - Expand `PD_VD` `int_subtype` aliases and include `pd_vd` in Demo events and `ClearEvents("rules")`.
  - Filter Rule tab events to alarm events (`int_alarm` / `int_alarm_ex`) so `ai_snap_picture` snapshots (e.g. `SnapedObjInfo`) do not trigger false missing-`rule` failures.
