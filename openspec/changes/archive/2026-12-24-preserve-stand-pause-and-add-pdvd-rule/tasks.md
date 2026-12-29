# Задачи

- [x] 1. Убрать сброс `Paused = false` в командах `next`, `prev` и `goto` в `src/LocalServer.cs`.
- [x] 2. Сохранять паузу `<video>` с отрисовкой первого кадра в `ui/stand.js` и добавить `preload="auto"` в `ui/app.js`.
- [x] 3. Добавить `PD_VD` в `TargetDetectors`, улучшить fallback `SettingConfig`/`OldGetPath` и обработку `ExtractActiveRules` в `src/CheckSuiteService.cs`.
- [x] 4. Расширить алиасы `PD_VD`, включить `PD_VD` в `ClearEvents("rules")` и добавить `pd_vd` в `CreateDemoEventJson()` в `src/RaysharpClient.cs`.
- [x] 5. Обновить `RULE_TARGETS`, `syncKeys`, `getRuleEvents`, `clearSuiteEvents`, `updateNavBadges` в `ui/app.js` и подписи `6` → `7` в `ui/index.html`.
- [x] 6. Обновить основные спецификации OpenSpec, README, пересобрать оба исполняемых файла, перезапустить LAN-сервер, проверить через API и запушить в GitHub.
