# GameShelf

🇮🇹 Italiano · [🇬🇧 English](README.en.md)

Un widget per la **Xbox Game Bar** con tutti i giochi installati sul PC, in un'unica libreria pulita. Gratuito, senza account e senza opzioni a pagamento.

Premi `Win + G`, apri GameShelf, scegli un gioco e avvialo, con mouse, tastiera, touch o controller.

> Progetto indipendente, non affiliato né approvato da Microsoft, Valve, Epic Games, GOG, Ubisoft, Electronic Arts o altri. I nomi dei client e dei giochi appartengono ai rispettivi proprietari.

## Cosa fa

- **Trova i giochi** di Steam, Epic Games, GOG, Ubisoft Connect, EA app e Xbox / Microsoft Store, su qualsiasi disco. Puoi aggiungere a mano altri giochi (percorso o URL e argomenti).
- **Copertine** verticali, orizzontali o quadrate, con dimensione regolabile. Le scarica dai cataloghi dei rispettivi negozi. Per cambiarle: ricerca su Steam, SteamGridDB (con la tua chiave API gratuita) o un'immagine dal PC.
- **Controller e tastiera**: ci si muove con D-pad/stick o frecce, **A** o Invio avviano, **X** o **Start** aprono il menu del gioco (avvia, cambia copertina, nascondi), **Y** apre il menu principale, **LB/RB** cambiano la dimensione delle tessere, **B** chiude i pannelli.
- **Interfaccia minimale**: tessere con il badge del client, un solo menu (⋯) in alto a destra, tema chiaro/scuro della Game Bar.
- **Leggero**: quando la Game Bar è chiusa libera dalla memoria le copertine, e il servizio di scansione si chiude da solo dopo pochi secondi di inattività.

## Installazione

Requisiti: Windows 10 (1809 o successivo) o Windows 11, con la Xbox Game Bar attiva.

1. Nella pagina **Releases** scarica `GameShelf_<versione>_x64.msix` e `GameShelf.cer`.
2. Apri `GameShelf.cer` → **Installa certificato** → *Computer locale* → *Colloca tutti i certificati nel seguente archivio* → **Persone attendibili**. (Richiede i permessi di amministratore.)
3. Apri il file `.msix` e premi **Installa**.
4. `Win + G` → icona **Widget** → **GameShelf**. Clicca la puntina per fissarlo.

Il pacchetto è firmato con un certificato creato a ogni build, quindi per ogni nuova versione va reinstallato anche il `.cer`.

## Smart App Control

GameShelf è firmato con un certificato di test autofirmato, quindi **Smart App Control** (Windows 11) lo blocca ("Controllo intelligente delle app ha bloccato un'app"). Se compare questo avviso devi disattivarlo in Sicurezza di Windows → Controllo app e browser → Smart App Control. Su alcune versioni di Windows non si può riattivare senza reinstallare: controlla cosa dice la schermata prima di confermare. Gli altri sistemi di protezione di Windows restano attivi.

## Se manca un gioco

Menu ⋯ → **Diagnostica…** mostra quanti giochi ha trovato ogni client, le cartelle esaminate e se i tasti arrivano al widget. Il pulsante **Copia** mette il testo negli appunti: utile da allegare a una segnalazione.

Note:
- Steam, Epic, EA app e Ubisoft Connect sono i client più provati. GOG e Xbox / Microsoft Store sono supportati ma meno testati.
- Se un gioco compare senza copertina, usa *Cambia copertina…* dal suo menu o *Aggiorna libreria* dal menu principale.

## Privacy

GameShelf non ha account né telemetria. Legge solo i file e le chiavi di registro dei client installati sul tuo PC. Per le copertine contatta i servizi pubblici dei negozi (Steam, Epic Games, GOG) e, se inserisci una tua chiave, SteamGridDB. La chiave API resta salvata solo sul tuo PC.

## Compilare dal sorgente

Requisiti: **Visual Studio 2022** con i carichi di lavoro *Sviluppo di app UWP* e *Sviluppo desktop .NET*, e la Modalità sviluppatore attiva.

1. Apri `GameShelf.sln`, configurazione **Debug | x64**, imposta **Package** come progetto di avvio.
2. Premi F5. Il widget si registra come app installata.

In alternativa il workflow `.github/workflows/build.yml` compila il pacchetto su GitHub Actions e pubblica a ogni build una Release `v1.0.<n>` con il `.msix` e il certificato.

| Cartella | Contenuto |
|---|---|
| `Widget/` | App UWP (C#/XAML): interfaccia del widget, copertine, scansione Xbox |
| `Helper/` | Processo full-trust (.NET Framework 4.8): scansione di Steam, Epic, GOG, Ubisoft, EA e avvio dei giochi |
| `Package/` | Manifest (widget Game Bar, app service, helper) e progetto di pacchetto |

Il widget fa da server di un app service e l'helper si collega a esso. Serve perché un'app UWP da sola non può leggere il registro né avviare programmi arbitrari. Per aggiungere un client basta una nuova funzione in `Helper/Scanners.cs` che restituisca una lista di `Game` e una riga in `ScanAll`.

## Licenza

[MIT](LICENSE)
