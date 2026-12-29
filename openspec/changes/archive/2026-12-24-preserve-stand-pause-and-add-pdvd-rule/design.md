# Архитектура: Сохранение паузы стенда и добавление PD&VD в проверку Rule

## Сохранение паузы на стенде
- `src/LocalServer.cs` (`HandleStandCommand`): убрать `sess.StandState.Paused = false;` из обработчиков `goto`, `next` и `prev`. Явные переходы воспроизведения (`play`, `stop`, `black`, `select_folder`, `launch_preset`, `launch_lpr`) продолжают сбрасывать паузу; `pause` и `toggle_pause` не меняются.
- `ui/stand.js`: подписаться на `loadedmetadata` и `loadeddata` у `vidEl`, чтобы при `lastPaused == true` сдвигать `currentTime` до `0.001` для декодирования первого кадра и сразу оставлять `vidEl.pause()`. Установить `vidEl.preload = "auto"` и вызывать `vidEl.load()` при смене `data-src`.
- `ui/app.js`: добавить `preload="auto"` на миниатюру `<video>` в `applyStandState`.

## PD&VD в проверке правил Rule
- `src/CheckSuiteService.cs`:
  - Добавить `PD_VD` (`PD&VD (Люди и авто)`) с основным ключом `"HumanVehicle"`, алиасами `PVD`, `PD_VD`, `PD&VD`, `PD`, `PedestrianVehicle`, `HumanAndVehicle`, `HumanVehicleDetection`, `PedestrianAndVehicle`, `PeopleVehicle` и резервным эндпоинтом `"/API/AI/Setup/PVD/Get"`.
  - Передавать `matchedKey ?? def.Ability` в `/API/Event/SettingConfig/Get`.
  - Разрешать резервный `OldGetPath` при ошибке `SettingConfig/Get` для состояний `unknown` и `yes` (не затирая `Supported = "yes"` от `ChnSmart` и обновляя `Enabled` из резерва только когда `!chnSmartOk`).
  - В `ExtractActiveRules` использовать `switch` канала, если в объекте `rule_number*` отсутствует `rule_switch` (формат `PVD/Get` камер Raysharp).
- `src/RaysharpClient.cs`:
  - Расширить алиасы `MapIntSubtype` для `PD_VD` (`pdvd`, `pd&vd`, `human_vehicle_detection`, `human_and_vehicle`, `pedestrian_vehicle_detection`, `multi_type`, `multi_type_detection`).
  - Добавить `PD_VD` в `ClearEvents("rules")` и добавить `"pd_vd"` (rule `"1"`) в `CreateDemoEventJson()`.
- `ui/app.js` и `ui/index.html`:
  - Добавить `PD_VD` в `RULE_TARGETS`, `syncKeys` и `clearSuiteEvents("rules")`.
  - Фильтровать `getRuleEvents(key)`, игнорируя события с непустым `SourceKey` вне `int_alarm` / `int_alarm_ex`.
  - Заменить захардкоженное `6` в `updateNavBadges()` на `RULE_TARGETS.length` и обновить подписи/бейджи в `ui/index.html` с `6` на `7`.
