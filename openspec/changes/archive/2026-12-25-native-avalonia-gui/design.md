# Архитектура: Нативный GUI ART Spot на Avalonia UI 11

## Архитектура
- **`bin\DetectorQALab.Tui.exe` (`.NET Framework 4.0`, `csc.exe`):** консольный хост для `--tui`, `--web`, `--server`, `--status`. Собирается без SDK, строго C# 5.
- **`bin\DetectorQALab.exe` (`.NET 8`, `Avalonia 11.2.5`, `win-x64` self-contained):** десктопный GUI без WebView2. При отсутствии работающего сервера запускает `LocalServer` внутри процесса; при наличии уже запущенного — подключается как клиент к `http://127.0.0.1:<port>/`.
- **Синхронизация:** `ApiClient` (`HttpClient` + SSE `/api/stream` с автопереподключением) синхронизирует статус камеры, живые сработки и состояние стенда между GUI, нативным `StandWindow`, TUI и WEB UI.

## Мультитаргет общего бэкенда
- `Models.cs`: на `#if NET8_0_OR_GREATER` `JsonUtil` использует `System.Text.Json` (`IncludeFields = true`, `PropertyNameCaseInsensitive = true`, `JavaScriptEncoder.UnsafeRelaxedJsonEscaping`); на `.NET 4.0` остаётся `JavaScriptSerializer`. В `AppConfig` добавлены `Theme`, `NewYearMode`, `AutoOpenStand`.
- `ConfigStore.cs`: нормализация `Theme` и метод `UpdateUiPrefs`.
- `LocalServer.cs`: WinForms-диалоги обёрнуты в `#if !NET8_0_OR_GREATER`; для `.NET 8` добавлены хуки `PickFilesHandler`, `PickFileHandler`, `PickFolderHandler`, подключённые к нативному `StorageProvider` в `MainWindow`. Добавлен `POST /api/ui/prefs`.
- `RaysharpClient.cs`: устаревшая настройка `Ssl3` скрыта под `#if !NET8_0_OR_GREATER`.

## Медиарендер без airspace
- Вместо `VideoView` (`NativeControlHost` HWND) используется `VlcVideoSurface` (`LibVLCSharp.Shared.MediaPlayer`, `--avcodec-hw=none`, `SetVideoFormatCallbacks` с хромой `RV32`, двойная буферизация неуправляемой памяти и копирование в Avalonia `WriteableBitmap`). Это позволяет рисовать поверх видео скруглённые рамки, оверлей подписи, снег, поповеры и модальные окна без артефактов.
- Для аудио-пресетов (`RSD`) используется отдельный `VlcAudioPlayer` без видеоколлбэков.
- Анимации номеров LPR (`approach`, `rotate`, `night_glow`, `static`) выполняются нативно через `DispatcherTimer` (60 FPS) + `Stopwatch` + `ScaleTransform` / `RotateTransform` с сохранением паузы и переключением фонов (`road` по умолчанию).
