# Архитектура: Нативное GUI-окно Windows (WinForms + WebView2)

## Контекст
См. `proposal.md`. Компиляция ведётся через `.NET Framework 4.0` `csc.exe` (строгий C# 5) без установленного .NET SDK. На машине уже установлен Edge WebView2 Runtime, а рядом с `.exe` подключены официальные `net462` + `win-x64` библиотеки из пакета `Microsoft.Web.WebView2 1.0.2903.40`.

## Цели и ограничения

**Goals:**
- Запускать `DetectorQALab.exe` как чистое GUI-приложение (`/target:winexe`) без консольного окна.
- Использовать единый `CoreWebView2Environment` с `UserDataFolder` в `%APPDATA%\DetectorQALab\webview2\` (или `data\webview2\` в portable-режиме).
- Перехватывать `NewWindowRequested` для `/stand`, чтобы окно стенда открывалось как отдельное нативное окно WinForms, а закрытие главного окна корректно останавливало сервер и завершало процесс.

**Non-Goals:**
- Отключение локального `HttpListener` — он остаётся для SSE, стриминга видео `/api/stream` и совместимости с внешним доступом `--lan`.

## Решения
1. **Использование `Microsoft.Web.WebView2.WinForms` (из NuGet `net462`) с `csc.exe /target:winexe`.**
   - *Обоснование:* Работает напрямую с `csc.exe` без MSBuild/VS, даёт нативное окно, иконку и `FormWindowState.Maximized` для полноэкранного стенда.
2. **Общий `CoreWebView2Environment` в одном каталоге профиля.**
   - *Обоснование:* Главное окно и окно стенда делят сессию/кэш без мусора в папке проекта.
3. **Запрет блокирующих `async/await` конструкций C# 5 в пользу явных `ContinueWith` / `TaskScheduler.FromCurrentSynchronizationContext()` или событий `CoreWebView2InitializationCompleted`.**
   - *Обоснование:* `csc.exe` v4.0.30319 (C# 5) поддерживает `async/await` с `System.Threading.Tasks`, но подписка на `CoreWebView2InitializationCompleted` проще, предсказуемее и не требует лишних обёрток на `.NET 4.0`.

## Риски и компромиссы
- [Отсутствие WebView2 Runtime на старом ПК] → Проверка `CoreWebView2Environment.GetAvailableBrowserVersionString()` в `try/catch` и автоматический откат на внешний браузер + `Application.Run()`/tray-less fallback.
- [Залипание процесса в фоне после закрытия окна] → В `FormClosed` главного окна вызывать `Application.ExitThread()` и корректно освобождать `LocalServer` и `RaysharpClient`.
