# Hell’S Switch

**[Download 1.9.8.2 for Windows x64](https://github.com/Pomehaa/hells-switch/releases/download/v1.9.8.2/HellsSwitch.exe)** · [Release notes and checksum](https://github.com/Pomehaa/hells-switch/releases/tag/v1.9.8.2) · [Инструкция на русском](README.ru.md)

Switch between your own Codex Desktop profiles on Windows. See the remaining five-hour and weekly limits side by side, pin frequent profiles and switch from a compact bar above Codex.

![Codex profiles with the smiling starter character between the active profile and the recommendation](docs/profiles-infernal-en.png)

The demo above shows why Studio is recommended. Its lower remaining limit is 86%, compared with 54% for Main. Both time windows matter.

![Infernal path at stage one with XP, the progress theme switch and nine locked evolutions](docs/infernal-en.png)

**Infernal path** · One of ten forms is unlocked at the start. In this example, the next is 7 XP away. [How progression works](#character-progress)

## First run

> [!IMPORTANT]
> **Upgrading from Orbit.exe?** Choose **Quit** in the old app’s tray menu. Save `HellsSwitch.exe` in your usual folder and update shortcuts to point to it. Your profiles and settings stay in place. If **Start with Windows** was enabled, turn it off and back on in the new app to update the startup path.

1. **Download `HellsSwitch.exe`** from the release. Save it in a folder you want to keep. This is a standalone, unsigned Windows x64 app. [Check the file and read the security note](docs/BUILD.md) before running it.
2. **Try the demo** without connecting an account. Open PowerShell in that folder and run `.\HellsSwitch.exe --demo`. Select a sample profile to see how the interface works. Quit the demo when you are ready.
3. **Choose a side first.** On the first launch, pick the Infernal or Angel path. This only selects the starting character theme. Existing installations with a saved path go straight to profiles.
4. **Save your first profile.** Sign in to Codex Desktop. Quit any other account switcher from the system tray, launch `HellsSwitch.exe` normally and click **Save current**. If you haven't signed in yet, choose **Sign in with browser**.
5. **Add another profile.** Click **Add** and complete sign-in in your browser. The current profile stays active until you switch.
6. **Finish running tasks** before clicking **Select** or **Switch**. Confirm and wait for Codex to reopen. Use **Switch back** to return to the previous profile.

> [!IMPORTANT]
> Switching restarts Codex Desktop. Local history is shared between profiles. Switching remains manual even when a limit reaches zero. Interrupted tasks do not resume automatically.

Real profiles require the Windows desktop version of Codex with its signed CLI and file-based sign-in. Hell’S Switch is an independent project. It is not affiliated with OpenAI.

## Daily use

**Settings → Switch without confirmation** changes when Codex closes. With this option on, the switcher closes Codex before checking the selected profile online. If verification fails or you cancel before the profile changes, the switcher tries to reopen the previous profile if Codex was running. With the option off, verification runs before Codex closes. Finish active tasks before switching.

**Profiles with 0% left for the week** appear in a collapsed group at the bottom of the list, including pinned profiles. Select **Show** to expand the group or **Hide** to collapse it again. The overlay skips these profiles and hides when every profile is out of weekly quota. Shortcut numbers stay the same.

When weekly quota runs out, the profile name, zero values and warning turn gray and the avatar becomes monochrome. On dark backgrounds, hovering over the row or using Tab to focus its controls brightens the text. A five-hour limit alone keeps its red warning.

If **Progress theme** is off or you haven't chosen a path yet, a sleeping crescent moon replaces the initials. With **Progress theme** on, the avatar shows a sleeping devil or angel to match your path. Hover over the avatar to see the reset time when available. Once Codex reports a positive weekly balance, the initials and overlay entry return. Running out of five-hour quota alone leaves both in place.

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

- **Audio error** — open **Settings → Diagnostics → Open log**. The log shows the requested model and reasoning effort when Codex records them. An older chat may still include audio. Try a short recording in a new chat with GPT‑6.3 Astra. A model listing that includes audio does not guarantee that a specific request will succeed.
- **Saved** or **Sign-in unconfirmed** means the displayed limits may be old. Use **··· → Diagnostics** and check again. A percentage that stays at 100% after a small request is inconclusive.
- **Sign in again** means the sign-in needs attention. Sign in through Codex, then use **Settings → Current Codex sign-in → Save current** or **Save current** on the Profiles page when shown.
- **CLI missing** — open or update Codex Desktop, then use **Settings → Local data → Check CLI**. The app expects the signed CLI supplied with Codex.
- **Update** — quit the switcher from its tray menu, replace `HellsSwitch.exe` in the same folder and launch it again.

## Local data

The switcher reads and replaces `auth.json` in `CODEX_HOME` (by default `%USERPROFILE%\.codex`). It stores profile sign-ins and settings in `%LOCALAPPDATA%\OrbitCodex\profiles.dpapi` using Windows DPAPI for the current Windows user. It also reads local Codex activity for diagnostics and uses the Codex CLI to request account and usage information.

The Profiles page may occasionally show a promotional banner. Clicking it opens a Telegram bot. This is optional.

**Keep account files private.** Never attach sign-in files, profile storage, tokens, raw logs or unredacted screenshots to public issues. [How to report a problem](CONTRIBUTING.md) · [Build and test](docs/BUILD.md)
