# Tasks

## 1. Подготовка бэкенда и API

- [x] 1.1 Добавить событие `AppLogger.OnEntry` с вызовом подписчиков вне `lock (_lock)` в `src/AppLogger.cs` и проверить компиляцию.
- [x] 1.2 Обновить `src/LocalServer.cs`: развязать зависимость от `GuiShell` через колбэк `OnThemeChanged`, добавить `GET /api/server/info`, безопасный fallback `--lan` при ошибке доступа Windows (`Win32 == 5`) с текстом `netsh http add urlacl`, сбор `LanUrls` и исправить логирование команд стенда; проверить ответы `/api/server/info` и логов.

## 2. Интерфейсы TUI и WEB-сервера

- [x] 2.1 Реализовать интерактивный 4-вкладочный консольный клиент `src/TuiShell.cs` (вкладки «Камера и сервер», «Стенд прогона», «События / LPR / Rule», «Журнал логов», HTTP API, маскированный ввод пароля, `--status`) и проверить сборку без WebView2.
- [x] 2.2 Реализовать консольный хост WEB-сервера `src/WebServerConsole.cs` с баннером локальных/LAN URL, живым потоком логов и горячими клавишами (`[O]`, `[S]`, `[T]`, `[G]`, `[Q]`).

## 3. Усиление GUI, точка входа и сборка

- [x] 3.1 Добавить в `src/GuiShell.cs` нативное тематическое меню `MenuStrip`, системный трей `NotifyIcon` с корректным `Dispose`, диалог «О программе» и подключение к внешнему `LocalServer`.
- [x] 3.2 Обновить `src/Program.cs` (поддержка `#if CONSOLE_HOST`, флаги `--tui`, `--web`, `--server`, `--status`, `Mutex` для GUI-окна), обновить сборку (`DetectorQALab.exe` и `DetectorQALab.Tui.exe`) и генерацию ярлыков.

## 4. Документация и верификация

- [x] 4.1 Обновить `README.md` (три режима запуска и флаги).
- [x] 4.2 Выполнить чистую сборку, прогнать дымовые проверки HTTP API, `/api/server/info`, `DetectorQALab.Tui.exe --status`, а также запуска `DetectorQALab.exe --no-open`.

## Workflow follow-up

- Синхронизировать дельта-спеки в `openspec/specs/` и провалидировать `openspec validate --specs`.
- Заархивировать change в `openspec/changes/archive/`.
- Проверить сборку из чистого `git archive` и отправить коммит в приватный репозиторий `vi11er/ART-Spot`.
