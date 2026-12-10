# GameShelf

🇮🇹 Italiano · [🇬🇧 English](README.en.md)

**Tutti i tuoi giochi in un solo posto, dentro la Xbox Game Bar.**

GameShelf è un piccolo widget gratuito che mostra i giochi installati sul tuo PC, con le loro copertine, e te li fa avviare con un clic o con un tasto del controller. Premi `Win + G`, scegli il gioco e parti: non serve aprire Steam, Epic o gli altri programmi uno alla volta.

![GameShelf: copertine orizzontali (sopra) e verticali (sotto)](docs/screenshot.jpg)

È pensato soprattutto per chi gioca sul divano o con un PC portatile (come ROG Ally o Legion Go), ma funziona benissimo anche con mouse e tastiera. Non ha account, pubblicità né funzioni a pagamento.

> Progetto indipendente, non affiliato né approvato da Microsoft, Valve, Epic Games, GOG, Ubisoft, Electronic Arts o altri. I nomi dei programmi e dei giochi appartengono ai rispettivi proprietari.

## Cosa può fare

- **Trova i giochi da solo.** Riconosce quelli di Steam, Epic Games, GOG, Ubisoft Connect, EA app e Xbox / Microsoft Store, anche se sono installati su un altro disco. Se manca qualcosa puoi aggiungerlo a mano.
- **Copertine belle.** Le scarica da solo. Puoi scegliere il formato (verticale, orizzontale o quadrato), ingrandirle o rimpicciolirle, e cambiare quella di un gioco con un'altra trovata online o con un'immagine tua.
- **Si usa come vuoi:** mouse, tastiera, touch o controller.
- **Ricorda le tue scelte.** Dimensione delle icone e della finestra vengono salvate separatamente per ogni schermo e risoluzione: utile se il tuo portatile a volte lo colleghi a un monitor o a una TV.
- **Leggero.** Quando chiudi la Game Bar libera la memoria, e non resta niente in esecuzione in background.
- **In italiano e in inglese.** Si cambia dal menu.

## Come si usa

Apri la Game Bar con `Win + G`, scegli **GameShelf** nell'elenco dei widget (e clicca la puntina per tenerlo sempre lì). Poi:

| | Mouse / touch | Tastiera | Controller |
|---|---|---|---|
| Spostarsi tra i giochi | passa sopra | frecce | D-pad o levetta |
| Avviare un gioco | clic | Invio | **A** |
| Menu del gioco (cambia copertina, nascondi) | clic destro o pressione lunga | tasto Menu | **X** o **Start** |
| Menu principale (☰ in alto a sinistra) | clic su ☰ | – | **Y** o **Select** |
| Icone più grandi o più piccole | `Ctrl` + rotellina | – | dal menu ☰ → Dimensione |
| Chiudere la Game Bar | – | `Esc` | **B** |

Dal menu principale puoi:
- **aggiungere un gioco** che non viene trovato (basta il percorso del programma o un indirizzo web);
- scegliere il **formato delle copertine**, la **dimensione** e l'**angolo** in cui mostrare l'icona del client (o nasconderla);
- attivare o disattivare i singoli client (Steam, Epic…) e mostrare i giochi nascosti;
- scegliere la **lingua**;
- **salvare e ripristinare** i giochi aggiunti a mano in un semplice file di testo, o svuotare le copertine salvate.

## Installazione

Serve Windows 10 (versione 1809 o più recente) o Windows 11, con la Xbox Game Bar attiva (Impostazioni → Giochi → Xbox Game Bar).

GameShelf non è ancora nel Microsoft Store, quindi l'installazione richiede un passaggio in più rispetto a un normale programma:

1. Nella pagina **Releases** di questo progetto scarica due file: `GameShelf_…_x64.msix` e `GameShelf.cer`.
2. Apri `GameShelf.cer`, premi **Installa certificato**, scegli **Computer locale**, poi **Colloca tutti i certificati nel seguente archivio** e seleziona **Persone attendibili**. Serve a dire a Windows che il pacchetto è affidabile (chiede i permessi di amministratore).
3. Apri il file `.msix` e premi **Installa**.
4. Apri la Game Bar con `Win + G` e cerca GameShelf tra i widget.

Il certificato cambia a ogni versione: quando aggiorni GameShelf, ripeti anche il punto 2 con il nuovo `.cer`.

### Se Windows lo blocca

Poiché il pacchetto non è firmato da un editore conosciuto, Windows 11 può mostrare un avviso come *"Controllo intelligente delle app ha bloccato un'app che potrebbe non essere sicura"*. A volte basta **riavviare il PC**. Se il blocco resta, puoi disattivare Smart App Control in *Sicurezza di Windows → Controllo app e browser → Smart App Control*. Attenzione: su alcune versioni di Windows, una volta spento non si può riaccendere senza reinstallare. Leggi bene cosa dice la schermata prima di confermare.

## Se manca un gioco o qualcosa non va

- Dal menu ☰ scegli **Aggiorna libreria**.
- Se un gioco non ha la copertina, aprine il menu e scegli **Cambia copertina**.
- Per capire cosa succede, apri **Diagnostica → Apri** dal menu ☰: mostra quanti giochi ha trovato ogni programma. **Copia** mette il testo negli appunti e **Salva** crea un file sul Desktop: vanno bene entrambi per una segnalazione. Se non vuoi la diagnostica, **Diagnostica → Disattiva** la spegne (non raccoglie più nulla).

Steam, Epic, EA app e Ubisoft Connect sono i più provati. GOG e Xbox / Microsoft Store sono supportati ma meno testati.

## Privacy

GameShelf non ha account né raccoglie dati. Per trovare i giochi legge, solo in lettura, le cartelle dei programmi installati sul tuo PC e piccoli file che li descrivono; non invia niente a nessuno. Per scaricare le copertine contatta i servizi pubblici degli store (Steam, Epic Games, GOG) e, solo se inserisci la tua chiave gratuita, SteamGridDB. La chiave resta salvata solo sul tuo PC.

## Per chi vuole compilarlo

Servono **Visual Studio 2022** con i carichi di lavoro *Sviluppo di app UWP* e *Sviluppo desktop .NET*, e la Modalità sviluppatore attiva.

1. Apri `GameShelf.sln`, configurazione **Debug | x64**, imposta **Package** come progetto di avvio.
2. Premi F5.

In alternativa, il workflow `.github/workflows/build.yml` compila il pacchetto su GitHub Actions e pubblica a ogni build una Release con il `.msix` e il certificato.

| Cartella | Contenuto |
|---|---|
| `Widget/` | Il widget (C#/XAML): interfaccia, copertine, lingua |
| `Helper/` | Piccolo programma di supporto: cerca i giochi di Steam, Epic, GOG, Ubisoft, EA e li avvia |
| `Package/` | Descrizione del pacchetto per Windows e per la Game Bar |

Il widget da solo non può leggere il registro di sistema né avviare programmi: per questo si appoggia all'helper. Per aggiungere un nuovo client basta una funzione in `Helper/Scanners.cs` che restituisca la lista dei giochi e una riga in `ScanAll`.

## Licenza

[MIT](LICENSE)
