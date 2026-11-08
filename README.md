# GameShelf

Widget nativo per la Xbox Game Bar con tutti i giochi installati. Gratuito, senza opzioni a pagamento.

- **Sorgenti**: Steam, Epic Games, GOG, Xbox / Microsoft Store, più giochi aggiunti a mano (exe + argomenti + cartella di lavoro).
- **Interfaccia**: solo tile e un piccolo menu (⋯) in alto a destra con Aggiungi gioco, Aggiorna libreria, Formato copertine, Dimensione, Sorgenti, Giochi nascosti, Copertine online.
- **Copertine**: formato verticale, orizzontale o quadrato; dimensione regolabile. Steam usa le sue; per tutto il resto, o per cambiarle, c'è SteamGridDB (serve la tua chiave API gratuita: menu → *Copertine online*).
- **Controller**: ogni tile è selezionabile con D-pad/stick, **A** avvia, **X** apre il menu del gioco (Cambia copertina, Nascondi…), **Menu/Y** apre il menu principale, **LB/RB** riducono/ingrandiscono i tile.
- **Mouse/tastiera/touch**: clic per avviare, clic destro o pressione lunga per il menu del gioco, Ctrl + rotellina per la dimensione.
- **Game Bar**: vero widget (Win+G → Widget → GameShelf), si può fissare, ridimensionare e segue il tema chiaro/scuro.

## Struttura

| Cartella | Cosa fa |
|---|---|
| `Widget/` | App UWP (C#/XAML): l'interfaccia del widget e la scansione dei giochi Xbox |
| `Helper/` | Processo full-trust (.NET Framework 4.8): legge Steam/Epic/GOG e avvia exe/URI |
| `Package/` | Manifest (widget Game Bar, app service, full-trust) e progetto di pacchetto |

Il widget fa da server di un app service; l'helper si collega e riceve i comandi `scan`, `launch`, `icon`.
Serve perché una app UWP da sola non può leggere il registro né lanciare exe arbitrari.

## Compilare e installare

Requisiti: Windows 10 1809+ / 11, **Visual Studio 2022** con i carichi di lavoro *Sviluppo di app UWP* e *Sviluppo desktop .NET* (include Windows SDK 19041).

1. Attiva la **Modalità sviluppatore** (Impostazioni → Privacy e sicurezza → Per sviluppatori).
2. Apri `GameShelf.sln`, configurazione **Debug | x64**, imposta **Package** come progetto di avvio.
3. Premi F5 (o tasto destro su *Package* → Distribuisci). Il widget si registra come app installata.
4. `Win+G` → icona Widget → **GameShelf** → clic sulla puntina per fissarlo.

Per un pacchetto da tenere installato: tasto destro su *Package* → Pubblica → Crea pacchetti app, con un certificato di test (sideload).

## Se qualcosa non compila

Il codice non è stato compilato in fase di scrittura (niente Visual Studio qui), quindi i punti più probabili sono:

- **NuGet `Microsoft.Gaming.XboxGameBar`**: nel `Widget.csproj` è `5.*`; se il restore fallisce scegli una versione dal gestore NuGet.
- **Progetto di pacchetto**: se `Package.wapproj` dà errori, crea in VS un nuovo *Windows Application Packaging Project*, aggiungi come riferimenti `Widget` (punto di ingresso) e `Helper`, e sostituisci il suo `Package.appxmanifest` con quello in `Package/`.
- **Elementi del manifest Game Bar** (`GameBarWidget`): se l'installazione segnala un elemento sconosciuto, rimuovilo; i soli indispensabili sono `Type="Standard"` e `Window/Size`.

## Note

- Xbox: i giochi sono riconosciuti se installati in `XboxGames` o se dipendono da Gaming Services. Se compare qualcosa che non è un gioco, nascondilo dal menu contestuale.
- Steam: copertine dalla CDN di Steam (serve internet); Epic/GOG/manuali usano l'icona dell'exe.
- Per aggiungere un launcher: nuova funzione in `Helper/Scanners.cs` che restituisce una lista di `Game`, e una riga in `ScanAll`.

## Build su GitHub Actions

`.github/workflows/build.yml` compila il pacchetto su un runner Windows e lo pubblica come artifact.
Dopo il run: scarica `GameShelf-msix`, installa `GameShelf.cer` (Certificati attendibili → Persone attendibili, computer locale), poi apri il `.msix`.


## Novità

- **Dimensione tile con slider** (menu ⋯ → Dimensione…, oppure Ctrl+rotella); la finestra della Game Bar si adatta da sola.
- **Controller**: stick/D-pad per muoversi (bordo bianco sul tile selezionato), A per avviare, X per il menu del gioco, B per chiudere i menu.
- **Copertine**: Steam CDN in automatico → "Cambia copertina…" con ricerca manuale su Steam, SteamGridDB (chiave API con pulsante *Incolla dagli appunti*) oppure **Da file…** (immagine presente sul PC).
- **Badge del client** sul tile (S Steam, E Epic, G GOG, U Ubisoft, EA, X Xbox). Ubisoft ed EA sono rilevati in modo best-effort.
- **Risorse**: a Game Bar chiusa le copertine vengono liberate dalla RAM; l'helper si chiude da solo dopo ~20 s di inattività.
- **Release automatiche**: ogni build su GitHub pubblica una Release `v1.0.<n>` con `GameShelf_1.0.<n>.0_x64.msix` e `GameShelf.cer`; la versione cresce a ogni build.

### Certificato di firma
Ogni build crea un certificato di prova e firma il pacchetto con quello. Per installare: apri `GameShelf.cer` della Release (Installa certificato → Computer locale → Persone attendibili), poi il `.msix`. Con questo metodo il certificato cambia a ogni build, quindi a ogni aggiornamento va reinstallato anche il `.cer`. `*.pfx` e `*.cer` non vanno mai nel repository.

### Diagnostica
Menu ⋯ → *Diagnostica…* mostra quanti giochi ha trovato ogni client (e gli errori), con il pulsante *Copia*: utile se manca qualche gioco.

### Controller e tastiera
La selezione dei giochi è gestita da GameShelf stesso: frecce/D-pad/stick spostano il bordo bianco, **A/Invio** avvia, **X** apre il menu del gioco, **Y/Menu** il menu principale, **LB/RB** cambiano la dimensione delle icone, **B/Esc** chiudono il pannello dimensioni. In *Diagnostica…* trovi quanti tasti sono arrivati al widget. Perché la Game Bar passi controller e tastiera al widget, il manifest deve registrare il componente `Microsoft.Gaming.XboxGameBar` (proxy e server in-process): è già incluso, e la build controlla che la DLL sia nel pacchetto.

### Icona nella Game Bar
La Game Bar legge le icone dei widget da `Package/GameBar/Icons` (`icon.targetsize-N.png` per il tema scuro, `icon.light.targetsize-N.png` per il chiaro; 16, 20, 24, 32, 44, 256 px). Dopo l'aggiornamento potrebbe servire riavviare la Game Bar.
