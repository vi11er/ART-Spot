# Предложение: Нативный GUI на Avalonia UI 11 (.NET 8 + Skia + LibVLC)

## Зачем
Текущий десктопный GUI работает как оболочка WinForms поверх встроенного браузера Edge WebView2 (`src/GuiShell.cs`). Для полностью нативного настольного приложения без браузера, HTML и JS внутри окна, с аппаратным рендерингом Skia, встроенным всеядным медиаплеером LibVLC и единым установщиком `ART_Spot_Setup.exe`, нужно заменить только слой GUI, полностью сохранив общий C#-бэкенд, TUI и WEB UI.

## В рамках задачи
- Новый нативный проект `src/Gui/DetectorQALab.Gui.csproj` на Avalonia UI 11 (`.NET 8`, `win-x64` self-contained).
- Переиспользование общего C#-бэкенда (`Models.cs`, `AppLogger.cs`, `ConfigStore.cs`, `MediaLibrary.cs`, `RaysharpClient.cs`, `CheckSuiteService.cs`, `LocalServer.cs`) с поддержкой мультитаргета `.NET 4.0` + `.NET 8`.
- Воспроизведение видео и аудио без WebView и без HWND-airspace проблем: `VlcVideoSurface` (`LibVLCSharp` -> `RV32` -> `WriteableBitmap`) и отдельный `VlcAudioPlayer`.
- Полный визуальный перенос ART Cut Variant A1 (Тёмная и Светлая темы, офлайн-шрифт `Manrope` TTF, Новогодний режим со снегом и зимним логотипом, векторные иконки, все 4 вкладки: Стенд, LPR BBox, Правила Rule, Логи, модальные окна, системный трей, расширенная строка заголовка с меню `Режимы: WEB UI / TUI`).
- Нативное второе окно стенда `StandWindow` (видео, фото, аудио RSD, 60 FPS анимация номеров LPR, оверлей подписи, полный экран `F`).
- Персистентность настроек интерфейса (`Theme`, `NewYearMode`, `AutoOpenStand`) в `%APPDATA%\DetectorQALab\config.json`.
- Обновление `tools/build.bat`, `tools/setup.iss` (версия `3.0.0`), `.gitignore`, `README.md` и удаление устаревших файлов `src/GuiShell.cs` и `lib/Microsoft.Web.WebView2.*`.

## Вне рамок задачи
- Переписывание или удаление браузерного WEB UI (`ui/`) и консольного клиента (`TuiShell.cs`, `WebServerConsole.cs`) — они остаются рабочими для доступа по локальной сети и из терминала.
- Изменение логики протокола камер Raysharp, форматов пруфов `LPR_BBox_*` / `Rule_Check_*` и путей конфигурации `%APPDATA%\DetectorQALab\`.
- Публикация в сторонние магазины и настройка автообновления.
