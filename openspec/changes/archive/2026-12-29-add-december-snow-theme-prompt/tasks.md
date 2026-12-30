# Tasks

## 1. Бэкенд и сохранение просмотренного сезона

- [x] 1.1 Добавить `SnowHintSeenSeason` в `AppConfig` (`src/Models.cs`), `ConfigStore.UpdateUiPrefs` (`src/ConfigStore.cs`), `POST /api/ui/prefs` и `POST /api/config` (`src/LocalServer.cs`) и `ApiClient.SaveUiPrefsAsync` (`src/Gui/Services/ApiClient.cs`); проверить компиляцию под C# 5 (.NET 4.0) и .NET 8.

## 2. Иконка снежинки и декабрьская подсказка в Avalonia GUI

- [x] 2.1 Обновить путь иконки `snowflake` в `src/Gui/Icons.cs` на кристальную снежинку Lucide и добавить стили состояний кнопки/поповера в `src/Gui/Themes/AppStyles.axaml`.
- [x] 2.2 Добавить кнопку `BtnQuickWinter` с точкой-индикатором и поповер `WinterHintPanel` в `src/Gui/Views/MainWindow.axaml` и логику первого открытия в декабре / наступления декабря на лету в `src/Gui/Views/MainWindow.axaml.cs`.

## 3. Паритет в WEB UI

- [x] 3.1 Добавить кнопку `#btnQuickWinter`, поповер `#winterHintPopover`, стили и отслеживание сезона/наступления декабря в `ui/index.html` (`styles.css?v=13`, `app.js?v=14`), `ui/styles.css` и `ui/app.js`.

## 4. Сборка, визуальная проверка и валидация

- [x] 4.1 Собрать проект (`cmd /c "tools\build.bat"`), снять и визуально проверить скриншоты декабрьской снежинки и поповера в Dark и Light темах, проверить сохранение `SnowHintSeenSeason` через API, `0` ERROR в `/api/logs` и `openspec validate --all --strict`.

## Workflow follow-up

- Синхронизировать delta-спеки в `openspec/specs/` и заархивировать изменение в `openspec/changes/archive/`.
