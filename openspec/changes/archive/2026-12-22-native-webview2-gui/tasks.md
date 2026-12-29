# Задачи: Нативное GUI-окно Windows (WinForms + WebView2)

## 1. Сборка и зависимости WebView2

- [x] 1.1 Подключить `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll` и переключить `/target:winexe` в `build.bat`, сохранив наличие `WebView2Loader.dll` рядом с `DetectorQALab.exe`.

## 2. Реализация нативной оболочки WinForms + WebView2

- [x] 2.1 Создать `src\GuiShell.cs` (C# 5): главное окно `ART Spot` (`WebView2`, иконка из `exe`, `UserDataFolder` в каталоге профиля), перехват `NewWindowRequested` в отдельное окно стенда `ART Spot — Стенд` и нативный полноэкранный режим `ContainsFullScreenElementChanged`.
- [x] 2.2 Обновить `src\Program.cs`: запуск `GuiShell.Run(...)` в обычном режиме, fallback на браузер при `--browser` или отсутствии WebView2, сохранение `--no-open` для фонового серверного режима.

## 3. Проверка и сборка

- [x] 3.1 Собрать `DetectorQALab.exe` через `build.bat`, проверить `--no-open` HTTP API, а также запустить GUI-режим и убедиться, что процесс `DetectorQALab` запускается без консольного окна, без падений и пишет старт в `app.log`.
