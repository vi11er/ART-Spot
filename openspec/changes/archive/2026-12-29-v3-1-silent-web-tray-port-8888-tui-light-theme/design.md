# Design: Архитектурные решения релиза v3.1.0

## Context
См. `proposal.md` — задача объединяет UX-доработки и оптимизации для всех трёх интерфейсов поверх общего C#-бэкенда (`src/*.cs`, компилируемого одновременно в C# 5 / `.NET 4.0` и `.NET 8`).

## Goals / Non-Goals

**Goals:**
- Убрать консольное окно при запуске WEB-режима через ярлык, сохранив доступ к консоли по требованию (`DetectorQALab.Tui.exe --web`).
- Унифицировать порт по умолчанию в одной константе (`LocalServer.DefaultPort = 8888`).
- Привести Светлую тему к нейтральному матовому тону без бликов и желтизны синхронно в Avalonia GUI, DWM-заголовке Windows 11 и WEB UI.
- Поднять качество визуализации TUI и отзывчивость GUI без добавления сторонних зависимостей.

**Non-Goals:**
- Отказ от совместимости `src/*.cs` с `csc.exe` (.NET Framework 4.0) ради новых NuGet-пакетов для TUI (Spectre.Console и т.п.).
- Изменение Тёмной темы и протокола взаимодействия с IP-камерами.

## Decisions

1. **Тихий WEB-режим через `DetectorQALab.exe --web` и общий `TrayHelper.cs`**
   - *Выбор:* использовать уже существующий `WinExe` (`DetectorQALab.exe`) с `ShutdownMode.OnExplicitShutdown` и выделенным `TrayHelper.CreateWebTrayIcon`, а консольный вывод оставить в `DetectorQALab.Tui.exe --web`.
   - *Альтернативы:* скрывать консоль `FreeConsole()` в `DetectorQALab.Tui.exe` (даёт видимое мигание окна консоли при старте) или писать отдельный третий `.exe` (усложняет сборку и установщик).
   - *Критическая деталь .NET 8:* `Assembly.GetExecutingAssembly().Location` на .NET 8 возвращает `DetectorQALab.dll`, а не `.exe`. Поэтому `Program.cs` и `TrayHelper.ResolveGuiExe` используют `Environment.ProcessPath` с явной проверкой `.EndsWith(".exe")` и fallback на `Path.Combine(exeDir, "DetectorQALab.exe")`.

2. **Единые константы порта `LocalServer.DefaultPort = 8888` / `MaxDefaultPort = 8927`**
   - *Выбор:* вынести диапазон портов в константы `LocalServer` и ссылаться на них из `Program.cs`, `Gui/Program.cs`, `TuiShell.cs`, `WebServerConsole.cs`, `ApiClient.cs` и документации.
   - *Альтернатива:* оставить разрозненные литералы `18760` — ведёт к рассинхронизации при автоподключении GUI/TUI/WEB.

3. **Нейтральная матовая Светлая тема (`#D5D6DA` / `#E1E2E6`)**
   - *Выбор:* после итераций от слишком яркого (`#EBEEF4`) и слишком тёплого/жёлтого (`#D4D2CD` / `#E0DED9`) зафиксирована нейтральная матовая палитра (`B >= G >= R`: `#D5D6DA` фон, `#E1E2E6` панели, `#D8D9DE` поля ввода, `#202128` текст, `#674DB6` акцент, `#ECEEF3` текст на акценте, DWM `0x00E6E2E1`).
   - *Синхронизация:* единые токены применены в `AppThemes.axaml`, `AppStyles.axaml`, `Win32Dwm.cs`, `SettingsDialog.cs`, `MainWindow.Stand.cs`, `ui/styles.css` (`styles.css?v=12`).

4. **Собственный буферизованный TrueColor ANSI-движок в `TuiShell.cs`**
   - *Выбор:* включить `ENABLE_VIRTUAL_TERMINAL_PROCESSING` через `kernel32.dll` (`GetStdHandle`/`SetConsoleMode`), рендерить весь кадр в один `StringBuilder` с ANSI-aware подсчётом видимой ширины (`PadAnsiLine`), скруглёнными рамками `╭─╮│╰─╯` и откатом на legacy `ConsoleColor` / чистый UTF-8 при перенаправлении вывода.
   - *Альтернатива:* подключить Spectre.Console — потребовало бы .NET 8 для TUI и увеличило размер/зависимости, нарушив лёгкий автономный `DetectorQALab.Tui.exe`.

5. **Точечные оптимизации без изменения контрактов**
   - Кэширование ссылок карточек `_presetCards` и дифф-обновление подсветки активной карточки (`SetPresetCardVisual`) вместо полной перестройки `UniformGrid`.
   - `Bitmap.DecodeToWidth(640)` при загрузке превью изображений в правой панели инспектора.
   - Кэш `_cachedJson` в `ConfigStore` (инвалидируется при изменении конфигурации).
   - Пропуск тиков `SnowOverlayControl`, когда главное окно свёрнуто (`WindowState.Minimized`).

## Risks / Trade-offs
- `[Порт 8888 занят другим сервисом на ПК коллеги]` → `LocalServer.Start` автоматически перебирает диапазон `8888..8927` и выбирает первый свободный порт; флаг `--port` позволяет задать порт вручную.
- `[Устаревший терминал Windows без поддержки TrueColor ANSI]` → при неуспешном включении VT-режима или перенаправлении вывода `TuiShell` автоматически откатывается на стандартный вывод без артефактов escape-последовательностей.
