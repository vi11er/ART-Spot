# Архитектура: Единый C# бэкенд и три синхронных интерфейса (GUI + TUI + WEB UI)

## Контекст

См. `proposal.md`. Проект собирается штатным `.NET Framework 4.0` `csc.exe` (строгий C# 5) без установленного .NET SDK и Visual Studio. В проекте уже реализован встроенный HTTP/REST + SSE сервер (`LocalServer.cs`), веб-фронтенд (`ui/`), нативная оконная оболочка (`GuiShell.cs`) и журнал логов (`AppLogger.cs`).

## Цели и ограничения

**Goals:**
- Обеспечить одновременную работу **GUI**, **TUI** и **WEB UI** поверх одного локального C#-сервера (`LocalServer`) с мгновенной синхронизацией состояния.
- Сохранить сборку одним вызовом `build.bat` через `csc.exe` без сторонних зависимостей и без необходимости .NET SDK.
- Обеспечить безопасный запуск `--lan` без падения при нехватке прав Windows и явную наблюдаемость URL/логов.

**Non-Goals:**
- Дублирование бизнес-логики или создание отдельного REST-слоя под каждый интерфейс.
- Переписывание визуальной части стенда и проверок с HTML/CSS/JS на AXAML или чистый WinForms.

## Решения

1. **Два целевых EXE из одного `src/` (`DetectorQALab.exe` + `DetectorQALab.Tui.exe`).**
   - `DetectorQALab.exe` собирается с `/target:winexe` и WebView2 (запуск без чёрной консоли).
   - `DetectorQALab.Tui.exe` собирается с `/target:exe /define:CONSOLE_HOST` без ссылок на DLL WebView2 (подходит для серверов, SSH/консоли и ПК без WebView2 Runtime).
   - Оба бинарника разделяют `Models.cs`, `AppLogger.cs`, `ConfigStore.cs`, `MediaLibrary.cs`, `RaysharpClient.cs`, `CheckSuiteService.cs`, `LocalServer.cs`.
2. **Развязка `LocalServer` от `GuiShell` через колбэк `OnThemeChanged`.**
   - *Обоснование:* `LocalServer.cs` больше не вызывает `GuiShell.ApplyTheme` напрямую; обработчик подписывает только `Program.cs` вне `#if CONSOLE_HOST`. Благодаря этому консольная сборка не зависит от `Microsoft.Web.WebView2.*`.
3. **Автоподключение к уже работающему серверу и `Mutex` для GUI-окна.**
   - TUI и WEB-консоль проверяют `GET /api/status` на целевом порту (по умолчанию `18760`): если сервер уже поднят, они подключаются к нему как клиенты вместо создания дубликата.
   - `DetectorQALab.exe` удерживает именованный `Mutex` (`Local\ART_Spot_Gui_Window_v1`): если сервер уже запущен в WEB- или TUI-режиме, а GUI ещё не открыт, открывается нативное окно WinForms/WebView2 поверх этого же сервера.
4. **Живые логи в консоли через событие `AppLogger.OnEntry`.**
   - Вызов подписчиков выполняется **вне `lock (_lock)`**, чтобы исключить deadlock при выводе в консоль или рекурсивном чтении. Для внешнего сервера `WebServerConsole` опрашивает `/api/logs` по `Seq`.
5. **Безопасный `--lan` fallback на Windows.**
   - При ошибке `HttpListenerException` с `ErrorCode == 5` (Access Denied) сервер записывает понятное предупреждение с командой `netsh http add urlacl url=http://+:<port>/ user=Everyone`, логирует `WARN` и откатывается на `127.0.0.1`, оставаясь полностью рабочим локально.
6. **Консольный TUI поверх HTTP API (`HttpWebRequest`).**
   - Используется один и тот же HTTP API, что и у браузера (`api/server/info`, `api/status`, `api/stand/state`, `api/presets`, `api/events`, `api/logs`, `api/pcap/import`, `api/checks/lpr/save-proof`), без прямого обращения к внутренним полям `LocalServer`. Это гарантирует идентичное поведение при локальном и удалённом подключении.
7. **Рассмотренные альтернативы:**
   - **Avalonia UI (AXAML + Skia + MVVM):** современная кроссплатформенная альтернатива с красивым нативным GUI, визуально отделённым от WEB UI. *Почему не выбрали сейчас:* (а) нет встроенного MP4-плеера для видеостенда 16 детекторов — потребовался бы `LibVLCSharp` + `libvlc` (~70–100 МБ) либо снова WebView; (б) требует установленного `.NET SDK` и NuGet (на рабочих ПК установлены только .NET Runtime 8/9/10, SDK отсутствует); (в) потребовало бы переписать и параллельно поддерживать два разных UI (AXAML и HTML/CSS/JS).
   - **Чистый WinForms (без WebView2 в главном окне):** собирается через `csc.exe`, но не имеет гибкого видеоплеера, тем и CSS-анимаций LPR, проигрывает по удобству и скорости доработки.
   - **Electron:** даёт единый веб-UI, но тащит ~150+ МБ Chromium/Node.js и дублирует уже встроенный в Windows 10/11 Edge WebView2.
   - **Python (FastAPI + Textual + Tkinter/Web):** удобен для прототипирования, но требует установки Python, venv и пакетов на каждом ПК тестировщика.
   - **Выбранный вариант (C# 5 + LocalServer HTTP/SSE + WinForms/WebView2 + C# Console TUI):** единый C#-бэкенд, нулевые внешние зависимости при сборке, все 3 интерфейса работают одновременно над общим состоянием.

## Риски и компромиссы

- [Overlap `MenuStrip` и `WebView2` в WinForms] → Добавлять `WebView2` (`Dock = Fill`) до `MenuStrip` (`Dock = Top`) и вызывать `mainWv.BringToFront()`.
- [Исключения консоли при перенаправлении ввода/вывода] → Проверять `Console.IsInputRedirected` / `Console.IsOutputRedirected` и оборачивать обращения к `Console.WindowWidth` / `Console.CursorVisible` в `try/catch`.
- [Остаточная иконка в трее после закрытия окна] → В `FormClosed` явно выполнять `notifyIcon.Visible = false; notifyIcon.Dispose();`.
- [Синтаксические ограничения C# 5] → Не использовать интерполяцию строк, `?.`, `nameof`, `out var`, `HttpClient`; проверять сборку через `build.bat`.
- [Дискуссия «GUI = WebView2 над тем же HTML»] → Усиление нативной обвязки WinForms (`MenuStrip`, `NotifyIcon`, отдельное нативное окно стенда, системные диалоги файлов/папок).
