# BasaltTray 1.1.0

Windows tray manager for a locally installed Basalt inference server. Provides model load/unload, model file selection, configuration editing, API addresses, login startup options and update checks.

## Requirements
Windows, .NET Framework 4, Basalt installed at `C:\Basalt`, server port 8080, and a compatible `.basalt` model. This project is unofficial and is not affiliated with Basalt.

## Build
Run in PowerShell from this folder:

```powershell
& "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe" /nologo /codepage:65001 /target:winexe /out:BasaltTray.exe /reference:System.Windows.Forms.dll /reference:System.Drawing.dll /reference:System.Web.Extensions.dll BasaltTray.cs
```

Run the executable and right-click its tray icon. Model configuration changes apply after restarting the server. An existing model is not copied. Model update verification supports the official Qwen4 NVFP4 and MXFP8 packs only, and reads the entire file. No updates are installed automatically. The server-stop control only manages the process started in the current tray session and forcibly terminates its process tree.

## Status
Prototype: compilation and process startup were checked. GUI, autostart, model controls and update checks have not been tested end-to-end. Use backups. The binary is unsigned. Local API addresses use localhost and port 8080.

# BasaltTray 1.1.0 — русский

Менеджер Basalt для системного трея Windows: загрузка и выгрузка модели, выбор локального файла, настройки, адреса API, автозапуск и проверка обновлений. Не является официальным приложением Basalt.

Нужны Windows, .NET Framework 4, Basalt в `C:\Basalt` и совместимая модель. Команда сборки приведена выше. Настройки модели применяются после перезапуска сервера; выбранный файл модели не копируется. Проверка обновления модели доступна только для официальных файлов Qwen4 NVFP4 и MXFP8 и считывает весь файл.

Это прототип: проверены сборка и запуск процесса, но интерфейс, автозапуск, управление моделью и сетевые проверки ещё не прошли сквозное тестирование. Остановка сервера принудительно завершает только дерево процессов, запущенное текущим сеансом BasaltTray. EXE не подписан.



## Lazy loading / Отложенная загрузка

In model settings, enable **Load on first request** and set the idle unload timeout in seconds (0 disables it). Restart Basalt to apply. The server stays available while the model is unloaded; first inference waits for loading.

В настройках модели включите загрузку при первом запросе и задайте время выгрузки после простоя в секундах (0 — отключить). Для применения перезапустите Basalt. Сервер остаётся доступным, но первый ответ потребует загрузки модели.

## Language / Язык

Right-click the tray icon and choose **Language / Язык** to switch between Russian and English. The choice is saved in `%LOCALAPPDATA%\BasaltTray\language.txt`.

Щёлкните значок в трее правой кнопкой и выберите **Language / Язык**, чтобы переключить русский или английский. Выбор сохраняется в `%LOCALAPPDATA%\BasaltTray\language.txt`.
