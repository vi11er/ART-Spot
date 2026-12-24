# Design: Preserve Stand Pause and Add PD&VD to Rule Checks

## Stand Pause Preservation
- `src/LocalServer.cs` (`HandleStandCommand`): remove `sess.StandState.Paused = false;` from `goto`, `next`, and `prev`. Explicit playback transitions (`play`, `stop`, `black`, `select_folder`, `launch_preset`, `launch_lpr`) continue to reset pause as before; `pause` and `toggle_pause` remain unchanged.
- `ui/stand.js`: attach `loadedmetadata` and `loadeddata` listeners to `vidEl` so that when `lastPaused` is true, `currentTime` is nudged to `0.001` (from `0`) to decode the first frame while immediately keeping `vidEl.pause()`. Set `vidEl.preload = "auto"` and call `vidEl.load()` when changing `data-src`.
- `ui/app.js`: add `preload="auto"` on the preview thumbnail `<video>` in `applyStandState`.

## PD&VD in Rule Checks
- `src/CheckSuiteService.cs`:
  - Add `PD_VD` (`PD&VD (Люди и авто)`) with primary ability `"HumanVehicle"`, aliases `PVD`, `PD_VD`, `PD&VD`, `PD`, `PedestrianVehicle`, `HumanAndVehicle`, `HumanVehicleDetection`, `PedestrianAndVehicle`, `PeopleVehicle`, and old endpoint `"/API/AI/Setup/PVD/Get"`.
  - Hoist `matchedKey` and pass `matchedKey ?? def.Ability` to `/API/Event/SettingConfig/Get`.
  - Allow the `OldGetPath` fallback when `SettingConfig/Get` fails for both `unknown` and `yes` capabilities (never overwriting `Supported = "yes"` from `ChnSmart` on failure, and only updating `Enabled` from fallback when `!chnSmartOk`).
  - In `ExtractActiveRules`, fall back to channel-level `switch` when a `rule_number*` object lacks `rule_switch` (matching Raysharp `PVD/Get` format).
- `src/RaysharpClient.cs`:
  - Broaden `MapIntSubtype` aliases for `PD_VD` (`pdvd`, `pd&vd`, `human_vehicle_detection`, `human_and_vehicle`, `pedestrian_vehicle_detection`, `multi_type`, `multi_type_detection`).
  - Include `PD_VD` in `ClearEvents("rules")` and add `"pd_vd"` (rule `"1"`) to `CreateDemoEventJson()`.
- `ui/app.js` & `ui/index.html`:
  - Add `PD_VD` to `RULE_TARGETS`, `syncKeys`, and `clearSuiteEvents("rules")`.
  - Filter `getRuleEvents(key)` to ignore events with non-empty `SourceKey` outside `int_alarm` / `int_alarm_ex`.
  - Replace hardcoded `6` fallback in `updateNavBadges()` with `RULE_TARGETS.length`, and update `ui/index.html` labels/badges/tooltips from `6` to `7`.
