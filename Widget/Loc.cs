using System.Collections.Generic;
using System.Globalization;

namespace GameShelf.Widget
{
    /// <summary>Lingue dell'interfaccia: il testo base è italiano, qui sta la traduzione inglese (chiave = testo italiano).</summary>
    public static class Loc
    {
        public static string Lang = "it";

        public static string DefaultLang() =>
            CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "it" ? "it" : "en";

        public static string T(string it) => Lang == "en" && En.TryGetValue(it, out var en) ? en : it;

        public static string F(string it, params object[] args) => string.Format(T(it), args);

        static readonly Dictionary<string, string> En = new Dictionary<string, string>
        {
            // Menu principale
            { "Aggiorna libreria", "Refresh library" },
            { "Formato copertine", "Cover format" },
            { "Verticale", "Vertical" },
            { "Orizzontale", "Horizontal" },
            { "Quadrata", "Square" },
            { "Dimensione", "Size" },
            { "Sorgenti", "Sources" },
            { "Mostra giochi nascosti", "Show hidden games" },
            { "Nascondi i nomi se c'è la copertina", "Hide names when there is a cover" },
            { "Icona del client", "Client icon" },
            { "In alto a sinistra", "Top left" },
            { "In alto a destra", "Top right" },
            { "In basso a sinistra", "Bottom left" },
            { "In basso a destra", "Bottom right" },
            { "Nascosta", "Hidden" },
            { "Lingua", "Language" },
            { "Copertine online (SteamGridDB)", "Online covers (SteamGridDB)" },
            { "Dati e cache", "Data and cache" },
            { "Esporta lista giochi", "Export game list" },
            { "Importa lista giochi", "Import game list" },
            { "Svuota cache icone e copertine", "Clear icon and cover cache" },
            { "Apri", "Open" },
            { "Riavvia Game Bar", "Restart Game Bar" },
            { "Vuoi riavviare la Game Bar?", "Do you want to restart Game Bar?" },
            { "Riavvia", "Restart" },
            { "Profili schermo", "Display profiles" },
            { "nessun profilo salvato", "no profile saved" },
            { "Per ogni schermo e risoluzione GameShelf ricorda la dimensione delle icone e della finestra (formato: risoluzione@scala/diagonale). Con > è indicato lo schermo in uso.", "For each screen and resolution GameShelf remembers the icon and window size (format: resolution@scale/diagonal). The screen in use is marked with >." },
            { "Salva", "Save" },
            { "Salvato: {0}", "Saved: {0}" },
            { "Salvataggio non riuscito", "Save failed" },
            { "Salvataggio non riuscito: {0}", "Save failed: {0}" },
            { "Disattiva", "Disable" },
            { "Attiva", "Enable" },

            // Menu del gioco
            { "Avvia", "Launch" },
            { "Cambia copertina", "Change cover" },
            { "Animazione GIF", "Animated GIF" },
            { "Effetto", "Effect" },
            { "Effetti per tutti i giochi", "Effects for all games" },
            { "Predefinito", "Default" },
            { "Animazioni sempre attive", "Always-on animations" },
            { "Nessuno", "None" },
            { "Riflesso", "Shine" },
            { "Zoom lento", "Slow zoom" },
            { "Respiro", "Breathing" },
            { "Nebbia", "Fog" },
            { "Particelle", "Particles" },
            { "Brace", "Embers" },
            { "Pioggia", "Rain" },
            { "Fulmini", "Lightning" },
            { "Vento", "Wind" },
            { "Rimuovi animazione", "Remove animation" },
            { "Scegli la GIF nella finestra che si apre…", "Pick a GIF in the window that opens…" },
            { "Animazione impostata: parte quando il gioco è selezionato", "Animation set: it plays when the game is selected" },
            { "Usa l'icona del programma come icona del client", "Use the program's icon as the client icon" },
            { "Mostra nella libreria", "Show in library" },
            { "Nascondi", "Hide" },
            { "Modifica", "Edit" },
            { "Rimuovi", "Remove" },

            // Stato
            { "Scansione in corso…", "Scanning…" },
            { "Avvio del servizio di scansione…", "Starting the scan service…" },
            { "Avvio di {0}…", "Launching {0}…" },
            { "{0} avviato", "{0} launched" },
            { "Impossibile avviare {0}: {1}", "Could not launch {0}: {1}" },
            { "Copiato negli appunti", "Copied to clipboard" },
            { "Copia non riuscita: {0}", "Copy failed: {0}" },
            { "Cache svuotata", "Cache cleared" },
            { "{0} giochi esportati", "{0} games exported" },
            { "Esportazione non riuscita: {0}", "Export failed: {0}" },
            { "{0} giochi aggiunti, {1} aggiornati", "{0} games added, {1} updated" },
            { "Importazione non riuscita: {0}", "Import failed: {0}" },
            { "Verifico la chiave…", "Checking the key…" },
            { "Chiave SteamGridDB valida", "SteamGridDB key is valid" },
            { "SteamGridDB: {0}", "SteamGridDB: {0}" },
            { "chiave non accettata", "key not accepted" },

            // Pannello dimensioni
            { "Dimensione icone  {0}%", "Icon size  {0}%" },
            { "Larghezza finestra  {0}", "Window width  {0}" },
            { "Altezza finestra  {0}", "Window height  {0}" },
            { "Icone predefinite", "Default size" },
            { "Fatto", "Done" },

            // Finestre di dialogo
            { "Svuota cache", "Clear cache" },
            { "Elimina tutte le copertine e le icone salvate. Si riscaricano quando servono. Le copertine scelte da file andranno scelte di nuovo.", "Deletes all saved covers and icons. They are downloaded again when needed. Covers picked from a file will have to be picked again." },
            { "Svuota", "Clear" },
            { "Annulla", "Cancel" },
            { "Chiudi", "Close" },
            { "Copia", "Copy" },
            { "Aggiungi gioco", "Add game" },
            { "Modifica gioco", "Edit game" },
            { "Nome", "Name" },
            { "Percorso o URL", "Path or URL" },
            { "Argomenti (opzionale)", "Arguments (optional)" },
            { "Chiave API SteamGridDB", "SteamGridDB API key" },
            { "incolla qui la chiave", "paste the key here" },
            { "Incolla dagli appunti", "Paste from clipboard" },
            { "Negli appunti non c'è testo: copia la chiave e riprova.", "The clipboard has no text: copy the key and try again." },
            { "Serve per scaricare le copertine mancanti o alternative. Resta salvata solo su questo PC. La trovi su steamgriddb.com → Preferences → API.", "Used to download missing or alternative covers. It stays on this PC only. You can find it on steamgriddb.com → Preferences → API." },
            { "Apri la pagina della chiave", "Open the key page" },
            { "Copertine online", "Online covers" },
            { "Cerca per nome o App ID Steam", "Search by name or Steam App ID" },
            { "Da file…", "From file…" },
            { "Copertina di {0}", "Cover for {0}" },
            { "Usa questa", "Use this" },
            { "Automatica", "Automatic" },
            { "Nessun risultato.", "No results." },
            { "Cerco su Steam…", "Searching Steam…" },
            { "Cerco su SteamGridDB…", "Searching SteamGridDB…" },
            { "Scegli un'immagine nella finestra che si apre…", "Pick an image in the window that opens…" },
            { "Nessun file scelto.", "No file chosen." },
            { "Impossibile aprire il file: {0}", "Could not open the file: {0}" },

            // Esporta / importa
            { "# GameShelf - giochi aggiunti a mano\r\n# Una riga per gioco: Nome | Percorso o URL | Argomenti\r\n# Gli argomenti sono facoltativi. Le righe che iniziano con # sono ignorate.\r\n", "# GameShelf - manually added games\r\n# One line per game: Name | Path or URL | Arguments\r\n# Arguments are optional. Lines starting with # are ignored.\r\n" },

            // Diagnostica
            { "Diagnostica", "Diagnostics" },
            { "Mostra cosa ha trovato GameShelf per ogni client e se riceve tastiera e controller. Se manca qualcosa, premi Copia o Salva e invia il testo.", "Shows what GameShelf found for each client and whether it receives keyboard and controller input. If something is missing, press Copy and paste the text in the chat." },
            { "GIOCHI TROVATI PER CLIENT", "GAMES FOUND PER CLIENT" },
            { "Aggiunti a mano", "Added manually" },
            { "  (sorgente disattivata)", "  (source turned off)" },
            { "ICONE CLIENT TROVATE: ", "CLIENT ICONS FOUND: " },
            { "nessuna", "none" },
            { "PROFILI SCHERMO (in uso: ", "SCREEN PROFILES (in use: " },
            { "FINESTRA", "WINDOW" },
            { "  misura attuale {0}x{1}, limiti dichiarati {2}x{3} - {4}x{5}", "  current size {0}x{1}, declared limits {2}x{3} - {4}x{5}" },
            { "  cursori: larghezza massima {0}, altezza massima {1}", "  sliders: max width {0}, max height {1}" },
            { "nessun ridimensionamento richiesto", "no resize requested" },
            { "  schermo {0}x{1}, scala {2}%", "  screen {0}x{1}, scale {2}%" },
            { "richiesta {0}x{1}: accettata", "request {0}x{1}: accepted" },
            { "richiesta {0}x{1}: limitata dalla Game Bar, massimo ottenuto {2}x{3}", "request {0}x{1}: limited by the Game Bar, largest obtained {2}x{3}" },
            { "richiesta {0}x{1}: errore {2}", "request {0}x{1}: error {2}" },
            { "DETTAGLI DELLA SCANSIONE", "SCAN DETAILS" },
            { "nessuna scansione eseguita", "no scan performed" },
            { "helper non raggiungibile: {0}", "helper not reachable: {0}" },
            { "INPUT (premi tasti o muovi il controller: i numeri si aggiornano)", "INPUT (press keys or move the controller: the numbers update)" },
            { "  Tasti ricevuti: {0} (dal controller: {1}), ultimo: {2}", "  Keys received: {0} (from the controller: {1}), last: {2}" },
            { "  Colonne: {0}, selezione: {1} su {2}", "  Columns: {0}, selection: {1} of {2}" },
            { "  Ultimi eventi:", "  Latest events:" },
            { "  Controller collegati: {0}, finestra attiva: {1}", "  Controllers connected: {0}, window active: {1}" },
            { "  Lettura diretta: {0}  stick {1}/{2}", "  Direct reading: {0}  stick {1}/{2}" },
            { "tasto {0}", "key {0}" },
            { " (menu aperto)", " (menu open)" },
            // Menu laterale
            { "Libreria", "Library" },
            { "Aspetto", "Appearance" },
            { "Copertine", "Covers" },
            { "Strumenti", "Tools" },
            { "Indietro", "Back" },
            { "{0} di {1}", "{0} of {1}" },
            { "Copiato", "Copied" },
            { "Salvato", "Saved" },
            { "La diagnostica è disattivata. Premi Attiva per riprendere a registrare.", "Diagnostics are off. Press Enable to start recording again." }
        };
    }
}
