using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace GameShelf.Widget
{
    /// <summary>Un gioco. Stesso formato JSON dell'helper.</summary>
    public class Game
    {
        public string Id;        // es. "steam:620", "manual:guid"
        public string Name;
        public string Source;    // steam | epic | gog | xbox | manual
        public string Kind;      // uri | exe | xbox
        public string Target;    // URI, percorso exe oppure Package Family Name (xbox)
        public string Args;
        public string WorkDir;
        public string IconPath;  // file da cui estrarre l'icona (opzionale)
        public bool GuessedName; // il nome viene dalla cartella: da correggere col titolo ufficiale
        public string CoverTall; // copertina verticale già presente sul PC (launcher Epic anteprima): percorso del file
        public string CoverWide; // copertina orizzontale già presente sul PC
    }

    /// <summary>Dati dell'utente: giochi manuali, nascosti, recenti, aspetto, chiave SteamGridDB.</summary>
    /// <summary>Categoria personalizzata: un nome e i giochi che l'utente ha spuntato (id dei giochi).</summary>
    public class CustomCat
    {
        public string Id;
        public string Name;
        public List<string> Games = new List<string>();
    }

    public class UserData
    {
        public long LastDeepScan;               // quando è stata fatta l'ultima ricerca sui dischi (UTC ticks)
        public int CoverFix;                    // 2 = scartate le copertine ritagliate dal vecchio ripiego orizzontale
        public Dictionary<string, string> Titles = new Dictionary<string, string>(); // titoli ufficiali già risolti (id gioco -> titolo)
        public List<Game> Manual = new List<Game>();
        public HashSet<string> Hidden = new HashSet<string>();
        public HashSet<string> Gifs = new HashSet<string>();   // GIF scelte: "id" (valida per tutti i formati) oppure "id|formato"
        public Dictionary<string, string> CoverPaths = new Dictionary<string, string>(); // "id|formato" -> percorso dell'immagine scelta
        public Dictionary<string, string> GifPaths = new Dictionary<string, string>();   // "id" o "id|formato" -> percorso della GIF scelta
        public Dictionary<string, int> FxLevel = new Dictionary<string, int>();         // intensità dell'effetto per gioco, in % (assente = 100)
        public Dictionary<string, string> FxOpt = new Dictionary<string, string>();      // opzioni extra dell'effetto per gioco: tono filmico, esposizione, colori di fiamme e fumo (vedi FxOptions)
        public HashSet<string> FxFlip = new HashSet<string>();                           // giochi con l'effetto invertito (specchiato in orizzontale)
        public HashSet<string> NameShown = new HashSet<string>();                       // giochi con il nome sempre visibile sulla tessera
        public HashSet<string> GifOff = new HashSet<string>();                           // giochi con le GIF disattivate (i file restano salvati)
        public Dictionary<string, string> IconMode = new Dictionary<string, string>();   // icona del client per gioco: exe | file | client:<nome> (assente = quella predefinita)
        public Dictionary<string, string> IconFile = new Dictionary<string, string>();   // programma o immagine da cui prendere l'icona (modi exe e file)
        public string EffectAll = "";                          // effetto per tutti i giochi senza una scelta propria ("" = nessuno)
        public Dictionary<string, string> Effects = new Dictionary<string, string>(); // scelta per gioco: shine | zoom | breath | fog | particles | none
        public Dictionary<string, long> Recent = new Dictionary<string, long>();
        public Dictionary<string, bool> Sources = new Dictionary<string, bool>
        {
            { "steam", true }, { "epic", true }, { "gog", true }, { "ubisoft", true }, { "ea", true }, { "rockstar", true }, { "xbox", true }
        };
        public bool ShowHidden;
        public bool HideNames;                   // con la copertina il nome non compare mai (resta dove manca la copertina)
        public bool AlwaysAnimate;               // GIF ed effetti su tutte le tessere, non solo sulla selezionata (più consumo)
        public string BadgeCorner = "tl";        // angolo dell'icona del client: tl | tr | bl | br | none
        public bool DiagOff;                     // diagnostica (registro degli eventi di input) disattivata dall'utente
        public string Lang;                      // it | en (vuoto = lingua di Windows)

        // Categorie (spente di base: la libreria resta com'era)
        // Griglia: colonne e spaziatura (automatiche di base; la spaziatura è in % della tessera)
        public bool HideScrollbar;          // nasconde la barra di scorrimento della libreria (si scorre comunque)
        public bool GridColsAuto = true;
        public int GridCols = 3;
        public bool GapCAuto = true;
        public int GapCPct = 10;
        public bool GapRAuto = true;
        public int GapRPct = 6;
        public bool TileAuto = false;   // dimensione icone automatica: riempie la riga (solo con colonne e spaziature manuali)
        public bool LightScan = false;  // «Scansione avanzata» spenta: si fidano i dati dei client senza aprire le cartelle dei giochi
        public bool GapLink = false;    // la spaziatura delle righe segue quella delle colonne

        public bool CatOn;
        public string CatStyle = "min";           // pills | compact | min
        public bool CatNames;                    // vecchia opzione «solo il nome»: migrata in CatShowIcon
        public bool CatShowIcon = true;          // barra categorie: mostra l'icona del client
        public bool CatShowName = true;          // barra categorie: mostra il nome
        public bool CatArrows = true;            // stile minimale: frecce precedente/successiva
        public bool CatScaleAuto = true;         // testo e icona della barra: automatico (cresce con la finestra)
        public int CatScalePct = 100;
        public bool BadgeAuto = true;            // icona del client sulla tessera: dimensione automatica
        public int BadgePct = 100;
        public string TileSort = "recent";       // recent | alpha
        public Dictionary<string, string> CatNameMap = new Dictionary<string, string>(); // nomi scelti per le categorie delle sorgenti (ID → nome)
        public List<string> CatOrder = new List<string>(); // ordine delle categorie (ID); «Tutti» resta sempre prima
        public bool SelSkipMenu;                 // il selettore con i tasti non raggiunge il pulsante del menu
        public bool CatDots = false;             // stile minimale: puntini di posizione
        public bool CatRemember = true;          // alla riapertura torna all'ultima categoria
        public string CatLast = "all";
        public string CatAllName = "";           // nome scelto per "Tutti" ("" = predefinito)
        public string CatManName = "";           // nome scelto per i giochi aggiunti a mano ("" = predefinito)
        public HashSet<string> CatOff = new HashSet<string>(); // categorie dei client spente
        public List<CustomCat> Cats = new List<CustomCat>();

        // Barra e sfondo
        public string BarPos = "bottom";           // top | bottom
        public string BgMode = "uniform";        // acrylic | uniform | custom
        public string BgColor = "#25282C";
        public int BgOpacity = 100;
        public string MenuBgMode = "widget";     // default | widget | custom
        public string MenuBgColor = "#262A30";
        public int MenuBgOpacity = 100;
        public Dictionary<string, string> Shortcuts = new Dictionary<string, string>(); // scorciatoie: "kb|pad|ms:azione" -> tasto ("" = tolto; assente = predefinito)

        // Aspetto
        public double TileScale = 1.0;           // 0.6 .. 4.0 (valore in uso: quello del profilo dello schermo corrente)
        public Dictionary<string, Profile> Profiles = new Dictionary<string, Profile>(); // per schermo e risoluzione: "1920x1080@96/15.6" -> dimensioni
        public string Format = "vertical";       // vertical | horizontal | square

        // Copertine
        public string SgdbKey;                                                   // chiave API SteamGridDB
        public Dictionary<string, string> CoverOverride = new Dictionary<string, string>(); // "id|formato" -> URL scelto
    }

    /// <summary>Dimensione delle icone e della finestra del widget per un dato schermo e risoluzione.</summary>
    public class Profile
    {
        public double Scale = 1.0;
        public double W, H;      // misura richiesta alla Game Bar (0 = non ancora memorizzata)
    }

    /// <summary>Stato di visualizzazione condiviso da tutte le tessere.</summary>
    public static class ViewState
    {
        public static double Scale = 1.0;
        public static string Format = "vertical";
        public static UserData User = new UserData();
        public static readonly HashSet<string> ClientIcons = new HashSet<string>(); // client di cui esiste l'icona in cache (le immagini si creano per ogni finestra: gli oggetti XAML non si condividono tra thread)

        // Dimensioni di base (a scala 1) per formato: verticale 2:3, orizzontale ~460:215, quadrato 1:1
        public static double BaseW
        {
            get
            {
                switch (Format)
                {
                    case "horizontal": return 184;
                    case "square": return 128;
                    default: return 112;
                }
            }
        }

        public static double BaseH
        {
            get
            {
                switch (Format)
                {
                    case "horizontal": return 86;
                    case "square": return 128;
                    default: return 168;
                }
            }
        }

        /// <summary>Lato dell'icona del client sulla tessera: automatico = 22 px, che crescono con tessere molto larghe; manuale = % di 22 px.</summary>
        public static double AutoBadgePx() => Math.Max(22, Math.Round(TileW * 0.075));
        public static double BadgePx()
        {
            var u = User;
            if (u == null || u.BadgeAuto) return AutoBadgePx();
            return Math.Max(10, Math.Round(22 * Math.Max(50, Math.Min(250, u.BadgePct)) / 100.0));
        }

        public static double TileW => Math.Round(BaseW * Scale);
        public static double TileH => Math.Round(BaseH * Scale);
    }

    /// <summary>Wrapper per la UI: carica l'immagine solo quando la tessera diventa visibile.</summary>
    public class GameVM : INotifyPropertyChanged
    {
        public Game G { get; }
        public GameVM(Game g) { G = g; }

        public string Name => G.Name;

        // Piccolo badge che indica il client del gioco (lettera su cerchio colorato, neutro rispetto ai marchi)
        static readonly Dictionary<string, Color> BadgeColors = new Dictionary<string, Color>
        {
            { "steam",   Color.FromArgb(235, 27, 40, 56) },
            { "epic",    Color.FromArgb(235, 45, 45, 50) },
            { "gog",     Color.FromArgb(235, 134, 50, 138) },
            { "xbox",    Color.FromArgb(235, 16, 124, 16) },
            { "ubisoft", Color.FromArgb(235, 0, 112, 255) },
            { "ea",      Color.FromArgb(235, 214, 51, 51) },
            { "rockstar", Color.FromArgb(235, 232, 160, 0) }
        };

        // Client mostrato nel badge: per i giochi manuali con un indirizzo lo si ricava dallo schema (steam://, uplay://…)
        // (con una scelta "client:<nome>" in Avanzate vale quella)
        string BadgeSrc
        {
            get
            {
                var m = IconMode;
                if (m != null && m.StartsWith("client:")) return m.Substring(7);
                return G.Source == "manual" ? ClientFromUrl(G.Kind == "uri" ? G.Target : null) : G.Source ?? "";
            }
        }

        // Icona del client: none (nascosta) | file | client:<nome> se scelto in Avanzate; altrimenti, per un gioco manuale con un programma, quella del programma ("exe"); null = il client del gioco
        string IconMode
        {
            get
            {
                if (ViewState.User != null && ViewState.User.IconMode.TryGetValue(G.Id, out var m) && !string.IsNullOrEmpty(m)) return m;
                return G.Source == "manual" && G.Kind == "exe" && !string.IsNullOrEmpty(G.IconPath) ? "exe" : null;
            }
        }
        string IconSourcePath
        {
            get
            {
                string p = null;
                ViewState.User?.IconFile.TryGetValue(G.Id, out p);
                return !string.IsNullOrEmpty(p) ? p : IconMode == "exe" ? G.IconPath : null;
            }
        }

        static string ClientFromUrl(string url)
        {
            var m = url == null ? null : Regex.Match(url, @"^([a-zA-Z][a-zA-Z0-9+.\-]*):");
            if (m == null || !m.Success) return "";
            switch (m.Groups[1].Value.ToLowerInvariant())
            {
                case "steam": return "steam";
                case "com.epicgames.launcher": return "epic";
                case "uplay": case "ubisoftconnect": return "ubisoft";
                case "origin": case "origin2": case "eadesktop": return "ea";
                case "goggalaxy": return "gog";
                default: return "";
            }
        }

        public string BadgeText
        {
            get
            {
                switch (BadgeSrc)
                {
                    case "steam": return "S";
                    case "epic": return "E";
                    case "gog": return "G";
                    case "xbox": return "X";
                    case "ubisoft": return "U";
                    case "ea": return "EA";
                    case "rockstar": return "R";
                    default: return "";
                }
            }
        }

        // Se il client è installato mostro la sua icona reale; altrimenti ripiego sulla lettera.
        // Pennelli e immagini si creano qui, nella finestra che li usa (widget e finestra desktop hanno thread diversi).
        // (con un'icona scelta in Avanzate, da programma o da file, si mostra quella appena è stata estratta)
        ImageSource customIcon;
        bool HasClientIcon => ViewState.ClientIcons.Contains(BadgeSrc);
        bool ShowIcon => customIcon != null || HasClientIcon;
        public ImageSource BadgeIcon => customIcon != null ? customIcon
            : HasClientIcon ? new BitmapImage(new Uri("ms-appdata:///local/clients/" + BadgeSrc + ".png")) { DecodePixelWidth = 48 }
            : null;
        public Visibility IconVisibility => ShowIcon ? Visibility.Visible : Visibility.Collapsed;
        public Visibility LetterVisibility => ShowIcon ? Visibility.Collapsed : Visibility.Visible;
        // con un'icona il badge non si ritaglia più a cerchio: l'icona si vede per intero, nella sua forma; la lettera resta nel cerchio colorato
        public CornerRadius BadgeRadius => ShowIcon ? new CornerRadius(0) : new CornerRadius(BadgeSize / 2);
        public double BadgeSize => ViewState.BadgePx();
        public double BadgeFont => Math.Max(8, Math.Round(BadgeSize * 0.45));
        public Brush BadgeBrush => ShowIcon ? new SolidColorBrush(Colors.Transparent)
            : (BadgeColors.TryGetValue(BadgeSrc, out var c) ? new SolidColorBrush(c) : null);
        public Visibility BadgeVisibility => (!ShowIcon && BadgeText.Length == 0) || Corner == "none" || IconMode == "none" ? Visibility.Collapsed : Visibility.Visible;

        string Corner => ViewState.User?.BadgeCorner ?? "tl";
        public HorizontalAlignment BadgeH => Corner.EndsWith("r") ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        public VerticalAlignment BadgeV => Corner.StartsWith("b") ? VerticalAlignment.Bottom : VerticalAlignment.Top;

        public double TileWidth => ViewState.TileW;
        public double TileHeight => ViewState.TileH;
        public double IconSize => Math.Max(24, Math.Round(40 * ViewState.Scale));

        // GIF scelta per questo gioco (si anima solo mentre il gioco è selezionato)
        string GifKey => ViewState.User == null || ViewState.User.GifOff.Contains(G.Id) ? null
            : ViewState.User.Gifs.Contains(G.Id + "|" + ViewState.Format) ? G.Id + "|" + ViewState.Format
            : ViewState.User.Gifs.Contains(G.Id) ? G.Id : null;
        public bool HasGif => GifKey != null;
        public Uri GifUri => new Uri("ms-appdata:///local/gifs/" + Store.Safe(GifKey ?? G.Id) + ".gif");

        public void RaiseSize()
        {
            Raise(nameof(TileWidth));
            Raise(nameof(TileHeight));
            Raise(nameof(IconSize));
            Raise(nameof(BadgeSize)); Raise(nameof(BadgeFont)); Raise(nameof(BadgeRadius));
        }

        ImageSource art, icon;
        Visibility titleVisibility = Visibility.Visible;
        bool loaded;

        public ImageSource ArtSource { get => art; private set { art = value; Raise(nameof(ArtSource)); } }
        public ImageSource IconSource { get => icon; private set { icon = value; Raise(nameof(IconSource)); } }
        public bool HasArt => art != null;
        public bool Selected { get; set; } // selezione gestita da GameShelf (tastiera / controller)

        /// <summary>Il titolo resta visibile solo se manca la copertina; altrimenti compare con focus/mouse.</summary>
        public Visibility TitleVisibility
        {
            get => titleVisibility;
            private set { titleVisibility = value; Raise(nameof(TitleVisibility)); }
        }

        int DecodeWidth() => (int)Math.Ceiling(TileWidth * 1.5); // niente decodifica a piena risoluzione: meno RAM

        /// <summary>Luminosità (0-1) dell'angolo in alto a sinistra della copertina (a destra per l'effetto invertito); -1 finché non è misurata. Serve all'effetto Flare.</summary>
        public double CornerLum = -1, CornerLumRight = -1;
        Task lumTask;
        public Task EnsureLumAsync() => CornerLum >= 0 ? Task.CompletedTask : (lumTask ?? (lumTask = MeasureLumAsync()));

        async Task MeasureLumAsync()
        {
            double lum = 0.4, lumR = 0.4; // senza misura (GIF, errori) un valore medio
            try
            {
                if (!HasGif)
                {
                    var file = await Covers.GetAsync(G, ViewState.Format, ViewState.User);
                    if (file != null)
                        using (var stream = await file.OpenReadAsync())
                        {
                            var dec = await Windows.Graphics.Imaging.BitmapDecoder.CreateAsync(stream);
                            var data = await dec.GetPixelDataAsync(
                                Windows.Graphics.Imaging.BitmapPixelFormat.Bgra8, Windows.Graphics.Imaging.BitmapAlphaMode.Ignore,
                                new Windows.Graphics.Imaging.BitmapTransform { ScaledWidth = 20, ScaledHeight = 20 },
                                Windows.Graphics.Imaging.ExifOrientationMode.IgnoreExifOrientation, Windows.Graphics.Imaging.ColorManagementMode.DoNotColorManage);
                            var px = data.DetachPixelData();
                            double CornerAt(int x0)
                            {
                                double sum = 0; int n = 0;
                                for (int y = 0; y < 9; y++)
                                    for (int x = x0; x < x0 + 9; x++)
                                    {
                                        int i = (y * 20 + x) * 4;
                                        sum += (0.2126 * px[i + 2] + 0.7152 * px[i + 1] + 0.0722 * px[i]) / 255.0;
                                        n++;
                                    }
                                return sum / n;
                            }
                            lum = CornerAt(0); lumR = CornerAt(11);
                        }
                }
            }
            catch { }
            CornerLumRight = lumR;
            CornerLum = lum;
        }

        public async Task EnsureImageAsync()
        {
            if (loaded) return;
            loaded = true;
            try
            {
                var iconPath = IconMode == "exe" || IconMode == "file" ? IconSourcePath : null;
                if (!string.IsNullOrEmpty(iconPath))
                {
                    customIcon = await Store.BadgeIconAsync(G.Id, iconPath);
                    foreach (var n in new[] { nameof(BadgeIcon), nameof(IconVisibility), nameof(LetterVisibility), nameof(BadgeBrush), nameof(BadgeRadius), nameof(BadgeVisibility) }) Raise(n);
                }

                if (HasGif)
                {
                    // la GIF è la copertina: da ferma si vede il suo primo fotogramma (l'animazione la gestisce la tessera)
                    ArtSource = new BitmapImage(GifUri) { AutoPlay = false, DecodePixelWidth = DecodeWidth() };
                    TitleVisibility = Visibility.Collapsed;
                    return;
                }

                var file = await Covers.GetAsync(G, ViewState.Format, ViewState.User);
                if (file != null)
                {
                    using (var stream = await file.OpenReadAsync())
                    {
                        var bmp = new BitmapImage { DecodePixelWidth = DecodeWidth() };
                        await bmp.SetSourceAsync(stream);
                        ArtSource = bmp;
                    }
                    TitleVisibility = Visibility.Collapsed;
                    return;
                }

                if (G.Kind == "xbox")
                    IconSource = await XboxScanner.LogoAsync(G.Target);
                else if (!string.IsNullOrEmpty(G.IconPath))
                    IconSource = await Store.IconAsync(G);
            }
            catch { /* senza immagine resta la tessera con il solo titolo */ }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        void Raise(string n) => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(n));
    }
}
