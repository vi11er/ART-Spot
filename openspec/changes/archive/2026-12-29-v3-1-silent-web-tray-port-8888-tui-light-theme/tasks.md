# Tasks

## 1. Тихий WEB-режим в трее и порт по умолчанию 8888

- [x] 1.1 Вынести константы порта `LocalServer.DefaultPort = 8888` и `MaxDefaultPort = 8927` в `src/LocalServer.cs` и перевести на них `Program.cs`, `Gui/Program.cs`, `TuiShell.cs`, `WebServerConsole.cs`, `ApiClient.cs` и `README.md` (проверено: `0` оставшихся упоминаний `18760`/`18799`, сервер отвечает на `http://127.0.0.1:8888/api/status`).
- [x] 1.2 Реализовать тихий WEB-режим `DetectorQALab.exe --web --lan` в системном трее без консоли и `MainWindow`, вынести общий `src/Gui/TrayHelper.cs` с `ResolveGuiExe` (`Environment.ProcessPath` + проверка `.exe`) и перевести ярлык `ART Spot — WEB.lnk` в `tools/build.bat` и `tools/setup.iss` (проверено: `MainWindowHandle=0`, запуск Stand и второго GUI из трея подключается к тому же серверу без ошибок `.dll`).

## 2. Нейтральная светлая тема и поповер камеры

- [x] 2.1 Перевести светлую тему на нейтральную матовую серо-графитовую палитру (`#D5D6DA` / `#E1E2E6` / `#D8D9DE` / `#674DB6` / `#ECEEF3`, DWM `0x00E6E2E1`) в `AppThemes.axaml`, `AppStyles.axaml`, `Win32Dwm.cs`, `SettingsDialog.cs`, `MainWindow.Stand.cs` и `ui/styles.css` (`styles.css?v=12`), не затрагивая Тёмную тему (проверено: `0` старых бежевых токенов, визуальная приёмка скриншотов `light_stand_v3`, `light_cam_popover_v3`, `light_winter_v3`).
- [x] 2.2 Добавить кнопку-глазик показа/скрытия пароля камеры в GUI и WEB UI с автоскрытием при закрытии поповера и смене профиля, а также исправить обрезание списка протокола `HTTP`/`HTTPS` (проверено визуально и в живом тесте).

## 3. TrueColor TUI, запуск стенда и исправление демо-событий

- [x] 3.1 Перевести `src/TuiShell.cs` и `src/WebServerConsole.cs` на буферизованный 24-битный TrueColor ANSI-вывод со скруглёнными рамками, колонкой кода шириной 12 символов (`[ENTER / EXIT]` без обрезания), статусом `не выбран` в `IDLE`, выбором избранного варианта `IsFavorite` по `Enter` и запуском стенда (`S` / `--stand` с single-instance фокусом `Win32Dwm`) (проверено визуально на `tui_tab1_cam` и `tui_tab2_stand`, а также тестом повторного `--stand`).
- [x] 3.2 Добавить генерацию событий `PID` в демо-режим `src/RaysharpClient.cs` для полного покрытия 7/7 детекторов матрицы Rule (проверено по `/api/checks/rules`).

## 4. Оптимизации, сборка и дымовая проверка

- [x] 4.1 Реализовать дифф-подсветку карточек пресетов (`SetPresetCardVisual`), `Bitmap.DecodeToWidth(640)` для превью, кэширование `_cachedJson` в `ConfigStore` и пропуск анимации снега в свёрнутом окне `SnowOverlayControl` (проверено ревью кода и дымовым тестом).
- [x] 4.2 Выполнить полную сборку `tools\build.bat` и `tools\build_setup.bat` (`dist\ART_Spot_Setup.exe`, версия `3.1.0`), дымовую проверку UI/API/TUI/WEB (`0` ERROR в `/api/logs`, `0` крашей в Windows Event Log) и строгую валидацию OpenSpec `openspec validate --all --strict`.

## Workflow follow-up

- Синхронизировать delta-спеки в `openspec/specs/`, заархивировать изменение в `openspec/changes/archive/` и вернуть `openspec/` в Git.
