# GameShelf

[🇮🇹 Italiano](README.md) · 🇬🇧 English

**All your games in one place, inside the Xbox Game Bar.**

GameShelf is a small, free widget that shows the games installed on your PC, with their cover art, and lets you launch them with a click or a controller button. Press `Win + G`, pick a game and go: no need to open Steam, Epic and the other launchers one by one.

![GameShelf: horizontal covers (top) and vertical covers (bottom)](docs/screenshot.jpg)

It is designed mainly for couch gaming and handheld PCs (like the ROG Ally or Legion Go), but it works just as well with a mouse and keyboard. No account, no ads, nothing to pay for.

> Independent project, not affiliated with or endorsed by Microsoft, Valve, Epic Games, GOG, Ubisoft, Electronic Arts or anyone else. Names of programs and games belong to their respective owners.

## What it does

- **Finds your games by itself.** It recognises games from Steam, Epic Games, GOG, Ubisoft Connect, EA app and the Xbox / Microsoft Store, even on another drive. If something is missing, you can add it by hand.
- **Nice covers.** They are downloaded automatically. You can choose the shape (vertical, horizontal or square), make them bigger or smaller, and replace a game's cover with one found online or with your own image.
- **Use it your way:** mouse, keyboard, touch or controller.
- **Remembers your choices.** Icon size and window size are saved separately for each screen and resolution, which is handy if your handheld is sometimes plugged into a monitor or TV.
- **Lightweight.** When you close the Game Bar it frees its memory, and nothing keeps running in the background.
- **In English and Italian.** You can switch from the menu.

## How to use it

Open the Game Bar with `Win + G`, pick **GameShelf** from the widget list (and click the pin to keep it there). Then:

| | Mouse / touch | Keyboard | Controller |
|---|---|---|---|
| Move between games | hover | arrow keys | D-pad or stick |
| Launch a game | click | Enter | **A** |
| Game menu (change cover, hide) | right-click or long press | Menu key | **X** or **Start** |
| Main menu (☰ top left) | click ☰ | – | **Y** or **View** |
| Bigger or smaller icons | `Ctrl` + mouse wheel | – | from the ☰ menu → Size |
| Close the Game Bar | – | `Esc` | **B** |

From the main menu you can:
- **add a game** that isn't found (just the program's path or a web address);
- choose the **cover shape**, the **size**, and the **corner** where the launcher icon is shown (or hide it);
- turn individual launchers (Steam, Epic…) on or off, and show hidden games;
- choose the **language**;
- **back up and restore** manually added games in a plain text file, or clear the saved covers.

## Installation

You need Windows 10 (version 1809 or newer) or Windows 11, with the Xbox Game Bar turned on (Settings → Gaming → Xbox Game Bar).

GameShelf is not in the Microsoft Store yet, so installing takes one extra step compared to a normal program:

1. On this project's **Releases** page, download two files: `GameShelf_…_x64.msix` and `GameShelf.cer`.
2. Open `GameShelf.cer`, click **Install Certificate**, choose **Local Machine**, then **Place all certificates in the following store** and select **Trusted People**. This tells Windows the package is trustworthy (it asks for administrator permission).
3. Open the `.msix` file and click **Install**.
4. Open the Game Bar with `Win + G` and look for GameShelf in the widgets.

The certificate changes with every version: when you update GameShelf, repeat step 2 with the new `.cer`.

### If Windows blocks it

Because the package is not signed by a well-known publisher, Windows 11 may show a warning like *"Smart App Control blocked an app that may be unsafe"*. Sometimes **restarting the PC** is enough. If it keeps happening, you can turn Smart App Control off in *Windows Security → App & browser control → Smart App Control*. Be careful: on some Windows versions, once it is off it cannot be turned back on without reinstalling Windows. Read what the screen says before confirming.

## If a game is missing or something is wrong

- From the ☰ menu choose **Refresh library**.
- If a game has no cover, open its menu and choose **Change cover**.
- To see what is going on, open **Diagnostics → Open** from the ☰ menu: it shows how many games each launcher found. **Copy** puts the text on the clipboard and **Save** writes a file to the Desktop: either works for a bug report. If you do not want diagnostics, **Diagnostics → Disable** turns them off (nothing is collected any more).

Steam, Epic, EA app and Ubisoft Connect are the most tested. GOG and Xbox / Microsoft Store are supported but less tested.

## Privacy

GameShelf has no accounts and collects no data. To find your games it reads, read-only, the folders of the programs installed on your PC and small files that describe them; it sends nothing to anyone. To download covers it contacts the public store services (Steam, Epic Games, GOG) and, only if you enter your own free key, SteamGridDB. The key is stored only on your PC.

## For those who want to build it

You need **Visual Studio 2022** with the *UWP development* and *.NET desktop development* workloads, and Developer Mode turned on.

1. Open `GameShelf.sln`, configuration **Debug | x64**, set **Package** as the startup project.
2. Press F5.

Alternatively, the `.github/workflows/build.yml` workflow builds the package on GitHub Actions and publishes a Release with the `.msix` and the certificate on every build.

| Folder | Contents |
|---|---|
| `Widget/` | The widget (C#/XAML): interface, covers, language |
| `Helper/` | A small support program: finds Steam, Epic, GOG, Ubisoft, EA games and launches them |
| `Package/` | Package description for Windows and the Game Bar |

The widget alone cannot read the system registry or start programs, which is why it relies on the helper. To add a new launcher, write a function in `Helper/Scanners.cs` that returns the list of games and add a line in `ScanAll`.

## License

[MIT](LICENSE)
