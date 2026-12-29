# Задачи: Нативный GUI на Avalonia UI 11

- [x] 1. Сделать контрольный коммит текущего состояния в Git и остановить фоновый LAN-сервер.
- [x] 2. Установить `.NET 8 SDK` и скачать офлайн-шрифты `Manrope` TTF в `src/Gui/Assets/Fonts/`.
- [x] 3. Адаптировать общий C#-бэкенд (`Models.cs`, `ConfigStore.cs`, `LocalServer.cs`, `RaysharpClient.cs`) под мультитаргет `.NET 4.0` + `.NET 8` и добавить персистентность `Theme`, `NewYearMode`, `AutoOpenStand`.
- [x] 4. Создать `src/Gui/DetectorQALab.Gui.csproj`, `Program.cs`, `ApiClient.cs`, `VlcEngine.cs`, `VlcVideoSurface.cs` (`RV32` -> `WriteableBitmap`).
- [x] 5. Реализовать дизайн-систему (Тёмная/Светлая темы, стили ART Cut, векторные иконки, `BBoxCanvasControl`, `SnowOverlayControl`, `JsonHighlighter`, `Win32Dwm`).
- [x] 6. Реализовать нативные окна `StandWindow`, `MainWindow` (4 вкладки + поповер камеры + трей + меню), `SettingsDialog`, `CustomFilesDialog`, `HelperDialogs`.
- [x] 7. Обновить `tools/build.bat`, `tools/setup.iss` (`AppVersion=3.0.0`), `.gitignore`, `README.md` и удалить устаревшие `src/GuiShell.cs` и `lib/*WebView2*`.
- [x] 8. Выполнить полную сборку `tools\build_setup.bat` и smoke-проверку (запуск Avalonia GUI, взаимодействие с `DetectorQALab.Tui.exe --status`, API стенда/паузы/LPR/demo, скриншоты окна в тёмной и светлой темах, отсутствие `ERROR` в логах).
- [x] 9. Синхронизировать дельту спеки, проверить `openspec validate --specs` и перенести изменение в архив.
