# GameShelf

🇮🇹 [Italiano](README.md) · 🇬🇧 English

A **Xbox Game Bar** widget that lists every game installed on your PC in one clean library. Free, no account, no paid options.

Press `Win + G`, open GameShelf, pick a game and launch it — with mouse, keyboard, touch or controller.

> Independent project, not affiliated with or endorsed by Microsoft, Valve, Epic Games, GOG, Ubisoft, Electronic Arts or anyone else. Client and game names belong to their respective owners.

## Features

- **Finds your games** from Steam, Epic Games, GOG, Ubisoft Connect, EA app and Xbox / Microsoft Store, on any drive. You can also add games by hand (path or URL, and arguments).
- **Covers** in vertical, horizontal or square format, with adjustable size. They come from the stores' own catalogs. To change one: search Steam, SteamGridDB (with your own free API key) or pick an image from your PC.
- **Controller and keyboard**: move with D-pad/stick or arrow keys, **A** or Enter launches, **X** or **Start** open the game menu (launch, change cover, hide), **Y** opens the main menu, **LB/RB** change tile size, **B** closes panels.
- **Minimal UI**: tiles with a client badge, a single ⋯ menu at the top right, follows the Game Bar light/dark theme.
- **Lightweight**: covers are released from memory when the Game Bar is closed, and the scanning helper exits on its own after a few idle seconds.

## Install

Requirements: Windows 10 (1809 or later) or Windows 11, with Xbox Game Bar enabled.

1. On the **Releases** page download `GameShelf_<version>_x64.msix` and `GameShelf.cer`.
2. Open `GameShelf.cer` → **Install certificate** → *Local machine* → *Place all certificates in the following store* → **Trusted People** (administrator rights required).
3. Open the `.msix` file and press **Install**.
4. `Win + G` → **Widget** icon → **GameShelf**. Click the pin to keep it on screen.

The package is signed with a certificate generated on every build, so each new version requires installing the new `.cer` again.

## Smart App Control

GameShelf is signed with a self-signed test certificate, so **Smart App Control** (Windows 11) blocks it ("Smart App Control blocked an app"). If you see this warning, turn it off in Windows Security → App & browser control → Smart App Control. On some Windows versions it cannot be turned back on without reinstalling: read the screen before confirming. The rest of Windows protection stays active.

## A game is missing?

Menu ⋯ → **Diagnostics…** shows how many games each client found, the folders scanned and whether keys reach the widget. **Copy** puts the text on the clipboard — attach it to a bug report.

- Steam, Epic, EA app and Ubisoft Connect are the most tested clients. GOG and Xbox / Microsoft Store are supported but less tested.
- If a game has no cover, use *Change cover…* from its menu or *Refresh library* from the main menu.

## Privacy

No account, no telemetry. GameShelf only reads files and registry keys of the game clients installed on your PC. For covers it contacts the public store services (Steam, Epic Games, GOG) and, if you enter your own key, SteamGridDB. The API key is stored only on your PC.

## Build from source

Requirements: **Visual Studio 2022** with the *UWP development* and *.NET desktop development* workloads, and Developer Mode enabled.

1. Open `GameShelf.sln`, configuration **Debug | x64**, set **Package** as the startup project.
2. Press F5. The widget registers itself as an installed app.

Alternatively `.github/workflows/build.yml` builds the package on GitHub Actions and publishes a Release `v1.0.<n>` with the `.msix` and the certificate on every build.

| Folder | Contents |
|---|---|
| `Widget/` | UWP app (C#/XAML): widget UI, covers, Xbox scanning |
| `Helper/` | Full-trust process (.NET Framework 4.8): scans Steam, Epic, GOG, Ubisoft, EA and launches games |
| `Package/` | Manifest (Game Bar widget, app service, helper) and package project |

The widget acts as an app-service server and the helper connects to it; a UWP app alone cannot read the registry or start arbitrary programs. To add a client, write a function in `Helper/Scanners.cs` returning a list of `Game` and add a line in `ScanAll`.

## License

[MIT](LICENSE)
