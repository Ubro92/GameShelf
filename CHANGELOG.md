# Changelog

🇮🇹 Italiano · [🇬🇧 English](#english)

## Beta

> Versione di prova: le novità qui sotto non sono ancora state provate a fondo. Se qualcosa non va, apri una segnalazione e allega il testo di **Diagnostica…** (menu ⋯).

### Novità
- **Effetti sulle copertine.** Nove effetti animati sopra la copertina, che partono solo sul gioco selezionato: *Riflesso*, *Zoom lento*, *Respiro*, *Nebbia*, *Brace*, *Particelle*, *Pioggia*, *Fulmini* e *Vento*. Non modificano l'immagine e non pesano sulla memoria. Brace (ora braci incandescenti sparse), nebbia, pioggia e fulmini sono stati rifatti dopo le prime prove.
  - Per singolo gioco: dal menu del gioco → **Effetto**.
  - Per tutti i giochi: dal menu ⋯ → **Effetti per tutti i giochi** (anche per spegnerli tutti).
- **Animazioni sempre attive.** Dal menu ⋯ puoi far animare GIF ed effetti su tutte le copertine invece che solo sulla selezionata (consuma di più: pensata per PC potenti).
- **Animazione GIF per singolo gioco.** Dal menu del gioco → **Animazione GIF…** puoi scegliere una GIF (fino a 8 MB) da un file. È la copertina del gioco: fuori selezione mostra il primo fotogramma, e si anima quando il gioco è selezionato (o sempre, con *Animazioni sempre attive*).
- **Icona del programma come icona del client.** Nei giochi aggiunti a mano con un `.exe` puoi spuntare "Usa l'icona del programma come icona del client".
- **Icona del client dagli indirizzi.** Per i giochi aggiunti a mano con un indirizzo (`steam://`, `com.epicgames.launcher://`, `uplay://`, `eadesktop://`, `goggalaxy://`…) il widget riconosce il client e mostra la sua icona.

### Correzioni
- **Epic Games: alcuni giochi non partivano** (ad esempio Grand Theft Auto V Enhanced, che chiedeva di aprirlo dal launcher Rockstar). Ora i giochi Epic si avviano dal launcher; se mancano i dati completi, il nome dell'app viene letto dal manifest in `.egstore`. Dopo l'aggiornamento fai **Aggiorna libreria**. Il launcher Epic può mostrarsi un attimo all'avvio.

### Da sapere
- Gli effetti e le GIF non sono ancora stati provati su schermi diversi: se la velocità o l'intensità non ti convincono, dillo nella segnalazione.
- Le copertine animate di SteamGridDB non sono supportate (non sono GIF): le GIF si scelgono solo da file.

---

## English

## Beta

> Test version: the changes below have not been thoroughly tested yet. If something is wrong, open an issue and attach the text from **Diagnostics…** (⋯ menu).

### New
- **Cover effects.** Nine animated effects drawn over the cover that only play on the selected game: *Shine*, *Slow zoom*, *Breathing*, *Fog*, *Embers*, *Particles*, *Rain*, *Lightning* and *Wind*. They don't alter the image and don't use extra memory.
  - Per game: game menu → **Effect**.
  - For all games: ⋯ menu → **Effects for all games** (also to turn them all off).
- **Always-on animations.** From the ⋯ menu you can make GIFs and effects run on every cover instead of only the selected one (uses more power: meant for powerful PCs).
- **Animated GIF per game.** From the game menu → **Animated GIF…** you can pick a GIF (up to 8 MB) from a file. It animates only while the game is selected; the others stay still.
- **Program icon as client icon.** For manually added games with an `.exe`, you can tick "Use the program's icon as the client icon".
- **Client icon from addresses.** For manually added games with an address (`steam://`, `com.epicgames.launcher://`, `uplay://`, `eadesktop://`, `goggalaxy://`…) the widget recognises the client and shows its icon.

### Fixes
- **Epic Games: some games wouldn't launch** (for example Grand Theft Auto V Enhanced, which asked to be opened from the Rockstar launcher). Epic games now launch through the launcher; when the full data is missing, the app name is read from the manifest in `.egstore`. After updating, run **Refresh library**. The Epic launcher may flash on screen briefly when a game starts.

### Good to know
- Effects and GIFs haven't been tried on different screens yet: if the speed or intensity feels off, mention it in your report.
- Animated covers from SteamGridDB are not supported (they aren't GIFs): GIFs are chosen from a file only.
