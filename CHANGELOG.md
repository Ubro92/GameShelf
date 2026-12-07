# Changelog

🇮🇹 Italiano · [🇬🇧 English](#english)

## Novità della versione stabile

> Se qualcosa non va, apri una segnalazione e allega il testo di **Diagnostica** (menu ⋯).

### Novità
- **Effetti sulle copertine.** Dieci effetti animati sopra la copertina, che partono solo sul gioco selezionato: *Riflesso*, *Zoom lento*, *Respiro*, *Nebbia*, *Brace*, *Flare*, *Particelle*, *Pioggia*, *Fulmini* e *Vento*. Non modificano l'immagine e non pesano sulla memoria. *Brace* è un vero fuoco sul fondo, semitrasparente, con alone rosso, fumo nero, puntini dorati e scintille; *Flare* è un riflesso di sole morbido dall'angolo in alto a sinistra. Funzionano sulle copertine verticali, orizzontali e quadrate.
  - Per singolo gioco: dal menu del gioco → **Effetto**.
  - Per tutti i giochi: dal menu ⋯ → **Effetti per tutti i giochi** (anche per spegnerli tutti).
- **Animazioni sempre attive.** Dal menu ⋯ puoi far animare GIF ed effetti su tutte le copertine invece che solo sulla selezionata (consuma di più: pensata per PC potenti).
- **Animazione GIF per singolo gioco.** Dal menu del gioco → **Animazione GIF** puoi scegliere una GIF (fino a 8 MB) da un file. È la copertina del gioco: fuori selezione mostra il primo fotogramma, e si anima quando il gioco è selezionato (o sempre, con *Animazioni sempre attive*).
- **Icona del programma come icona del client.** Nei giochi aggiunti a mano con un `.exe` puoi spuntare "Usa l'icona del programma come icona del client".
- **Icona del client dagli indirizzi.** Per i giochi aggiunti a mano con un indirizzo (`steam://`, `com.epicgames.launcher://`, `uplay://`, `eadesktop://`, `goggalaxy://`…) il widget riconosce il client e mostra la sua icona.

### Correzioni
- **Epic Games: alcuni giochi non partivano** (ad esempio Grand Theft Auto V Enhanced, che chiedeva di aprirlo dal launcher Rockstar). Ora i giochi Epic si avviano dal launcher; se mancano i dati completi, il nome dell'app viene letto dal manifest in `.egstore`. Dopo l'aggiornamento fai **Aggiorna libreria**. Il launcher Epic può mostrarsi un attimo all'avvio.
- **Effetti e GIF dopo aver riaperto la Game Bar**: ripartono correttamente. Le copertine senza immagine non mostrano più il nome in testo quando hanno una GIF.
- **Icona nella barra**: il bianco è più tenue (`B3B4B5`), come le icone di Windows.
- **Larghezza e altezza della finestra**: la Game Bar può limitare in silenzio le misure troppo grandi per lo schermo. Ora il widget controlla la misura realmente ottenuta e i cursori si fermano lì; **Diagnostica** mostra richiesta, risultato e risoluzione (solo numeri).
- **Diagnostica**: nel menu ⋯ diventa un sottomenu con **Apri** e **Disattiva/Attiva**. Da spenta non raccoglie né mostra nulla e **Apri** è disattivato (di default è attiva e resta solo in memoria). Oltre a **Copia** c'è **Salva**, che crea un file sul Desktop (anche se Windows lo ha spostato).
- **Profili schermo e Diagnostica**: la finestra mostrava solo la prima riga del testo; ora mostra l'elenco completo.
- **Profili schermo**: nuova voce del menu ⋯ con le dimensioni di icone e finestra salvate per ogni schermo. Nel menu sono spariti i puntini «…» dalle voci.

### Da sapere
- Gli effetti e le GIF non sono ancora stati provati su schermi diversi: se la velocità o l'intensità non ti convincono, dillo nella segnalazione.
- Le copertine animate di SteamGridDB non sono supportate (non sono GIF): le GIF si scelgono solo da file.

---

## English

## What's new in the stable release

> If something is wrong, open an issue and attach the text from **Diagnostics** (⋯ menu).

### New
- **Cover effects.** Ten animated effects drawn over the cover that only play on the selected game: *Shine*, *Slow zoom*, *Breathing*, *Fog*, *Embers*, *Flare*, *Particles*, *Rain*, *Lightning* and *Wind*. *Embers* is a real, semi-transparent fire along the bottom with a red glow, black smoke, golden specks and crackling sparks; *Flare* is a soft sunlight glare from the top-left corner. They work on portrait, landscape and square covers. They don't alter the image and don't use extra memory.
  - Per game: game menu → **Effect**.
  - For all games: ⋯ menu → **Effects for all games** (also to turn them all off).
- **Always-on animations.** From the ⋯ menu you can make GIFs and effects run on every cover instead of only the selected one (uses more power: meant for powerful PCs).
- **Animated GIF per game.** From the game menu → **Animated GIF** you can pick a GIF (up to 8 MB) from a file. It animates only while the game is selected; the others stay still.
- **Program icon as client icon.** For manually added games with an `.exe`, you can tick "Use the program's icon as the client icon".
- **Client icon from addresses.** For manually added games with an address (`steam://`, `com.epicgames.launcher://`, `uplay://`, `eadesktop://`, `goggalaxy://`…) the widget recognises the client and shows its icon.

### Fixes
- **Epic Games: some games wouldn't launch** (for example Grand Theft Auto V Enhanced, which asked to be opened from the Rockstar launcher). Epic games now launch through the launcher; when the full data is missing, the app name is read from the manifest in `.egstore`. After updating, run **Refresh library**. The Epic launcher may flash on screen briefly when a game starts.
- **Effects and GIFs after reopening the Game Bar** now restart correctly. Covers without an image no longer show the text name when they have a GIF.
- **Tray icon**: the white is softer (`B3B4B5`), like Windows icons.
- **Window width and height**: the Game Bar can silently limit sizes that are too large for the screen. The sliders now stop at the size it actually gives, and **Diagnostics** shows the request, the result and the resolution (numbers only).
- **Diagnostics**: in the ⋯ menu it is now a submenu with **Open** and **Disable/Enable**. When disabled it collects and shows nothing and **Open** is greyed out (on by default, kept in memory only). Besides **Copy** there is now **Save**, which writes a file to the Desktop (even if Windows moved it).
- **Display profiles and Diagnostics**: the window showed only the first line of the text; it now shows the whole list.
- **Display profiles**: new ⋯ menu entry showing the icon and window sizes saved for each screen. The «…» dots are gone from the menu entries.

### Good to know
- Effects and GIFs haven't been tried on different screens yet: if the speed or intensity feels off, mention it in your report.
- Animated covers from SteamGridDB are not supported (they aren't GIFs): GIFs are chosen from a file only.
