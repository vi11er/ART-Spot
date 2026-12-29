# Задачи: Журнал логов утилиты (Utility Logger)

## 1. Модуль логирования и интеграция на сервере

- [x] 1.1 Создать `src\AppLogger.cs` (C# 5): потокобезопасный кольцевой буфер (до 500 записей), уровни `INFO`/`WARN`/`ERROR`, запись в `logs\app.log` с ротацией по размеру (2 МБ -> `app.prev.log`) и методами `GetEntries(level, query)`, `Clear()`, `GetLogText()`, а также подключить `src\AppLogger.cs` в `build.bat` и проверить сборку.
- [x] 1.2 Инициализировать `AppLogger.Init(...)` в `Program.cs` (каталог `logs` рядом с `ConfigStore.ConfigPath`) и добавить логирование ключевых событий (старт/стоп сервера, подключение/ошибки в `RaysharpClient.cs`, запуск/смена пресетов стенда, импорт `.pcapng` и сохранение пруфов в `CheckSuiteService.cs` и `LocalServer.cs`) без записи паролей.

## 2. HTTP API и WEB UI

- [x] 2.1 Добавить эндпоинты `GET /api/logs` (`level`, `q`), `GET /api/logs/download` и `POST /api/logs/clear` в `LocalServer.cs` и проверить ответы через HTTP-запрос.
- [x] 2.2 Добавить вкладку «Журнал логов» в `ui\index.html`, стили в `ui\styles.css` и логику просмотра, фильтрации по уровню/тексту, автообновления, скачивания и очистки в `ui\app.js`.

## 3. Финальная проверка

- [x] 3.1 Выполнить `build.bat`, запустить `DetectorQALab.exe --no-open`, проверить `GET /api/logs`, `GET /api/logs/download`, `POST /api/logs/clear`, создание `app.log` на диске и отсутствие JS-ошибок в браузере.
