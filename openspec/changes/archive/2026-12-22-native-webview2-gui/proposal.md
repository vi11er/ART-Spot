# Предложение: Нативное GUI-окно Windows (WinForms + WebView2)

## Зачем
Для ежедневной работы утилита должна запускаться как полноценная оконная программа Windows (`.exe` без чёрного консольного окна и без зависимости от окна внешнего браузера `msedge.exe --app`), сохраняя при этом весь готовый интерфейс, видеоплеер, темы и анимации.

## Что меняется
- **Входит в scope:**
  - Переключение сборки `DetectorQALab.exe` на подсистему Windows GUI (`/target:winexe`) с подключением официальных сборок `Microsoft.Web.WebView2` (`Core`, `WinForms`, `WebView2Loader.dll`).
  - Новый модуль `src\GuiShell.cs`: нативное окно WinForms (`ART Spot`, `1420×900`) с иконкой лиса из `DetectorQALab.exe`, тёмным фоном до инициализации и встроенным `WebView2`, хранящим профиль в `%APPDATA%\DetectorQALab\webview2\` (или `data\webview2\`).
  - Нативное дочернее окно стенда (`ART Spot — Стенд`) при открытии `/stand` через `NewWindowRequested`, с поддержкой нативного полноэкранного режима по `ContainsFullScreenElementChanged` (клавиша `F` на 2-м мониторе).
  - Безопасный fallback: при отсутствии WebView2 Runtime или передаче флага `--browser` открывать UI во внешнем браузере; при `--no-open` работать в фоновом серверном режиме.
- **Вне scope:**
  - Переписывание HTML/CSS/JS-интерфейса на классические контролы WinForms/WPF.

## Возможности

### Новые возможности
- `desktop-gui`: Нативная оконная оболочка Windows (WinForms + WebView2) для главного окна и окна стенда с fallback на браузер.

### Изменённые возможности
<!-- Нет изменений существующих требований -->

## Влияние
- **Зависимости:** `Microsoft.Web.WebView2.Core.dll`, `Microsoft.Web.WebView2.WinForms.dll`, `WebView2Loader.dll` рядом с `DetectorQALab.exe`.
- **Код и сборка:** `build.bat`, `src\Program.cs`, новый `src\GuiShell.cs`.
