# Changelog

🇮🇹 Italiano · [🇬🇧 English](#english)

## Novità della versione stabile

> Se qualcosa non va, apri una segnalazione e allega il testo di **Diagnostica** (menu ☰, in alto a sinistra).

### Novità
- **Nuovo menu laterale.** Il pulsante **☰** (ora in alto a sinistra) apre un pannello dentro la finestra del widget al posto del vecchio menu a tendina. Le voci sono raggruppate in **Libreria**, **Aspetto**, **Copertine** e **Strumenti**; i sottomenu (Sorgenti, Formato copertine, Icona del client, Effetti per tutti i giochi, Lingua, Dati e cache) sono pagine a scorrimento con la freccia indietro, e accanto a ogni voce si vede il valore attuale. Il pannello è alto quanto la finestra, ha testo più grande, va a tutta larghezza sulle finestre strette e non ha barra di scorrimento: scorre da solo quando selezioni gli ultimi elementi.
  - **Dimensione** è una pagina del menu: gli slider di icone e finestra funzionano con il resto del widget ancora visibile, così vedi subito l'effetto.
  - **Diagnostica**, **Profili schermo**, **Svuota cache** e **Riavvia Game Bar** non aprono più finestre a parte: compaiono nel menu stesso, con i pulsanti in basso.
  - **Controller e tastiera**: **Y** apre e chiude il menu, **B** (o Esc) torna indietro e dal menu principale lo chiude, croce direzionale e frecce spostano la selezione, **A** (o Invio) conferma, sinistra e destra cambiano il valore degli slider. La selezione la gestisce GameShelf (come per la libreria) e non dipende dal focus della Game Bar.
- **Riavvia Game Bar.** Nuova voce in fondo al menu, con conferma nel menu stesso. Serve dopo un cambio di scala di Windows (vedi «Da sapere»).
- **Effetto Flare rinnovato.** Nucleo luminoso che pulsa, raggi sottili e molto sfumati che respirano, una striscia corta e morbida, un alone appena percepibile e riflessi lungo la diagonale nell'ordine dei colori dello spettro. Si adatta alla copertina: misura la luminosità dell'angolo da cui parte la luce e, su zone scure, si attenua e si ammorbidisce; su zone chiare o dorate i raggi diventano più bianchi e più forti, così non spariscono.
- **Effetti sulle copertine.** Dieci effetti animati sopra la copertina, che partono solo sul gioco selezionato: *Riflesso*, *Zoom lento*, *Respiro*, *Nebbia*, *Brace*, *Flare*, *Particelle*, *Pioggia*, *Fulmini* e *Vento*. Non modificano l'immagine e non pesano sulla memoria. *Brace* è un vero fuoco sul fondo, semitrasparente, con alone rosso, fumo nero, puntini dorati e scintille. Funzionano sulle copertine verticali, orizzontali e quadrate.
  - Per singolo gioco: dal menu del gioco → **Effetto**.
  - Per tutti i giochi: dal menu ☰ → **Aspetto** → **Effetti per tutti i giochi** (anche per spegnerli tutti).
- **Animazioni sempre attive.** Dal menu ☰ puoi far animare GIF ed effetti su tutte le copertine invece che solo sulla selezionata (consuma di più: pensata per PC potenti).
- **Animazione GIF per singolo gioco.** Dal menu del gioco → **Animazione GIF** puoi scegliere una GIF (fino a 8 MB) da un file. È la copertina del gioco: fuori selezione mostra il primo fotogramma, e si anima quando il gioco è selezionato (o sempre, con *Animazioni sempre attive*).
- **Icona del programma come icona del client.** Nei giochi aggiunti a mano con un `.exe` puoi spuntare "Usa l'icona del programma come icona del client".
- **Icona del client dagli indirizzi.** Per i giochi aggiunti a mano con un indirizzo (`steam://`, `com.epicgames.launcher://`, `uplay://`, `eadesktop://`, `goggalaxy://`…) il widget riconosce il client e mostra la sua icona.
- **Profili schermo.** Per ogni schermo e risoluzione GameShelf ricorda la dimensione di icone e finestra; l'elenco si vede dal menu (Strumenti → **Profili schermo**), con segnato lo schermo in uso.

### Miglioramenti
- **Il pulsante del menu non si perde più.** Dopo un cambio di scala di Windows la cornice della Game Bar può restare più grande o più piccola del contenuto, e il vecchio pulsante in alto a destra poteva finire fuori vista. Il ☰ sta ora in alto a sinistra, l'unico angolo sempre visibile.
- **Diagnostica nel menu.** Testo aggiornato in tempo reale, con **Copia**, **Salva** e **Disattiva/Attiva** in basso. Da spenta non raccoglie né mostra nulla (di default è attiva e resta solo in memoria). **Salva** crea un file sul Desktop (anche se Windows lo ha spostato).
- **«Svuota cache»** al posto di «Svuota cache icone e copertine»: il testo di conferma spiega cosa viene eliminato.
- **Icona nella barra**: il bianco è più tenue (`B3B4B5`), come le icone di Windows.
- **Voci del menu** senza i puntini «…».

### Correzioni
- **Epic Games: alcuni giochi non partivano** (ad esempio Grand Theft Auto V Enhanced, che chiedeva di aprirlo dal launcher Rockstar). Ora i giochi Epic si avviano dal launcher; se mancano i dati completi, il nome dell'app viene letto dal manifest in `.egstore`. Dopo l'aggiornamento fai **Aggiorna libreria**. Il launcher Epic può mostrarsi un attimo all'avvio.
- **Effetti e GIF dopo aver riaperto la Game Bar**: ripartono correttamente. Le copertine senza immagine non mostrano più il nome in testo quando hanno una GIF.
- **Larghezza e altezza della finestra**: la Game Bar può limitare in silenzio le misure troppo grandi per lo schermo. Ora il widget controlla la misura realmente ottenuta e i cursori si fermano lì; **Diagnostica** mostra richiesta, risultato e risoluzione (solo numeri).
- **Profili schermo e Diagnostica**: il testo mostrava solo la prima riga; ora mostra l'elenco completo.
- **Cambio scala di Windows (100% → 125/150/200%)**: la finestra non viene più ridimensionata di continuo e il widget resta stabile, senza scatti. La cornice vecchia della Game Bar però non si può correggere dal widget (vedi «Da sapere»).

### Sotto il cofano
- Il codice della pagina principale (`MainPage`) è stato diviso in più file per argomento (copertine, diagnostica, giochi, opzioni, scansione, profili schermo e menu laterale). Nessun cambiamento di comportamento: serve a rendere il progetto più facile da mantenere.
- Aggiunte alla diagnostica poche righe di registro per capire meglio i cambi di scala e la visibilità del widget.

### Da sapere
- **Dopo un cambio di scala di Windows** la Game Bar può mantenere la vecchia cornice della finestra mentre il contenuto è già della misura giusta. È un limite della Game Bar, non risolvibile dal widget: usa **Riavvia Game Bar** dal menu (la Game Bar si chiude; riaprila con Win+G o con il tasto Xbox del controller).
- **Il tasto Select/View del controller non apre il menu**: la Game Bar lo tiene per sé e sposta il focus sugli altri widget. Usa **Y** o clicca il ☰.
- **Aggiungi/Modifica gioco, chiave SteamGridDB e scelta della copertina** restano finestre a parte. Anche i selettori di file (Salva diagnostica, Esporta e Importa lista giochi, scelta della GIF) sono finestre di Windows.
- Gli effetti e le GIF non sono ancora stati provati su schermi diversi: se la velocità o l'intensità non ti convincono, dillo nella segnalazione.
- Le copertine animate di SteamGridDB non sono supportate (non sono GIF): le GIF si scelgono solo da file.

---

## English

## What's new in the stable release

> If something is wrong, open an issue and attach the text from **Diagnostics** (☰ menu, top left).

### New
- **New side menu.** The **☰** button (now at the top left) opens a panel inside the widget window instead of the old dropdown menu. Entries are grouped into **Library**, **Appearance**, **Covers** and **Tools**; sub-menus (Sources, Cover format, Client icon, Effects for all games, Language, Data and cache) are sliding pages with a back arrow, and each entry shows its current value. The panel is as tall as the window, uses larger text, goes full width on narrow windows and has no scrollbar: it scrolls by itself when you select the last entries.
  - **Size** is a page of the menu: the icon and window sliders work with the rest of the widget still visible, so you see the effect at once.
  - **Diagnostics**, **Display profiles**, **Clear cache** and **Restart Game Bar** no longer open separate windows: they appear inside the menu, with the buttons at the bottom.
  - **Controller and keyboard**: **Y** opens and closes the menu, **B** (or Esc) goes back and closes it from the main page, the D-pad and arrow keys move the selection, **A** (or Enter) confirms, left and right change slider values. GameShelf handles the selection itself (like the library) and doesn't depend on Game Bar focus.
- **Restart Game Bar.** New entry at the bottom of the menu, confirmed inside the menu. Needed after a Windows scale change (see "Good to know").
- **Flare effect redesigned.** A bright pulsing core, thin soft rays that breathe, a short soft streak, a barely visible halo and reflections along the diagonal in spectral colour order. It adapts to the cover: it measures the brightness of the corner the light comes from and, on dark areas, softens and fades; on bright or golden areas the rays turn whiter and stronger so they don't disappear.
- **Cover effects.** Ten animated effects drawn over the cover that only play on the selected game: *Shine*, *Slow zoom*, *Breathing*, *Fog*, *Embers*, *Flare*, *Particles*, *Rain*, *Lightning* and *Wind*. They don't alter the image and don't use extra memory. *Embers* is a real, semi-transparent fire along the bottom with a red glow, black smoke, golden specks and crackling sparks. They work on portrait, landscape and square covers.
  - Per game: game menu → **Effect**.
  - For all games: ☰ menu → **Appearance** → **Effects for all games** (also to turn them all off).
- **Always-on animations.** From the ☰ menu you can make GIFs and effects run on every cover instead of only the selected one (uses more power: meant for powerful PCs).
- **Animated GIF per game.** From the game menu → **Animated GIF** you can pick a GIF (up to 8 MB) from a file. It is the game's cover: when not selected it shows the first frame, and it animates while the game is selected (or always, with *Always-on animations*).
- **Program icon as client icon.** For manually added games with an `.exe`, you can tick "Use the program's icon as the client icon".
- **Client icon from addresses.** For manually added games with an address (`steam://`, `com.epicgames.launcher://`, `uplay://`, `eadesktop://`, `goggalaxy://`…) the widget recognises the client and shows its icon.
- **Display profiles.** For each screen and resolution GameShelf remembers the icon and window size; the list is in the menu (Tools → **Display profiles**), with the screen in use marked.

### Improvements
- **The menu button no longer gets lost.** After a Windows scale change the Game Bar frame can stay larger or smaller than the content, and the old top-right button could end up out of view. The ☰ is now at the top left, the only corner that is always visible.
- **Diagnostics in the menu.** Live text with **Copy**, **Save** and **Disable/Enable** at the bottom. When disabled it collects and shows nothing (on by default, kept in memory only). **Save** writes a file to the Desktop (even if Windows moved it).
- **"Clear cache"** replaces "Clear icon and cover cache": the confirmation text explains what is deleted.
- **Tray icon**: the white is softer (`B3B4B5`), like Windows icons.
- **Menu entries** no longer have the «…» dots.

### Fixes
- **Epic Games: some games wouldn't launch** (for example Grand Theft Auto V Enhanced, which asked to be opened from the Rockstar launcher). Epic games now launch through the launcher; when the full data is missing, the app name is read from the manifest in `.egstore`. After updating, run **Refresh library**. The Epic launcher may flash on screen briefly when a game starts.
- **Effects and GIFs after reopening the Game Bar** now restart correctly. Covers without an image no longer show the text name when they have a GIF.
- **Window width and height**: the Game Bar can silently limit sizes that are too large for the screen. The sliders now stop at the size it actually gives, and **Diagnostics** shows the request, the result and the resolution (numbers only).
- **Display profiles and Diagnostics**: the text showed only the first line; it now shows the whole list.
- **Windows scale change (100% → 125/150/200%)**: the window is no longer resized over and over and the widget stays stable, without jumps. The Game Bar's stale frame can't be fixed from the widget, though (see "Good to know").

### Under the hood
- The main page code (`MainPage`) was split into several files by topic (covers, diagnostics, games, options, scanning, display profiles and the side menu). No behaviour change: it makes the project easier to maintain.
- A few log lines were added to Diagnostics to better understand scale changes and widget visibility.

### Good to know
- **After a Windows scale change** the Game Bar can keep the old window frame while the content is already the right size. This is a Game Bar limitation that the widget can't fix: use **Restart Game Bar** from the menu (the Game Bar closes; reopen it with Win+G or the controller's Xbox button).
- **The controller's Select/View button doesn't open the menu**: the Game Bar keeps it for itself and moves focus to the other widgets. Use **Y** or click ☰.
- **Add/Edit game, the SteamGridDB key and the cover picker** are still separate windows. File pickers (Save diagnostics, Export and Import game list, GIF choice) are Windows dialogs.
- Effects and GIFs haven't been tried on different screens yet: if the speed or intensity feels off, mention it in your report.
- Animated covers from SteamGridDB are not supported (they aren't GIFs): GIFs are chosen from a file only.
