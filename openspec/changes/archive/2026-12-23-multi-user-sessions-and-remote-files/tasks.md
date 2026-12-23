# Tasks

## 1. Бэкенд и сборка

- [x] 1.1 Добавить ссылки `System.IO.Compression.dll` и `System.IO.Compression.FileSystem.dll` в `tools/build.bat` для обеих сборок.
- [x] 1.2 Обновить `src/LocalServer.cs`: маркировка `X-ArtSpot-Access` и `X-ArtSpot-Client-Ip` в `HandleLanClient`, класс `ClientSession`, таблица сессий с cookie `artspot_sid` и `?sid=`, независимый таймер стенда и очистка простаивающих сессий (30 мин), защита локальных диалогов и темы для LAN-клиентов, поля `sessionId`/`isRemoteClient`/`activeSessions` в `/api/server/info`.
- [x] 1.3 Добавить в `src/LocalServer.cs` эндпоинты `POST /api/pcap/upload`, `POST /api/checks/lpr/download-proof` и `POST /api/checks/rules/download-proof` с гарантированной очисткой временных каталогов в `%TEMP%`.

## 2. Фронтенд

- [x] 2.1 Обновить `ui/app.js`: определение `isRemoteClient` и `sessionId`, передача `?sid=` в `/stand`, загрузка `.pcapng` через `<input type="file" multiple>` и скачивание ZIP-архивов пруфов для удалённых клиентов.
- [x] 2.2 Обновить `ui/stand.js`: поддержка `?sid=` для SSE, polling, команд стенда и `BroadcastChannel`.

## 3. Документация и верификация

- [x] 3.1 Обновить `README.md` (описание изолированных LAN-сессий и браузерного импорта/скачивания пруфов).
- [x] 3.2 Пересобрать проект через `tools\build.bat`, перезапустить сервер на `<IP>:18760` и прогнать проверки изоляции двух сессий, `?sid=`, загрузки `.pcapng`, скачивания LPR/Rule ZIP-пруфов, очистки `%TEMP%`, запрета `/api/dialog/*` и `openspec validate --specs`.

## Workflow follow-up

- Синхронизировать дельта-спеки в `openspec/specs/`, заархивировать change и отправить изменения в приватный репозиторий `vi11er/ART-Spot`.
