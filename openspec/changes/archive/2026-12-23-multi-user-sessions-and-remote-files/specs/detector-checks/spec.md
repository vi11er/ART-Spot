# Дельта спецификации: Проверка детекторов (удалённые файлы)

## ADDED Requirements

### Requirement: Удалённая загрузка PCAP через браузер
Сервер обязан (SHALL) предоставлять эндпоинт `POST /api/pcap/upload?name=<filename>`, принимающий сырые байты `.pcapng` или `.pcap` (до 250 МБ), разбирающий их внутри сессии вызывающего клиента и сразу удаляющий временные загруженные файлы. WEB UI обязан (SHALL) автоматически использовать `<input type="file" multiple>` при удалённом доступе.

#### Scenario: Загрузка файла захвата из удалённого браузера
- **WHEN** удалённый клиент загружает `.pcapng` на `POST /api/pcap/upload?name=sample.pcapng`
- **THEN** сервер обязан (SHALL) добавить события только в сессию этого клиента, вернуть сводку импорта JSON и удалить временную папку из `%TEMP%`

### Requirement: Удалённое скачивание пруфов ZIP-архивом
Сервер обязан (SHALL) предоставлять `POST /api/checks/lpr/download-proof` и `POST /api/checks/rules/download-proof`, возвращающие валидный архив `application/zip` с файлами пруфов и очищающие все временные файлы из `%TEMP%`. WEB UI обязан (SHALL) автоматически запускать скачивание в браузере при удалённом доступе.

#### Scenario: Скачивание пруфов LPR и Rule в формате ZIP
- **WHEN** удалённый клиент запрашивает `POST /api/checks/lpr/download-proof` или `POST /api/checks/rules/download-proof`
- **THEN** сервер обязан (SHALL) ответить HTTP `200`, `Content-Type: application/zip`, `Content-Disposition: attachment`, вернуть корректный ZIP и не оставлять временных папок `ART_Spot_Proof_*`
