# Verify, build and test · Проверка и сборка

[English guide](../README.md) · [Инструкция на русском](../README.ru.md)

## Verify the Windows download / Проверка файла

Download `HellsSwitch.exe` and `SHA256SUMS.txt` from the [same release](https://github.com/Pomehaa/hells-switch/releases/tag/v1.9.8.2). From their folder, run the following in PowerShell.

Скачайте `HellsSwitch.exe` и `SHA256SUMS.txt` из [одного релиза](https://github.com/Pomehaa/hells-switch/releases/tag/v1.9.8.2). Откройте PowerShell в папке с обоими файлами и выполните проверку.

```powershell
$entry = (Get-Content -LiteralPath .\SHA256SUMS.txt -Raw -ErrorAction Stop).Trim()
if ($entry -notmatch '^([a-f0-9]{64})\s+HellsSwitch\.exe$') { throw 'Unexpected checksum file' }
$expected = $Matches[1]
$actual = (Get-FileHash -LiteralPath .\HellsSwitch.exe -Algorithm SHA256 -ErrorAction Stop).Hash
if ($actual -ne $expected -or $actual -ne 'd322b62988505ea23f4e235b6966f609743ed9a4f76217f47f1cb117ee059fe5') { throw 'Checksum mismatch' }
$actual
```

**HellsSwitch.exe · 1.9.8.2 · Windows x64**<br>
`d322b62988505ea23f4e235b6966f609743ed9a4f76217f47f1cb117ee059fe5`

This checks that the file matches the release. It does not authenticate the publisher. The executable is unsigned. Do not run it if the values differ.

Сумма подтверждает совпадение файла с опубликованной сборкой. Цифровой подписи издателя нет. Если суммы отличаются, не запускайте файл.

> [!WARNING]
> A user reported that Microsoft Defender quarantined a file named `Orbit.exe`. Its version and hash are unknown. If your antivirus flags a download, leave it in quarantine and keep protection enabled.
>
> Один пользователь сообщил, что Microsoft Defender поместил файл `Orbit.exe` в карантин. Версия и контрольная сумма того файла неизвестны. Если антивирус обнаружил угрозу, оставьте файл в карантине и не отключайте защиту.

## Build from source / Сборка из исходников

Use Windows x64, PowerShell and .NET Framework 4.8 with WPF and its 64-bit C# compiler. From the repository root, run the commands below. All art and animations are included. Building does not download dependencies or require a Codex account.

Понадобятся Windows x64, PowerShell и .NET Framework 4.8 с WPF и 64-разрядным компилятором C#. Выполните команды из корня репозитория. Все ресурсы уже включены, сборка не скачивает зависимости и не требует входа в Codex.

```powershell
.\build.ps1
.\dist\HellsSwitch.exe --demo
```

Run `.\dist\HellsSwitch.exe` without `--demo` to use real profiles. A fresh build has a new compiler timestamp and module ID, so the release checksum applies only to the published binary.

Для работы со своими профилями запустите `.\dist\HellsSwitch.exe` без `--demo`. При сборке компилятор создаёт новую метку времени и идентификатор модуля, поэтому контрольная сумма релиза относится только к опубликованному файлу.

## Tests / Проверки

```powershell
.\test.ps1
.\test.ps1 -Full
```

The first command runs seven test suites. The second includes them all, plus WPF layout and animation checks. Run either command from an interactive Windows desktop. Test logs and fixtures go into a new folder under `%TEMP%`. The script prints the exact path.

Первая команда выполняет семь наборов проверок. Вторая включает их все и дополнительно проверяет вёрстку WPF и анимацию. Для запуска нужен рабочий стол Windows. Скрипт выводит путь к отдельной папке тестовых данных и отчётов в `%TEMP%`.

> [!NOTE]
> The full test creates preview images of all stages. Skip those files to avoid spoilers.<br>
> Полный тест создаёт изображения всех стадий. Не открывайте результаты отрисовки, если хотите сохранить интригу.

## Source layout / Структура

| Path | Purpose |
| --- | --- |
| `src/Core.cs`, `src/Server.cs` | Profile storage, account checks and the Codex CLI |
| `src/Windows.cs`, `src/DesktopExit.cs` | Windows integration and restart handling |
| `src/Ui.cs`, `src/Pages.cs`, `src/Integration.cs` | WPF window, tray, shortcuts and overlay |
| `src/CharacterProgress.cs` | XP and path selection |
| `assets/prepare.ps1` | Validates resource archives and resolves stage text in the build directory |
| `obj/`, `dist/` | Generated files and local build output, excluded from Git |

The resource packs are ordinary ZIP files with media and translations. They keep surprises out of GitHub previews. The build expands them locally under `obj/`. Edit source code in `src/`.

В архивах лежат изображения, анимации и переводы. На страницах GitHub они скрыты от случайного просмотра. Сборка распаковывает их в `obj/`. Изменения кода вносите в `src/`.

## 1.9.8.2 checks / Проверки 1.9.8.2

Use `test.ps1 -Full` to test switching order, cancellation and recovery with sample profiles and a separate test window. The suite also covers weekly groups, the overlay, audio error reporting, background refreshes and character animation.

Команда `test.ps1 -Full` проверяет порядок переключения, отмену и повторный запуск на вымышленных профилях и отдельном тестовом окне. В набор также входят проверки свёрнутой группы, оверлея, диагностики аудио, фоновых обновлений и анимации персонажа.
