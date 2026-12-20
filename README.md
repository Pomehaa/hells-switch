# Hell’S Switch

**[Download for Windows x64](https://github.com/Pomehaa/hells-switch/releases/download/v1.9.4/Orbit.exe)** · [Release notes and checksum](https://github.com/Pomehaa/hells-switch/releases/tag/v1.9.4) · [Инструкция на русском](README.ru.md)

Switch between your own Codex Desktop profiles on Windows. See the remaining five-hour and weekly limits side by side, pin frequent profiles and switch from a compact bar above Codex.

![Codex profiles with the smiling starter character between the active profile and the recommendation](docs/profiles-infernal-en.png)

The demo above shows why Studio is recommended. Its lower remaining limit is 86%, compared with 54% for Main. Both time windows matter.

![Infernal path at stage one with XP, the progress theme switch and nine locked evolutions](docs/infernal-en.png)

**Infernal path** · One of ten forms is unlocked at the start. In this example, the next is 7 XP away. [How progression works](#character-progress)

## First run

1. **Download `Orbit.exe`** from the release. Save it in a folder you want to keep. This is a standalone, unsigned Windows x64 app. You can [verify the file or build it locally](docs/BUILD.md).
2. **Try the demo** without connecting an account. Open PowerShell in that folder and run `.\Orbit.exe --demo`. Select a sample profile to see how the interface works. Quit the demo when you are ready.
3. **Save your first profile.** Sign in to Codex Desktop. Quit any other account switcher from the system tray, launch `Orbit.exe` normally and click **Save current**. If you haven't signed in yet, choose **Sign in with browser**.
4. **Add another profile.** Click **Add** and complete sign-in in your browser. The current profile stays active until you switch.
5. **Finish running tasks** before clicking **Select** or **Switch**. Confirm and wait for Codex to reopen. Use **Switch back** to return to the previous profile.

> [!IMPORTANT]
> Switching restarts Codex Desktop. Local history is shared between profiles. Version 1.9.4 leaves switching to you, including when a limit reaches zero. Interrupted tasks do not resume automatically.

Real profiles require the Windows desktop version of Codex with its signed CLI and file-based sign-in. Hell’S Switch is an independent project. It is not affiliated with OpenAI.

## Daily use

| Action | Where to find it |
| --- | --- |
| Check all limits | `F5` in the switcher or the refresh button |
| Toggle the overlay | `Ctrl + Alt + C` |
| Select a saved profile | `Ctrl + Alt + 1–9`, using the manual order even when the list is sorted |
| Pin or edit a profile | Pin icon or **···** on its row |
| Hide email addresses | **Settings → Hide email addresses** |
| Change language | **Settings → Language → Русский / English** |
| Return to your usual palette | **Character → Progress theme** off |
| Fully close the app | **Quit** in the window or tray menu. The close button minimizes to the tray by default. |

Change or disable the global shortcuts under **Settings**. **Use expiring resets** is off by default. If enabled, a manual refresh can spend an eligible reset in its last ten minutes. `F5` refreshes every profile.

## Character progress

Pick one of two paths under **Character**. Each has ten stages. One newly observed percentage point spent from a five-hour allowance earns one XP. The first reading sets a baseline. Weekly usage does not count twice.

Select an unlocked form to change your look. **Progress theme** follows the selected form. Turning it off keeps your XP and restores your palette. Once you finish one path, **Change path → Start from zero** starts the other and preserves the first. Complete both to switch freely. The discoveries are yours to make.

## If something looks wrong

- **Saved** or **Sign-in unconfirmed** means the displayed limits may be old. Use **··· → Diagnostics** and check again. A percentage that stays at 100% after a small request is inconclusive.
- **Sign in again** means the sign-in needs attention. Sign in through Codex, then use **Settings → Current Codex sign-in → Save current** or **Save current** on the Profiles page when shown.
- **CLI missing** — open or update Codex Desktop, then use **Settings → Local data → Check CLI**. The app expects the signed CLI supplied with Codex.
- **Update** — quit the switcher from its tray menu, replace `Orbit.exe` in the same folder and launch it again.

## Local data

The switcher reads and replaces `auth.json` in `CODEX_HOME` (by default `%USERPROFILE%\.codex`). It stores profile sign-ins and settings in `%LOCALAPPDATA%\OrbitCodex\profiles.dpapi` using Windows DPAPI for the current Windows user. It also reads local Codex activity for diagnostics and uses the Codex CLI to request account and usage information.

The Profiles page may occasionally show a promotional banner. Clicking it opens a Telegram bot. This is optional.

**Keep account files private.** Never attach sign-in files, profile storage, tokens, raw logs or unredacted screenshots to public issues. [How to report a problem](CONTRIBUTING.md) · [Build and test](docs/BUILD.md)
