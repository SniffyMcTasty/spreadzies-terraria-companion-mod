# Spreadzies' Terraria Companion

A client-side tModLoader bridge for the browser dashboard. It reads the mod list, default item definitions and a small world snapshot. It adds no gameplay content and needs no server installation. The application remains private. The [release requirements](docs/release.md) cover moderation and security clearance.

## Build and play on Windows

Install and enable [Boss Checklist](https://steamcommunity.com/sharedfiles/filedetails/?id=2669644269) 2.2.4 or later for the supported setup. The dependency is mandatory by design. Loader enforcement and the progression adapter are pending. See the [dependency contract](docs/architecture.md#progression-dependency).

Pair for up to 24 hours in the current world. The limit runs from successful pairing and includes pauses and time away from the browser. After a timeout or crash, open the companion window and pair again. Leaving a world, disconnecting, changing connection settings or pressing **F9** ends access. Rejoining the same world requires a new code. The private build checks signed security status over Tailscale even when previewing the dashboard locally. Check the system clock and Tailscale if the security notice blocks pairing. See [world access](docs/architecture.md#phase-1b) and [private service operation](docs/release.md#private-security-status).

Install Steam Terraria and stable tModLoader. The current target is the 2026.10 stable line (2026.10.3.1, Terraria 1.4.4.9), C# 12 and .NET SDK 8.0.428. Standalone Terraria may have a different version. Use PowerShell 7 (pwsh) from this checkout. Windows PowerShell 5.1 can block local scripts under its default policy. Close Terraria before installing.

```powershell
.\scripts\build.ps1             # package only
.\scripts\build.ps1 -Install    # build, verify and install
```

Steam library discovery reads the current account's library list. Set `TML_HOME` to the directory containing `tMLMod.targets` for a different installation. Set `TML_DATA` to the active profile containing Mods for a custom save directory. The default follows Windows Documents, including redirection. An optional local SDK under `%LOCALAPPDATA%\Spreadzies\sdk` takes precedence over PATH.

The build imports the installed targets directly and passes a fresh isolated save directory to the loader's packager. No ModSources link is needed. Use the script for packaging. The project rejects packaging without a staging profile. For a compile-only IDE build set BuildMod=false. Only installation replaces this mod's package. Enable it in Manage Mods and reload manually. Repeat after source changes. tModLoader requires a reload to replace assemblies.

Connect to Tailscale and enter a world. Open your inventory and select **Companion** below the accessory slots, or press **End** to see your private code. Select **Open dashboard** and enter the code before the countdown ends. Drag the title bar to move the window. It keeps its position until the mod reloads. Select **X** in the top-right corner, select **Companion** again or press **End** to close the window. Closing it cancels an unused code.

After pairing, the window shows **Dashboard connected**. Refreshing or returning to the dashboard in the same browser tab reconnects automatically when session storage is available. You can toggle the window freely and select **Reopen dashboard** to return even after closing every tab. **F9** revokes access by default. In **Settings → Controls**, find **Spreadzies' Terraria Companion** and select **Toggle companion window** to bind a different key. Existing profiles retain saved bindings.

After pairing, the dashboard shows sync progress and counts for Terraria items, modded items and mods that add items. These totals describe the loaded game, regardless of what you own or have unlocked. Item names use the game language at capture. Pair again after changing language to refresh them.

Mod Configuration defaults to **Private HTTPS test** with the [private development dashboard](https://dev.terraria-companion.spreadzies.click/en/dashboard/). Select that environment if an existing profile still targets Local. Local points to 127.0.0.1:5173 for workstation development. The local API defaults to port 18765.

## Development

```powershell
python -m venv .venv
.\.venv\Scripts\python -m pip install -r requirements.txt
.\scripts\test.ps1
.\scripts\harness.ps1
```

The portable suite uses real sockets and synthetic worlds. The harness accepts `change`, `leave`, `enter` and `quit`. Its interactive console displays a synthetic code. Reserve redirected output for the test driver's private pipe. Never capture pairing traffic or share codes. See [architecture and game checks](docs/architecture.md), [protocol](docs/protocol.md), [release preparation](docs/release.md) and [roadmap](docs/ROADMAP.md).
