using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Gaming.XboxGameBar;
using Windows.Foundation;
using Windows.Gaming.Input;
using Windows.Graphics.Display;
using Windows.ApplicationModel;
using Windows.ApplicationModel.DataTransfer;
using Windows.System;
using Windows.UI.Core;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace GameShelf.Widget
{
    public sealed partial class MainPage : Page
    {
        UserData user = new UserData();
        List<Game> cache = new List<Game>();
        readonly Dictionary<string, GameVM> vms = new Dictionary<string, GameVM>();
        bool scanning;

        const double MinScale = 0.6, MaxScale = 4.0;
        static double ClampScale(double v) => Math.Max(MinScale, Math.Min(MaxScale, v));

        // Slider della dimensione (in un flyout aperto dal menu)
        Slider sizeSlider;
        TextBlock sizeLabel;
        bool syncing;

        // Adattamento della finestra alla dimensione dei tile (con piccolo ritardo mentre si trascina lo slider)
        readonly DispatcherTimer resizeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(450) };

        List<string> lastDiag = new List<string>();
        bool lastScanFailed;
        int scanRetries;
        List<GameVM> items = new List<GameVM>();
        int sel = -1;
        int keyEvents, padKeyEvents;
        string lastKey = "-";
        bool released; // immagini rilasciate perché il widget è nascosto

        // Stato per-tile (mouse sopra)
        class TileState { public bool Hover; public string Fx; public bool Hooked; public int Retries; }

        public MainPage()
        {
            InitializeComponent();
            Loaded += Page_Loaded;
            Unloaded += (s, e) => Window.Current.CoreWindow.Dispatcher.AcceleratorKeyActivated -= Accel;

            BuildSizeFlyout();
            // Quando la Game Bar porta il focus nel widget da tastiera, la selezione parte subito dal primo gioco
            GettingFocus += (s, e) =>
            {
                if (e.FocusState != FocusState.Keyboard) return;
                _ = Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () =>
                {
                    if (sel < 0 && items.Count > 0 && modal == 0 && SizePanel.Visibility != Visibility.Visible) Select(0);
                });
            };
            // Con il pannello dimensioni aperto il focus non può uscire verso la libreria
            GettingFocus += (s, e) =>
            {
                if (SizePanel.Visibility == Visibility.Visible && !IsInside(e.NewFocusedElement, SizePanel)) e.TryCancel();
            };
            MainMenu.Opened += (s, e) => modal++;
            MainMenu.Closed += (s, e) => modal = Math.Max(0, modal - 1);
            resizeTimer.Tick += ResizeTimer_Tick;

            var v = Package.Current.Id.Version;
            MenuVersion.Text = "GameShelf " + v.Major + "." + v.Minor + "." + v.Build;

            // Segue il tema chiaro/scuro della Game Bar.
            var widget = MyWidget;
            if (widget != null)
            {
                RequestedTheme = widget.RequestedTheme;
                widget.RequestedThemeChanged += async (s, a) =>
                    await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => RequestedTheme = widget.RequestedTheme);

                // Risparmio memoria: a Game Bar chiusa libero tutte le copertine decodificate, al ritorno le ricarico dalla cache su disco.
                widget.VisibleChanged += async (s, a) =>
                    await Dispatcher.RunAsync(CoreDispatcherPriority.Low, () => OnWidgetVisible(widget.Visible));
            }
        }

        // ------------------------------------------------------------- avvio
        async void Page_Loaded(object sender, RoutedEventArgs e)
        {
            // Tasti del controller anche quando nessun elemento ha ancora il focus
            Window.Current.CoreWindow.Dispatcher.AcceleratorKeyActivated -= Accel;
            Window.Current.CoreWindow.Dispatcher.AcceleratorKeyActivated += Accel;

            Window.Current.Activated -= Window_Activated;
            Window.Current.Activated += Window_Activated;

            user = await Store.LoadAsync<UserData>("user.json");
            if (user.CoverFix < 2) { await Covers.PurgePortraitsAsync(); user.CoverFix = 2; await SaveUser(); }
            ApplyView();
            ApplyLanguage();
            CheckProfile();
            SizeChanged += (s2, e2) => { if (profileKey == null) return; CheckProfile(); ScheduleResize(); };
            try
            {
                var di = DisplayInformation.GetForCurrentView();
                di.DpiChanged += (s2, e2) => CheckProfile();
                di.OrientationChanged += (s2, e2) => CheckProfile();
            }
            catch { }
            cache = await Store.LoadAsync<List<Game>>("games.json");
            await Store.LoadClientIconsAsync(false); // icone dei client già in cache
            Rebuild();            // mostra subito la cache...
            EnsureFocus();
            await RescanAsync();  // ...e aggiorna in background

            // Icone dei client: le chiedo al helper solo se mancano (poi restano in cache)
            int before = ViewState.ClientIcons.Count;
            await Store.LoadClientIconsAsync(true);
            if (ViewState.ClientIcons.Count != before) { vms.Clear(); Rebuild(); }
        }

        // Pulsante del menu: con la selezione compare solo un alone leggero
        void MenuButton_FocusChanged(object sender, RoutedEventArgs e)
        {
            bool on = MenuButton.FocusState != FocusState.Unfocused;
            bool light = ActualTheme == ElementTheme.Light;
            MenuButton.Background = new SolidColorBrush(!on ? Colors.Transparent : light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(46, 255, 255, 255));
        }

        void Window_Activated(object sender, WindowActivatedEventArgs e)
        {
            windowActive = e.WindowActivationState != CoreWindowActivationState.Deactivated;
            Log("finestra " + e.WindowActivationState);
            if (windowActive) EnsureFocus(e.WindowActivationState != CoreWindowActivationState.PointerActivated);
        }

        void OnWidgetVisible(bool visible)
        {
            if (!visible)
            {
                if (released || scanning) return;
                released = true;
                Shelf.ItemsSource = null;
                items = new List<GameVM>(); sel = -1;
                vms.Clear();
                GC.Collect();
                return;
            }
            released = false;
            if (Shelf.ItemsSource == null) Rebuild();
            RefreshTilesAfterLayout();
            if (lastScanFailed || cache.Count == 0) { scanRetries = 0; _ = RescanAsync(); }
            if (profileKey != null) CheckProfile();
            EnsureFocus();
        }

        // Dopo la riapertura le tessere si ricreano: appena il layout è pronto si aggiornano tutte (effetti, GIF, selezione)
        void RefreshTilesAfterLayout()
        {
            EventHandler<object> once = null;
            once = (o, a) =>
            {
                Shelf.LayoutUpdated -= once;
                foreach (var v in items)
                    if (Shelf.ContainerFromItem(v) is GridViewItem ci) UpdateTile(ci);
            };
            Shelf.LayoutUpdated += once;
        }

        int modal; // menu o finestre di dialogo aperti: in quel caso i tasti li gestisce XAML
        async Task<ContentDialogResult> ShowModal(ContentDialog d)
        {
            modal++;
            try { return await d.ShowAsync(); }
            finally { modal--; }
        }

        // Registro eventi di input (visibile in Diagnostica)
        readonly List<string> eventLog = new List<string>();
        void Log(string text)
        {
            if (user != null && user.DiagOff) return;
            eventLog.Add(DateTime.Now.ToString("HH:mm:ss") + " " + text);
            if (eventLog.Count > 40) eventLog.RemoveAt(0);
        }

        // Gli appunti dentro la Game Bar possono rifiutare l'accesso e far chiudere il widget: provo prima con l'helper
        async Task CopyTextAsync(string text)
        {
            try { await HelperBridge.SendAsync(new { cmd = "setclip", text }); Status.Text = Loc.T("Copiato negli appunti"); return; }
            catch { }
            try { var pkg = new DataPackage(); pkg.SetText(text); Clipboard.SetContent(pkg); Status.Text = Loc.T("Copiato negli appunti"); }
            catch (Exception ex) { Status.Text = Loc.F("Copia non riuscita: {0}", ex.Message); }
        }

        string BuildDiagText()
        {
            var names = new[] { ("steam", "Steam"), ("epic", "Epic Games"), ("gog", "GOG"), ("ubisoft", "Ubisoft Connect"), ("ea", "EA app"), ("xbox", "Xbox / Store"), ("manual", Loc.T("Aggiunti a mano")) };
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Loc.T("GIOCHI TROVATI PER CLIENT"));
            foreach (var (key, label) in names)
                sb.AppendLine("  " + label + ": " + cache.Count(x => x.Source == key) + (On(key) || key == "manual" ? "" : Loc.T("  (sorgente disattivata)")));
            sb.AppendLine();
            sb.AppendLine(Loc.T("ICONE CLIENT TROVATE: ") + (ViewState.ClientIcons.Count == 0 ? Loc.T("nessuna") : string.Join(", ", ViewState.ClientIcons)));
            sb.AppendLine();
            sb.AppendLine(Loc.T("DETTAGLI DELLA SCANSIONE"));
            foreach (var l in lastDiag.Count == 0 ? new List<string> { Loc.T("nessuna scansione eseguita") } : lastDiag) sb.AppendLine("  " + l);
            sb.AppendLine();
            sb.AppendLine(Loc.T("PROFILI SCHERMO (in uso: ") + profileKey + ")");
            sb.Append(ProfileLines());
            sb.AppendLine();
            sb.AppendLine(Loc.T("FINESTRA"));
            sb.AppendLine(Loc.F("  misura attuale {0}x{1}, limiti dichiarati {2}x{3} - {4}x{5}", (int)ActualWidth, (int)ActualHeight, MinWinW, MinWinH, MaxWinW, MaxWinH));
            sb.AppendLine(Loc.F("  cursori: larghezza massima {0}, altezza massima {1}", winWSlider != null ? (int)winWSlider.Maximum : 0, winHSlider != null ? (int)winHSlider.Maximum : 0));
            sb.AppendLine("  " + (resizeInfo.Length == 0 ? Loc.T("nessun ridimensionamento richiesto") : resizeInfo));
            try { var d = DisplayInformation.GetForCurrentView(); sb.AppendLine(Loc.F("  schermo {0}x{1}, scala {2}%", d.ScreenWidthInRawPixels, d.ScreenHeightInRawPixels, (int)d.ResolutionScale)); } catch { }
            sb.AppendLine();
            sb.AppendLine(Loc.T("INPUT (premi tasti o muovi il controller: i numeri si aggiornano)"));
            sb.AppendLine(Loc.F("  Tasti ricevuti: {0} (dal controller: {1}), ultimo: {2}", keyEvents, padKeyEvents, lastKey));
            sb.AppendLine(Loc.F("  Colonne: {0}, selezione: {1} su {2}", colsInfo, sel, items.Count));
            sb.AppendLine(Loc.T("  Ultimi eventi:"));
            foreach (var l in eventLog) sb.AppendLine("    " + l);
            sb.AppendLine(Loc.F("  Controller collegati: {0}, finestra attiva: {1}", Gamepad.Gamepads.Count, windowActive));
            var pad = Gamepad.Gamepads.FirstOrDefault();
            if (pad != null)
            {
                var r = pad.GetCurrentReading();
                sb.AppendLine(Loc.F("  Lettura diretta: {0}  stick {1}/{2}", r.Buttons, r.LeftThumbstickX.ToString("0.0"), r.LeftThumbstickY.ToString("0.0")));
            }
            return sb.ToString();
        }

        async Task SaveDiagAsync()
        {
            try
            {
                var name = "GameShelf-diagnostica-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".txt";
                var r = await HelperBridge.SendAsync(new { cmd = "savelog", name, text = BuildDiagText() });
                var path = (string)r["path"];
                Status.Text = string.IsNullOrEmpty(path) ? Loc.T("Salvataggio non riuscito") : Loc.F("Salvato: {0}", path);
            }
            catch (Exception ex) { Status.Text = Loc.F("Salvataggio non riuscito: {0}", ex.Message); }
        }

        /// <summary>Elenco dei profili schermo salvati: lo usano sia la Diagnostica sia la finestra "Profili schermo".</summary>
        string ProfileLines(string prefix = "  ")
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in user.Profiles) sb.AppendLine(prefix + kv.Key + ": " + Math.Round(kv.Value.Scale * 100) + "%, " + kv.Value.W + "x" + kv.Value.H);
            return sb.ToString();
        }

        async void Profiles_Click(object s, RoutedEventArgs e)
        {
            // Tutti i profili memorizzati; con > è segnato quello dello schermo in uso
            var sb = new System.Text.StringBuilder();
            if (user.Profiles.Count == 0) sb.AppendLine(Loc.T("nessun profilo salvato"));
            foreach (var kv in user.Profiles)
                sb.AppendLine((kv.Key == profileKey ? "> " : "  ") + kv.Key + ": " + Math.Round(kv.Value.Scale * 100) + "%, " + kv.Value.W + "x" + kv.Value.H);
            var (panel, _) = ReadOnlyPanel(Loc.T("Per ogni schermo e risoluzione GameShelf ricorda la dimensione delle icone e della finestra (formato: risoluzione@scala/diagonale). Con > è indicato lo schermo in uso."), sb.ToString(), 240);
            await ShowModal(new ContentDialog { Title = Loc.T("Profili schermo"), Content = panel, CloseButtonText = Loc.T("Chiudi") });
        }

        /// <summary>Finestra di sola lettura con una frase di spiegazione sopra e il testo in carattere a spaziatura fissa.</summary>
        static (StackPanel panel, TextBox box) ReadOnlyPanel(string intro, string text, double height)
        {
            // AcceptsReturn va impostato PRIMA del testo: una casella a riga singola taglia il testo alla prima riga
            var box = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, Height = height, Width = 460, FontFamily = new FontFamily("Consolas"), FontSize = 12 };
            box.Text = text;
            ScrollViewer.SetHorizontalScrollBarVisibility(box, ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75, Width = 460 });
            panel.Children.Add(box);
            return (panel, box);
        }

        // Con la diagnostica spenta "Apri" è disattivata e la voce accanto diventa "Attiva"
        void UpdateDiagToggle()
        {
            bool off = user != null && user.DiagOff;
            DiagToggle.Text = Loc.T(off ? "Attiva" : "Disattiva");
            DiagOpen.IsEnabled = !off;
        }

        async void DiagToggle_Click(object s, RoutedEventArgs e)
        {
            user.DiagOff = !user.DiagOff;
            if (user.DiagOff) { eventLog.Clear(); keyEvents = 0; padKeyEvents = 0; lastKey = "-"; }
            UpdateDiagToggle();
            await SaveUser();
        }

        async void Diag_Click(object s, RoutedEventArgs e)
        {
            var (panel, box) = ReadOnlyPanel(Loc.T("Mostra cosa ha trovato GameShelf per ogni client e se riceve tastiera e controller. Se manca qualcosa, premi Copia o Salva e invia il testo."), BuildDiagText(), 340);

            var live = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            live.Tick += (s2, e2) =>
            {
                // Il testo si sostituisce solo se è cambiato e la posizione di scorrimento resta dov'è
                var text = BuildDiagText();
                if (text == box.Text) return;
                var sv = FindScroller(box);
                double v = sv?.VerticalOffset ?? 0, h = sv?.HorizontalOffset ?? 0;
                box.Text = text;
                box.UpdateLayout();
                sv?.ChangeView(h, v, null, true);
            };
            live.Start();

            var dialog = new ContentDialog { Title = Loc.T("Diagnostica"), Content = panel, PrimaryButtonText = Loc.T("Copia"), SecondaryButtonText = Loc.T("Salva"), CloseButtonText = Loc.T("Chiudi") };
            var result = await ShowModal(dialog);
            live.Stop();
            if (result == ContentDialogResult.Primary) await CopyTextAsync(BuildDiagText());
            else if (result == ContentDialogResult.Secondary) await SaveDiagAsync();
        }

        static bool IsInside(DependencyObject d, DependencyObject container)
        {
            for (; d != null; d = VisualTreeHelper.GetParent(d))
                if (ReferenceEquals(d, container)) return true;
            return false;
        }

        static ScrollViewer FindScroller(DependencyObject d)
        {
            for (int i = 0, n = VisualTreeHelper.GetChildrenCount(d); i < n; i++)
            {
                var c = VisualTreeHelper.GetChild(d, i);
                var found = c as ScrollViewer ?? FindScroller(c);
                if (found != null) return found;
            }
            return null;
        }

        // Con un controller collegato (o alla prima pressione di un tasto) la selezione parte dal primo gioco
        async void EnsureFocus(bool select = false)
        {
            await Task.Delay(200);
            if (SizePanel.Visibility != Visibility.Visible) Shelf.Focus(FocusState.Programmatic); // senza un elemento con focus la Game Bar tiene per sé tasti e D-pad
            if (sel < 0 && items.Count > 0 && (select || Gamepad.Gamepads.Count > 0)) Select(0); // entrando nel widget da tastiera o controller parte dal primo gioco
        }

        void ApplyView()
        {
            Loc.Lang = user.Lang == "it" || user.Lang == "en" ? user.Lang : Loc.DefaultLang();
            if (user.BadgeCorner != "tr" && user.BadgeCorner != "bl" && user.BadgeCorner != "br" && user.BadgeCorner != "none") user.BadgeCorner = "tl";
            user.TileScale = ClampScale(user.TileScale <= 0 ? 1.0 : user.TileScale);
            if (user.Format != "horizontal" && user.Format != "square") user.Format = "vertical";
            ViewState.User = user;
            ViewState.Scale = user.TileScale;
            ViewState.Format = user.Format;
        }

        bool On(string source) => source == "manual" || !user.Sources.TryGetValue(source, out var v) || v;

        Task SaveUser() => Store.SaveAsync("user.json", user);

        // ---------------------------------------------------- lista
        void Rebuild()
        {
            var list = cache.Where(g => On(g.Source)).Concat(user.Manual)
                .GroupBy(g => g.Id).Select(x => x.First())
                .Where(g => user.ShowHidden || !user.Hidden.Contains(g.Id))
                .OrderByDescending(g => user.Recent.TryGetValue(g.Id, out var t) ? t : 0L)
                .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                .Select(g =>
                {
                    if (!vms.TryGetValue(g.Id, out var vm)) vms[g.Id] = vm = new GameVM(g);
                    return vm;
                })
                .ToList();

            string keepId = sel >= 0 && sel < items.Count ? items[sel].G.Id : null;
            items = list;
            foreach (var v in vms.Values) v.Selected = false;
            sel = keepId == null ? -1 : items.FindIndex(x => x.G.Id == keepId);
            if (sel >= 0) items[sel].Selected = true;

            Shelf.ItemsSource = list;
            if (!scanning) Status.Text = "";
        }

        void Shelf_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs a)
        {
            var c = a.ItemContainer as GridViewItem;
            if (c == null) return;

            if (!(c.Tag is TileState)) // una sola volta per contenitore
            {
                var st = new TileState();
                c.Tag = st;
                c.GotFocus += (s, e) => UpdateTile(c);
                c.LostFocus += (s, e) => UpdateTile(c);
                c.PointerEntered += (s, e) => { st.Hover = true; UpdateTile(c); };
                c.PointerExited += (s, e) => { st.Hover = false; UpdateTile(c); };
            }

            if (!a.InRecycleQueue && a.Item is GameVM vm)
            {
                AttachMenu(c, vm);
                _ = vm.EnsureImageAsync();
            }
            UpdateTile(c);
        }

        // Bordo di selezione con focus (tastiera/controller); con la copertina il titolo compare con focus o mouse.
        void UpdateTile(GridViewItem c)
        {
            var root = c.ContentTemplateRoot as FrameworkElement;
            var vm = c.Content as GameVM;
            if (vm == null) return;
            if (root == null)
            {
                // il modello della tessera non è ancora pronto (succede alla riapertura della Game Bar): riprova subito dopo
                if (c.Tag is TileState pending && pending.Retries++ < 8)
                    _ = Dispatcher.RunAsync(CoreDispatcherPriority.Low, () => UpdateTile(c));
                return;
            }
            if (c.Tag is TileState ready) ready.Retries = 0;

            bool focused = vm.Selected;
            bool hover = (c.Tag as TileState)?.Hover ?? false;

            if (root.FindName("FocusRing") is UIElement ring)
                ring.Visibility = focused ? Visibility.Visible : Visibility.Collapsed;
            if (root.FindName("GifImage") is Image gif)
            {
                // la GIF anima la copertina (che da ferma mostra già il suo primo fotogramma) solo su selezione, mouse o "sempre attive"
                bool play = (focused || hover || user.AlwaysAnimate) && vm.HasGif;
                if (play && gif.Source == null) gif.Source = new BitmapImage(vm.GifUri) { DecodePixelWidth = (int)Math.Ceiling(vm.TileWidth * 1.5) };
                else if (!play && gif.Source != null) gif.Source = null;
                gif.Visibility = play ? Visibility.Visible : Visibility.Collapsed;
            }
            if (c.Tag is TileState st && root.FindName("FxHost") is FrameworkElement host && root.FindName("ArtImage") is FrameworkElement art)
            {
                // l'effetto esiste solo mentre il gioco è selezionato (o sotto il mouse), a meno che l'utente voglia le animazioni sempre
                if (!st.Hooked) // se la tessera cambia dimensione (avvio, resize), l'effetto riparte con la misura giusta
                {
                    st.Hooked = true;
                    host.SizeChanged += (o, a) => { if (st.Fx != null) { Effects.Stop(art, host); st.Fx = null; } UpdateTile(c); };
                }
                string want = focused || hover || user.AlwaysAnimate ? EffectFor(vm.G.Id) : null;
                if (want != st.Fx)
                {
                    if (st.Fx != null) Effects.Stop(art, host);
                    st.Fx = want != null && Effects.Start(root, art, host, want) ? want : null;
                }
            }
            if (root.FindName("TitleBar") is UIElement bar)
                bar.Visibility = (!vm.HasArt || (!user.HideNames && (focused || hover))) ? Visibility.Visible : Visibility.Collapsed;
        }

        // ---------------------------------------------------- scansione
        async Task RescanAsync()
        {
            if (scanning) return;
            scanning = true;
            Busy.IsActive = true;
            Status.Text = Loc.T("Scansione in corso…");

            var found = new List<Game>();
            var errors = new List<string>();

            var helperSources = new[] { "steam", "epic", "gog", "ubisoft", "ea" }.Where(On).ToArray();
            if (helperSources.Length > 0)
            {
                try
                {
                    var r = await HelperBridge.SendAsync(new { cmd = "scan", sources = helperSources });
                    if (r["error"] != null) throw new Exception((string)r["error"]);
                    found.AddRange(r["games"].ToObject<List<Game>>());
                    lastDiag = r["diag"]?.ToObject<List<string>>() ?? new List<string>();
                    lastScanFailed = false;
                }
                catch (Exception ex)
                {
                    lastScanFailed = true;
                    lastDiag = new List<string> { Loc.F("helper non raggiungibile: {0}", ex.Message) };
                    errors.Add("helper: " + ex.Message);
                    found.AddRange(cache.Where(g => g.Source != "xbox")); // tieni la cache precedente
                }
            }

            if (On("xbox"))
            {
                try { found.AddRange(await XboxScanner.ScanAsync()); }
                catch (Exception ex)
                {
                    errors.Add("xbox: " + ex.Message);
                    found.AddRange(cache.Where(g => g.Source == "xbox"));
                }
            }

            // Epic: dove il nome viene solo dalla cartella chiedo il titolo ufficiale al catalogo (una volta, poi resta salvato)
            bool titlesChanged = false;
            foreach (var g in found.Where(x => x.Source == "epic" && x.GuessedName))
            {
                if (!user.Titles.TryGetValue(g.Id, out var title))
                {
                    title = await Covers.EpicTitleAsync(g);
                    if (title != null) { user.Titles[g.Id] = title; titlesChanged = true; }
                }
                if (!string.IsNullOrEmpty(title)) g.Name = title;
            }
            if (titlesChanged) await SaveUser();

            cache = found;
            await Store.SaveAsync("games.json", found);

            // Giochi disinstallati o rimossi: via anche le loro copertine e icone in cache
            if (errors.Count == 0 && !lastScanFailed)
            {
                var keep = found.Select(g => g.Id).Concat(user.Manual.Select(g => g.Id)).ToList();
                await Covers.PruneAsync(keep, src => src == "manual" || On(src));
                bool Gone(string id) => !keep.Contains(id) && (id.StartsWith("manual:") || On(id.Split(':')[0]));
                var stale = user.Gifs.Where(Gone).ToList();
                foreach (var id in stale) { user.Gifs.Remove(id); await Store.DeleteGifAsync(id); }
                var staleFx = user.Effects.Keys.Where(Gone).ToList();
                foreach (var id in staleFx) user.Effects.Remove(id);
                if (stale.Count > 0 || staleFx.Count > 0) await SaveUser();
            }

            scanning = false;
            Busy.IsActive = false;
            Rebuild();
            Status.Text = errors.Count > 0 ? string.Join("; ", errors) : "";

            // Al primo avvio l'helper può metterci un po': riprovo da solo
            if (lastScanFailed && ++scanRetries <= 5)
            {
                Status.Text = Loc.T("Avvio del servizio di scansione…");
                await Task.Delay(1500);
                await RescanAsync();
            }
            else if (!lastScanFailed) scanRetries = 0;
        }

        async void ClearCache_Click(object s, RoutedEventArgs e)
        {
            var dialog = new ContentDialog
            {
                Title = Loc.T("Svuota cache"),
                Content = new TextBlock { TextWrapping = TextWrapping.Wrap, MaxWidth = 360, Text = Loc.T("Elimina tutte le copertine e le icone salvate. Si riscaricano quando servono. Le copertine scelte da file andranno scelte di nuovo.") },
                PrimaryButtonText = Loc.T("Svuota"),
                CloseButtonText = Loc.T("Annulla"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await ShowModal(dialog) != ContentDialogResult.Primary) return;
            await Covers.ClearAllAsync();
            vms.Clear();
            Rebuild();
            Status.Text = Loc.T("Cache svuotata");
        }

        // Giochi aggiunti a mano <-> file di testo: una riga per gioco, campi separati da " | "
        const string ManualHeader = "# GameShelf - giochi aggiunti a mano\r\n# Una riga per gioco: Nome | Percorso o URL | Argomenti\r\n# Gli argomenti sono facoltativi. Le righe che iniziano con # sono ignorate.\r\n";

        async void ExportManual_Click(object s, RoutedEventArgs e)
        {
            try
            {
                var sb = new System.Text.StringBuilder(Loc.T(ManualHeader));
                string clean(string t) => (t ?? "").Replace("|", "/").Replace("\r", " ").Replace("\n", " ").Trim();
                foreach (var g in user.Manual)
                    sb.Append(clean(g.Name)).Append(" | ").Append(clean(g.Target)).Append(" | ").Append(clean(g.Args)).Append("\r\n");
                var r = await HelperBridge.SendAsync(new { cmd = "savetext", name = "GameShelf-giochi.txt", text = sb.ToString() });
                var path = (string)r["path"];
                Status.Text = string.IsNullOrEmpty(path) ? "" : Loc.F("{0} giochi esportati", user.Manual.Count);
            }
            catch (Exception ex) { Status.Text = Loc.F("Esportazione non riuscita: {0}", ex.Message); }
        }

        async void ImportManual_Click(object s, RoutedEventArgs e)
        {
            try
            {
                var r = await HelperBridge.SendAsync(new { cmd = "opentext" });
                var text = (string)r["text"];
                if (string.IsNullOrEmpty(text)) return;

                int added = 0, updated = 0;
                foreach (var raw in text.Split('\n'))
                {
                    var line = raw.Trim();
                    if (line.Length == 0 || line.StartsWith("#")) continue;
                    var p = line.Split('|').Select(x => x.Trim().Trim('"')).ToArray();
                    if (p.Length < 2 || p[1].Length == 0) continue;
                    string target = p[1], args = p.Length > 2 ? p[2] : "";
                    string name = p[0].Length > 0 ? p[0] : System.IO.Path.GetFileNameWithoutExtension(target);
                    bool isUri = Regex.IsMatch(target, @"^[a-zA-Z][a-zA-Z0-9+.\-]+://");

                    var existing = user.Manual.FirstOrDefault(x => string.Equals(x.Target, target, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Args ?? "", args, StringComparison.OrdinalIgnoreCase));
                    var game = new Game
                    {
                        Id = existing?.Id ?? "manual:" + Guid.NewGuid().ToString("N"),
                        Name = name, Source = "manual", Kind = isUri ? "uri" : "exe",
                        Target = target, Args = args, IconPath = isUri ? null : target
                    };
                    user.Manual.RemoveAll(x => x.Id == game.Id);
                    user.Manual.Add(game);
                    vms.Remove(game.Id);
                    if (existing == null) added++; else updated++;
                }
                await SaveUser();
                Rebuild();
                Status.Text = Loc.F("{0} giochi aggiunti, {1} aggiornati", added, updated);
            }
            catch (Exception ex) { Status.Text = Loc.F("Importazione non riuscita: {0}", ex.Message); }
        }

        async void Refresh_Click(object s, RoutedEventArgs e)
        {
            await Covers.ClearMissesAsync();
            vms.Clear(); // riprova anche le copertine mancanti
            await RescanAsync();
        }

        // ----------------------------------------------------------- avvio gioco
        async void Shelf_ItemClick(object s, ItemClickEventArgs e) => await LaunchAsync((GameVM)e.ClickedItem);

        async Task LaunchAsync(GameVM vm)
        {
            var g = vm.G;
            Status.Text = Loc.F("Avvio di {0}…", g.Name);
            try
            {
                if (g.Kind == "xbox")
                    await XboxScanner.LaunchAsync(g.Target);
                else
                {
                    var r = await HelperBridge.SendAsync(new { cmd = "launch", kind = g.Kind, target = g.Target, args = g.Args, workDir = g.WorkDir });
                    if (r["error"] != null) throw new Exception((string)r["error"]);
                }
                user.Recent[g.Id] = DateTime.UtcNow.Ticks;
                await SaveUser();
                Status.Text = Loc.F("{0} avviato", g.Name);
            }
            catch (Exception ex)
            {
                Status.Text = Loc.F("Impossibile avviare {0}: {1}", g.Name, ex.Message);
            }
        }

        // ------------------------------------------- menu del tile (clic destro, pressione lunga, tasto X del controller)
        void AttachMenu(GridViewItem c, GameVM vm)
        {
            var menu = new MenuFlyout();
            menu.Opening += (s, e) => BuildGameMenu(menu, vm);
            menu.Opened += (s, e) => modal++;
            menu.Closed += (s, e) => modal = Math.Max(0, modal - 1);
            c.ContextFlyout = menu;
        }

        void BuildGameMenu(MenuFlyout menu, GameVM vm)
        {
            var g = vm.G;
            menu.Items.Clear();
            void Add(string text, Action action)
            {
                var item = new MenuFlyoutItem { Text = text };
                item.Click += (s, e) => action();
                menu.Items.Add(item);
            }

            Add(Loc.T("Avvia"), async () => await LaunchAsync(vm));
            Add(Loc.T("Cambia copertina"), async () => await PickCoverAsync(g));
            Add(Loc.T("Animazione GIF"), async () => await PickGifAsync(g));

            var fx = new MenuFlyoutSubItem { Text = Loc.T("Effetto") };
            string current = user.Effects.TryGetValue(g.Id, out var cur) ? cur : "";
            foreach (var (key, label) in new[] { ("", "Predefinito"), ("none", "Nessuno"), ("shine", "Riflesso"), ("zoom", "Zoom lento"), ("breath", "Respiro"), ("fog", "Nebbia"), ("embers", "Brace"), ("flare", "Flare"), ("particles", "Particelle"), ("rain", "Pioggia"), ("lightning", "Fulmini"), ("wind", "Vento") })
            {
                var choice = new ToggleMenuFlyoutItem { Text = Loc.T(label), IsChecked = current == key };
                choice.Click += (s, e) => SetEffect(g, key);
                fx.Items.Add(choice);
            }
            menu.Items.Add(fx);
            if (user.Gifs.Contains(g.Id))
                Add(Loc.T("Rimuovi animazione"), async () =>
                {
                    user.Gifs.Remove(g.Id);
                    await Store.DeleteGifAsync(g.Id);
                    await SaveUser();
                    vms.Remove(g.Id);
                    Rebuild();
                });

            bool hidden = user.Hidden.Contains(g.Id);
            Add(Loc.T(hidden ? "Mostra nella libreria" : "Nascondi"), async () =>
            {
                if (hidden) user.Hidden.Remove(g.Id); else user.Hidden.Add(g.Id);
                await SaveUser();
                Rebuild();
            });

            if (g.Source == "manual")
            {
                Add(Loc.T("Modifica"), async () => await EditAsync(g));
                Add(Loc.T("Rimuovi"), async () =>
                {
                    user.Manual.RemoveAll(x => x.Id == g.Id);
                    if (user.Gifs.Remove(g.Id)) await Store.DeleteGifAsync(g.Id);
                    user.Effects.Remove(g.Id);
                    vms.Remove(g.Id);
                    await SaveUser();
                    Rebuild();
                });
            }
        }

        // ---------------------------------------------------- dimensione e formato
        Slider winWSlider, winHSlider;
        TextBlock winWLabel, winHLabel;
        bool winDirty;

        public const double MinWinW = 320, MinWinH = 240, MaxWinW = 7680, MaxWinH = 4320;   // limiti dichiarati (devono coincidere con manifest e App.xaml.cs)
        // Massimo di partenza dei cursori: lo schermo in pixel logici (la Game Bar poi può limitarlo ancora, e lo misuriamo)
        static double ScreenDip(bool width, double fallback)
        {
            try
            {
                var d = DisplayInformation.GetForCurrentView();
                double scale = Math.Max(100, (double)(int)d.ResolutionScale) / 100.0;
                double v = (width ? d.ScreenWidthInRawPixels : d.ScreenHeightInRawPixels) / scale;
                return v > MinWinW ? v : fallback;
            }
            catch { return fallback; }
        }
        static double StartMaxW() { return Math.Min(MaxWinW, Math.Floor(ScreenDip(true, MaxWinW) / 10) * 10); }
        static double StartMaxH() { return Math.Min(MaxWinH, Math.Floor(ScreenDip(false, MaxWinH) / 10) * 10); }

        string resizeInfo = "";   // esito dell'ultimo ridimensionamento (visibile in Diagnostica)

        /// <summary>
        /// Chiede alla Game Bar la nuova misura. Se la rifiuta (la Game Bar ha un suo limite, legato allo schermo), cerco con poche prove
        /// la misura più grande che accetta e la uso come massimo del cursore, così non ci si illude di poter andare oltre.
        /// Succede solo quando l'utente rilascia il cursore.
        /// </summary>
        async void CommitWindowSize()
        {
            if (!winDirty) return;
            winDirty = false;
            var w = MyWidget;
            if (w == null) return;
            double reqW = winWSlider.Value, reqH = winHSlider.Value, curW = Math.Round(ActualWidth), curH = Math.Round(ActualHeight);
            try
            {
                // La Game Bar risponde "true" anche quando poi limita la finestra da sola: conta la misura realmente ottenuta
                var got = await Probe(w, reqW, reqH);
                bool okW = got.Width >= reqW - 8 || reqW <= curW + 5, okH = got.Height >= reqH - 8 || reqH <= curH + 5;
                if (okW && okH)
                {
                    resizeInfo = Loc.F("richiesta {0}x{1}: accettata", (int)reqW, (int)reqH);
                    return;
                }

                double bestW = got.Width, bestH = got.Height;
                // Se non è cambiato nulla in quella direzione non so ancora dove sia il limite: lo cerco con poche prove
                if (!okW && bestW <= curW + 8) bestW = await LargestAccepted(w, curW, reqW, bestH, true);
                if (!okH && bestH <= curH + 8) bestH = await LargestAccepted(w, curH, reqH, bestW, false);
                await Probe(w, bestW, bestH);
                syncing = true;
                if (!okW) winWSlider.Maximum = Math.Max(winWSlider.Minimum + 10, bestW);
                if (!okH) winHSlider.Maximum = Math.Max(winHSlider.Minimum + 10, bestH);
                winWSlider.Value = Math.Min(winWSlider.Maximum, bestW); winHSlider.Value = Math.Min(winHSlider.Maximum, bestH);
                winWLabel.Text = Loc.F("Larghezza finestra  {0}", (int)winWSlider.Value);
                winHLabel.Text = Loc.F("Altezza finestra  {0}", (int)winHSlider.Value);
                syncing = false;
                resizeInfo = Loc.F("richiesta {0}x{1}: limitata dalla Game Bar, massimo ottenuto {2}x{3}", (int)reqW, (int)reqH, (int)bestW, (int)bestH);
            }
            catch (Exception ex) { syncing = false; resizeInfo = Loc.F("richiesta {0}x{1}: errore {2}", (int)reqW, (int)reqH, ex.Message); }
        }

        /// <summary>Chiede la misura e, dopo un attimo, legge quella che la finestra ha davvero.</summary>
        async Task<Size> Probe(XboxGameBarWidget w, double rw, double rh)
        {
            try { await w.TryResizeWindowAsync(new Size(rw, rh)); } catch { }
            await Task.Delay(250);
            return new Size(Math.Round(ActualWidth), Math.Round(ActualHeight));
        }

        /// <summary>Ricerca binaria (5 prove) del valore più alto ottenuto tra uno noto valido (lo) e uno non ottenuto (hi).</summary>
        async Task<double> LargestAccepted(XboxGameBarWidget w, double lo, double hi, double other, bool width)
        {
            for (int i = 0; i < 5 && hi - lo > 10; i++)
            {
                double mid = Math.Round((lo + hi) / 2 / 10) * 10;
                if (mid <= lo || mid >= hi) break;
                var g = width ? await Probe(w, mid, other) : await Probe(w, other, mid);
                double v = width ? g.Width : g.Height;
                if (v >= mid - 8) lo = mid; else hi = mid;
            }
            return lo;
        }

        void BuildSizeFlyout()
        {
            sizeLabel = new TextBlock { FontSize = 13 };
            sizeSlider = new Slider { Minimum = MinScale * 100, Maximum = MaxScale * 100, StepFrequency = 1, Width = 280 };
            sizeSlider.ValueChanged += (s, e) => { if (!syncing) SetScale(e.NewValue / 100.0); };

            winWLabel = new TextBlock { FontSize = 13 };
            winWSlider = new Slider { Minimum = MinWinW, Maximum = StartMaxW(), StepFrequency = 10, Width = 280 };
            winHLabel = new TextBlock { FontSize = 13 };
            winHSlider = new Slider { Minimum = MinWinH, Maximum = StartMaxH(), StepFrequency = 10, Width = 280 };
            // Cambio solo le etichette mentre trascini; la finestra si ridimensiona quando rilasci
            winWSlider.ValueChanged += (s, e) => { if (!syncing) { winWLabel.Text = Loc.F("Larghezza finestra  {0}", (int)e.NewValue); winDirty = true; } };
            winHSlider.ValueChanged += (s, e) => { if (!syncing) { winHLabel.Text = Loc.F("Altezza finestra  {0}", (int)e.NewValue); winDirty = true; } };
            foreach (var sl in new[] { winWSlider, winHSlider })
            {
                sl.AddHandler(UIElement.PointerReleasedEvent, new PointerEventHandler((s, e) => CommitWindowSize()), true);
                sl.AddHandler(UIElement.PointerCanceledEvent, new PointerEventHandler((s, e) => CommitWindowSize()), true);
                sl.AddHandler(UIElement.PointerCaptureLostEvent, new PointerEventHandler((s, e) => CommitWindowSize()), true);
                sl.AddHandler(UIElement.KeyUpEvent, new KeyEventHandler((s, e) => CommitWindowSize()), true);
            }

            // Controller: A "aggancia" lo slider, poi sinistra/destra spostano di poco e su/giù di molto; senza riquadro di selezione
            Tune(sizeSlider, sizeLabel, 1, 10);
            Tune(winWSlider, winWLabel, 10, 50);
            Tune(winHSlider, winHLabel, 10, 50);

            var reset = new Button { Content = Loc.T("Icone predefinite") };
            reset.Click += (s, e) => SetScale(1.0);
            var done = new Button { Content = Loc.T("Fatto"), HorizontalAlignment = HorizontalAlignment.Right };
            done.Click += (s, e) => CloseSizePanel();
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Margin = new Thickness(0, 6, 0, 0) };
            buttons.Children.Add(reset); buttons.Children.Add(done);

            var panel = new StackPanel { Spacing = 6 };
            panel.Children.Add(sizeLabel); panel.Children.Add(sizeSlider);
            if (MyWidget != null)
            {
                winWLabel.Margin = new Thickness(0, 6, 0, 0);
                panel.Children.Add(winWLabel); panel.Children.Add(winWSlider);
                panel.Children.Add(winHLabel); panel.Children.Add(winHSlider);
            }
            panel.Children.Add(buttons);
            SoftFocus(reset); SoftFocus(done);
            SizePanel.Child = panel;
        }

        /// <summary>Slider usabile col controller: evidenzia l'etichetta invece del riquadro e, quando è agganciato (A), sinistra/destra = passo piccolo, su/giù = passo grande.</summary>
        static void Tune(Slider sl, TextBlock label, double small, double large)
        {
            sl.IsFocusEngagementEnabled = true;
            sl.UseSystemFocusVisuals = false;
            sl.FocusVisualPrimaryThickness = new Thickness(0);
            sl.FocusVisualSecondaryThickness = new Thickness(0);
            label.Opacity = 0.6;
            sl.GotFocus += (s, e) => { label.Opacity = 1; label.FontWeight = FontWeights.Bold; label.Foreground = Accent(); };
            sl.LostFocus += (s, e) => { label.Opacity = 0.6; label.FontWeight = FontWeights.Normal; label.ClearValue(TextBlock.ForegroundProperty); };
            sl.PreviewKeyDown += (s, e) =>
            {
                if (!sl.IsFocusEngaged) return;
                double d;
                switch (e.Key)
                {
                    case VirtualKey.Left: case VirtualKey.GamepadDPadLeft: case VirtualKey.GamepadLeftThumbstickLeft: d = -small; break;
                    case VirtualKey.Right: case VirtualKey.GamepadDPadRight: case VirtualKey.GamepadLeftThumbstickRight: d = small; break;
                    case VirtualKey.Up: case VirtualKey.GamepadDPadUp: case VirtualKey.GamepadLeftThumbstickUp: d = large; break;
                    case VirtualKey.Down: case VirtualKey.GamepadDPadDown: case VirtualKey.GamepadLeftThumbstickDown: d = -large; break;
                    default: return;
                }
                sl.Value = Math.Max(sl.Minimum, Math.Min(sl.Maximum, sl.Value + d));
                e.Handled = true;
            };
        }

        /// <summary>Pulsante con selezione ben visibile (colore d'accento) al posto del riquadro bianco di sistema.</summary>
        static void SoftFocus(Button b)
        {
            b.UseSystemFocusVisuals = false;
            b.FocusVisualPrimaryThickness = new Thickness(0);
            b.FocusVisualSecondaryThickness = new Thickness(0);
            b.GotFocus += (s, e) => { b.Background = Accent(); b.Foreground = new SolidColorBrush(Colors.White); };
            b.LostFocus += (s, e) => { b.ClearValue(Control.BackgroundProperty); b.ClearValue(Control.ForegroundProperty); };
        }

        static SolidColorBrush Accent() => new SolidColorBrush((Color)Application.Current.Resources["SystemAccentColor"]);

        void SyncSlider()
        {
            syncing = true;
            sizeSlider.Value = Math.Round(user.TileScale * 100);
            sizeLabel.Text = Loc.F("Dimensione icone  {0}%", Math.Round(user.TileScale * 100));
            winWSlider.Value = Math.Max(winWSlider.Minimum, Math.Min(winWSlider.Maximum, Math.Round(ActualWidth / 10) * 10));
            winHSlider.Value = Math.Max(winHSlider.Minimum, Math.Min(winHSlider.Maximum, Math.Round(ActualHeight / 10) * 10));
            winWLabel.Text = Loc.F("Larghezza finestra  {0}", (int)winWSlider.Value);
            winHLabel.Text = Loc.F("Altezza finestra  {0}", (int)winHSlider.Value);
            syncing = false;
        }

        async void Size_Click(object s, RoutedEventArgs e)
        {
            await Task.Delay(80); // lascia chiudere il menu
            if (SizePanel.Visibility == Visibility.Visible) { CloseSizePanel(); return; }
            SyncSlider();
            SizePanel.Visibility = Visibility.Visible;
            sizeSlider.Focus(FocusState.Programmatic);
        }

        void CloseSizePanel()
        {
            SizePanel.Visibility = Visibility.Collapsed;
            Shelf.Focus(FocusState.Programmatic); // riporta l'input sulla libreria
        }

        void SetScale(double scale)
        {
            scale = ClampScale(Math.Round(scale, 2));
            if (Math.Abs(scale - user.TileScale) < 0.001) return;

            user.TileScale = scale;
            ViewState.Scale = scale;
            foreach (var vm in vms.Values) vm.RaiseSize();
            if (SizePanel.Visibility == Visibility.Visible) SyncSlider();
            ScheduleResize();
        }

        void Zoom(double delta) => SetScale(user.TileScale + delta);

        // Ctrl + rotellina del mouse
        void Shelf_PointerWheelChanged(object s, PointerRoutedEventArgs e)
        {
            var ctrl = Window.Current.CoreWindow.GetKeyState(VirtualKey.Control);
            if ((ctrl & CoreVirtualKeyStates.Down) != CoreVirtualKeyStates.Down) return;
            Zoom(e.GetCurrentPoint(Shelf).Properties.MouseWheelDelta > 0 ? 0.05 : -0.05);
            e.Handled = true;
        }

        async void Format_Click(object s, RoutedEventArgs e)
        {
            user.Format = (string)((FrameworkElement)s).Tag;
            ViewState.Format = user.Format;
            vms.Clear(); // le tessere vanno ricreate: cambiano dimensioni e copertine
            await SaveUser();
            Rebuild();
            ScheduleResize();
        }

        void ScheduleResize()
        {
            resizeTimer.Stop();
            resizeTimer.Start();
        }

        async void ResizeTimer_Tick(object sender, object e)
        {
            resizeTimer.Stop();
            if (profileKey != null && DisplayKey() != profileKey) { CheckProfile(); return; } // lo schermo è cambiato: la misura attuale non è del vecchio profilo
            SaveProfile();
            await SaveUser();
        }

        // ---- profili per schermo e risoluzione (utile sugli handheld che cambiano risoluzione o si collegano a un monitor)
        string profileKey;
        DateTime settled = DateTime.MaxValue; // la misura della finestra si memorizza solo dopo che si è assestata

        static string DisplayKey()
        {
            try
            {
                // Larghezza e altezza ordinate (gli handheld cambiano orientamento), scala di Windows e diagonale arrotondata
                var d = DisplayInformation.GetForCurrentView();
                var diag = d.DiagonalSizeInInches;
                uint w = d.ScreenWidthInRawPixels, h = d.ScreenHeightInRawPixels;
                return Math.Max(w, h) + "x" + Math.Min(w, h) + "@" + (int)d.ResolutionScale + (diag.HasValue ? "/" + Math.Round(diag.Value) : "");
            }
            catch { return "default"; }
        }

        async void CheckProfile()
        {
            var key = DisplayKey();
            if (key == profileKey) return;
            profileKey = key;
            settled = DateTime.UtcNow.AddSeconds(4);
            if (winWSlider != null) { winWSlider.Maximum = StartMaxW(); winHSlider.Maximum = StartMaxH(); } // altro schermo: il limite si ricalcola

            if (!user.Profiles.TryGetValue(key, out var p))
            {
                // Schermo nuovo: parte dall'aspetto attuale e la misura della finestra si memorizza appena si è assestata
                user.Profiles[key] = new Profile { Scale = user.TileScale };
                await Task.Delay(4500);
                ScheduleResize();
                return;
            }

            SetScale(p.Scale);
            var w = MyWidget;
            if (w == null || p.W < 100 || p.H < 100) return;
            for (int i = 0; i < 2; i++) // la Game Bar a volte non è ancora pronta: riprovo una volta
            {
                await Task.Delay(i == 0 ? 600 : 1500);
                try { if (await w.TryResizeWindowAsync(new Size(p.W, p.H))) break; } catch { }
            }
        }

        void SaveProfile()
        {
            if (profileKey == null) return;
            if (!user.Profiles.TryGetValue(profileKey, out var p)) user.Profiles[profileKey] = p = new Profile();
            p.Scale = user.TileScale;
            if (DateTime.UtcNow > settled && MyWidget != null && ActualWidth >= 100 && ActualHeight >= 100)
            {
                p.W = Math.Round(ActualWidth);
                p.H = Math.Round(ActualHeight);
            }
        }

        // ---- tastiera e controller
        // La selezione è gestita da GameShelf (non dal focus XAML, che dentro la Game Bar non arriva in modo affidabile):
        // i tasti arrivano da tre strade (acceleratori della finestra, tasti della pagina, lettura diretta del gamepad).
        static FocusNavigationDirection? DirectionFor(VirtualKey k)
        {
            switch (k)
            {
                case VirtualKey.Left:
                case VirtualKey.GamepadDPadLeft:
                case VirtualKey.GamepadLeftThumbstickLeft: return FocusNavigationDirection.Left;
                case VirtualKey.Right:
                case VirtualKey.GamepadDPadRight:
                case VirtualKey.GamepadLeftThumbstickRight: return FocusNavigationDirection.Right;
                case VirtualKey.Up:
                case VirtualKey.GamepadDPadUp:
                case VirtualKey.GamepadLeftThumbstickUp: return FocusNavigationDirection.Up;
                case VirtualKey.Down:
                case VirtualKey.GamepadDPadDown:
                case VirtualKey.GamepadLeftThumbstickDown: return FocusNavigationDirection.Down;
                default: return null;
            }
        }

        static bool IsPadKey(VirtualKey k) => k >= VirtualKey.GamepadA && k <= VirtualKey.GamepadRightThumbstickLeft;

        /// <summary>Il widget Game Bar, solo se questa pagina vive nella finestra del widget (non in quella desktop).</summary>
        static XboxGameBarWidget MyWidget =>
            ReferenceEquals(Windows.ApplicationModel.Core.CoreApplication.GetCurrentView(), App.WidgetView) ? App.Widget : null;

        int lastCols = 1;
        string colsInfo = "-";

        int Columns()
        {
            double slot = ViewState.TileW + 10; // tile + margine del contenitore

            // 1) dalla larghezza del pannello
            var panel = Shelf.ItemsPanelRoot as FrameworkElement;
            int byWidth = panel == null ? 1 : Math.Max(1, (int)Math.Floor((panel.ActualWidth + 1) / slot));

            // 2) dalle posizioni reali dei tile: quanti stanno sulla prima riga
            int byPos = 0; double y0 = 0;
            try
            {
                for (int i = 0; i < items.Count; i++)
                {
                    var c = Shelf.ContainerFromIndex(i) as FrameworkElement;
                    if (c == null) break;
                    double y = c.TransformToVisual(Shelf).TransformPoint(new Point(0, 0)).Y;
                    if (i == 0) y0 = y;
                    if (Math.Abs(y - y0) > 2) break;
                    byPos++;
                }
            }
            catch { }

            lastCols = Math.Max(1, Math.Max(byWidth, byPos));
            colsInfo = lastCols + " (da larghezza " + byWidth + ", da posizioni " + byPos + ", pannello " + (panel == null ? 0 : (int)panel.ActualWidth) + " px, tile " + (int)slot + " px)";
            return lastCols;
        }

        void Select(int index)
        {
            if (items.Count == 0) return;
            index = Math.Max(0, Math.Min(items.Count - 1, index));
            var old = sel >= 0 && sel < items.Count ? items[sel] : null;
            if (old != null) old.Selected = false;
            sel = index;
            items[sel].Selected = true;

            if (old != null && Shelf.ContainerFromItem(old) is GridViewItem oc) UpdateTile(oc);
            Shelf.ScrollIntoView(items[sel]);
            Shelf.UpdateLayout();
            if (Shelf.ContainerFromItem(items[sel]) is GridViewItem nc) UpdateTile(nc);
        }

        bool MoveSelection(FocusNavigationDirection dir)
        {
            if (items.Count == 0) return false;
            if (sel < 0) { Select(0); return true; }
            int cols = Columns(), next = sel;
            switch (dir)
            {
                case FocusNavigationDirection.Left: if (sel % cols == 0) return false; next = sel - 1; break;
                case FocusNavigationDirection.Right: if (sel % cols == cols - 1 || sel == items.Count - 1) return false; next = sel + 1; break;
                case FocusNavigationDirection.Up: if (sel < cols) return false; next = sel - cols; break;
                case FocusNavigationDirection.Down:
                    if (sel + cols < items.Count) next = sel + cols;
                    else if (sel / cols < (items.Count - 1) / cols) next = items.Count - 1; // ultima riga più corta
                    else return false;
                    break;
            }
            Select(next);
            return true;
        }

        void OpenGameMenu()
        {
            if (sel < 0 || sel >= items.Count) return;
            if (Shelf.ContainerFromItem(items[sel]) is GridViewItem c && c.ContextFlyout != null)
                c.ContextFlyout.ShowAt(c);
        }

        /// <summary>true se il tasto è stato usato da GameShelf.</summary>
        bool HandleKey(VirtualKey key)
        {
            bool trace = !user.DiagOff;
            if (trace) { keyEvents++; lastKey = key.ToString(); if (IsPadKey(key)) padKeyEvents++; }
            var on = FocusManager.GetFocusedElement();
            bool handled = HandleKeyCore(key);
            Log(Loc.F("tasto {0}", key) + (modal > 0 ? Loc.T(" (menu aperto)") : "") + " su " + (on == null ? "nessuno" : on.GetType().Name) + (handled ? " -> gestito" : " -> lasciato"));
            return handled;
        }

        DateTime lastClose = DateTime.MinValue;

        bool HandleKeyCore(VirtualKey key)
        {

            // Menu e finestre aperte: ci pensa XAML
            if (modal > 0) return false;

            // Pannello dimensioni: B/Esc lo chiude, il resto lo gestiscono gli slider
            if (SizePanel.Visibility == Visibility.Visible)
            {
                if (key == VirtualKey.GamepadB || key == VirtualKey.Escape) { CloseSizePanel(); return true; }
                return false;
            }

            // B / Esc: chiudono la Game Bar come negli altri widget (qui la Game Bar non li riceve da sola)
            if (key == VirtualKey.GamepadB || key == VirtualKey.Escape)
            {
                if (DateTime.UtcNow - lastClose > TimeSpan.FromSeconds(1))
                {
                    lastClose = DateTime.UtcNow;
                    _ = HelperBridge.SendAsync(new { cmd = "closebar" });
                }
                return true; // B ed Esc arrivano quasi insieme: ne basta uno
            }

            var dir = DirectionFor(key);
            if (dir != null)
            {
                var focused = FocusManager.GetFocusedElement();
                // Dal pulsante del menu: giù torna ai giochi, le altre direzioni le lascio alla Game Bar
                if (ReferenceEquals(focused, MenuButton))
                {
                    if (dir != FocusNavigationDirection.Down) return false; // su/sinistra/destra: la Game Bar può passare agli altri widget
                    Shelf.Focus(FocusState.Programmatic); Select(sel < 0 ? 0 : sel);
                    return true;
                }
                if (focused == null || focused is Page) Shelf.Focus(FocusState.Programmatic); // focus perso: lo recupero al primo tasto
                if (MoveSelection(dir.Value)) return true;
                // dalla prima riga, "su" porta al pulsante del menu
                if (dir == FocusNavigationDirection.Up && sel >= 0 && sel < lastCols) { MenuButton.Focus(FocusState.Programmatic); return true; }
                return false;
            }

            // Se il focus è su un pulsante o altro controllo (non sulla libreria) ci pensa lui
            var current = FocusManager.GetFocusedElement() as DependencyObject;
            bool controlHasFocus = current is Control && !(current is Page) && !IsInside(current, Shelf);
            switch (key)
            {
                case VirtualKey.GamepadA:
                case VirtualKey.Enter:
                case VirtualKey.Space:
                    if (controlHasFocus || sel < 0 || sel >= items.Count) return false;
                    _ = LaunchAsync(items[sel]);
                    return true;
                case VirtualKey.GamepadX:
                case VirtualKey.GamepadMenu:
                case VirtualKey.Application:
                    OpenGameMenu(); return sel >= 0;
                case VirtualKey.GamepadY:
                    MainMenu.ShowAt(MenuButton); return true;
            }
            return false;
        }

        void Accel(CoreDispatcher sender, AcceleratorKeyEventArgs e)
        {
            if (e.EventType != CoreAcceleratorKeyEventType.KeyDown && e.EventType != CoreAcceleratorKeyEventType.SystemKeyDown) return;
            if (HandleKey(e.VirtualKey)) e.Handled = true;
        }

        // Un clic su una zona vuota dà il focus alla libreria
        void Page_Tapped(object s, TappedRoutedEventArgs e)
        {
            if (SizePanel.Visibility != Visibility.Visible) Shelf.Focus(FocusState.Pointer);
        }

        void Page_PreviewKeyDown(object s, KeyRoutedEventArgs e)
        {
            if (HandleKey(e.Key)) e.Handled = true;
        }

        bool windowActive = true;

        // ---------------------------------------------------- opzioni
        void MainMenu_Opening(object s, object e)
        {
            FmtVertical.IsChecked = user.Format == "vertical";
            FmtHorizontal.IsChecked = user.Format == "horizontal";
            FmtSquare.IsChecked = user.Format == "square";
            MenuSteam.IsChecked = On("steam");
            MenuEpic.IsChecked = On("epic");
            MenuGog.IsChecked = On("gog");
            MenuUbisoft.IsChecked = On("ubisoft");
            MenuEa.IsChecked = On("ea");
            MenuXbox.IsChecked = On("xbox");
            HiddenIcon.Glyph = user.ShowHidden ? "\uE73A" : "\uE739"; // casella spuntata / vuota
            NamesIcon.Glyph = user.HideNames ? "\uE73A" : "\uE739";
            AlwaysIcon.Glyph = user.AlwaysAnimate ? "\uE73A" : "\uE739";
            CornerTl.IsChecked = user.BadgeCorner == "tl";
            CornerTr.IsChecked = user.BadgeCorner == "tr";
            CornerBl.IsChecked = user.BadgeCorner == "bl";
            CornerBr.IsChecked = user.BadgeCorner == "br";
            CornerNone.IsChecked = user.BadgeCorner == "none";
            foreach (var i in EffectsMenu.Items.OfType<ToggleMenuFlyoutItem>()) i.IsChecked = (string)i.Tag == user.EffectAll;
            LangIt.IsChecked = Loc.Lang == "it";
            LangEn.IsChecked = Loc.Lang == "en";
        }

        async void Source_Click(object s, RoutedEventArgs e)
        {
            var item = (ToggleMenuFlyoutItem)s;
            user.Sources[(string)item.Tag] = item.IsChecked;
            await SaveUser();
            await RescanAsync();
        }

        async void HideNames_Click(object s, RoutedEventArgs e)
        {
            user.HideNames = !user.HideNames;
            await SaveUser();
            Rebuild();
        }

        async void Always_Click(object s, RoutedEventArgs e)
        {
            user.AlwaysAnimate = !user.AlwaysAnimate;
            AlwaysIcon.Glyph = user.AlwaysAnimate ? "\uE73A" : "\uE739";
            await SaveUser();
            foreach (var v in vms.Values)
                if (Shelf.ContainerFromItem(v) is GridViewItem ci) UpdateTile(ci);
        }

        async void Corner_Click(object s, RoutedEventArgs e)
        {
            user.BadgeCorner = (string)((FrameworkElement)s).Tag;
            vms.Clear(); // la posizione dell'icona si legge alla creazione della tessera
            await SaveUser();
            Rebuild();
        }

        async void Lang_Click(object s, RoutedEventArgs e)
        {
            user.Lang = (string)((FrameworkElement)s).Tag;
            Loc.Lang = user.Lang;
            await SaveUser();
            ApplyLanguage();
            Rebuild();
        }

        // Il testo base dei menu è in italiano (XAML): ricordo l'originale e lo traduco da lì
        readonly Dictionary<object, string> menuText = new Dictionary<object, string>();

        void ApplyLanguage()
        {
            string Tr(object key, string current)
            {
                if (!menuText.TryGetValue(key, out var it)) menuText[key] = it = current;
                return Loc.T(it);
            }
            void Walk(IEnumerable<MenuFlyoutItemBase> list)
            {
                foreach (var i in list)
                {
                    if (i is MenuFlyoutSubItem sub) { sub.Text = Tr(sub, sub.Text); Walk(sub.Items); }
                    else if (i is MenuFlyoutItem mi && mi != MenuVersion && mi != DiagToggle) mi.Text = Tr(mi, mi.Text);
                }
            }
            Walk(MainMenu.Items);
            UpdateDiagToggle();
            BuildSizeFlyout();
            SyncSlider();
        }

        async void ShowHidden_Click(object s, RoutedEventArgs e)
        {
            user.ShowHidden = !user.ShowHidden;
            await SaveUser();
            Rebuild();
        }

        // ---------------------------------------------------- SteamGridDB
        async void Sgdb_Click(object s, RoutedEventArgs e) => await AskKeyAsync();

        async Task<bool> AskKeyAsync()
        {
            var box = new TextBox { Header = Loc.T("Chiave API SteamGridDB"), Text = user.SgdbKey ?? "", PlaceholderText = Loc.T("incolla qui la chiave") };
            var paste = new Button { Content = Loc.T("Incolla dagli appunti") };
            var info = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            var note = new TextBlock
            {
                Text = Loc.T("Serve per scaricare le copertine mancanti o alternative. Resta salvata solo su questo PC. La trovi su steamgriddb.com → Preferences → API."),
                TextWrapping = TextWrapping.Wrap, Opacity = 0.7, FontSize = 12
            };
            var link = new HyperlinkButton
            {
                Content = Loc.T("Apri la pagina della chiave"),
                NavigateUri = new Uri("https://www.steamgriddb.com/profile/preferences/api")
            };

            // Dentro la Game Bar Ctrl+V può non arrivare: leggo gli appunti direttamente (prima da UWP, poi dal helper)
            paste.Click += async (s2, e2) =>
            {
                string text = null;
                try
                {
                    var content = Clipboard.GetContent();
                    if (content.Contains(StandardDataFormats.Text)) text = await content.GetTextAsync();
                }
                catch { }
                if (string.IsNullOrWhiteSpace(text))
                {
                    try { text = (string)(await HelperBridge.SendAsync(new { cmd = "clipboard" }))["text"]; } catch { }
                }
                if (string.IsNullOrWhiteSpace(text)) info.Text = Loc.T("Negli appunti non c'è testo: copia la chiave e riprova.");
                else { box.Text = text.Trim(); info.Text = ""; }
            };

            var panel = new StackPanel { Spacing = 8, MinWidth = 320 };
            panel.Children.Add(box); panel.Children.Add(paste); panel.Children.Add(info);
            panel.Children.Add(note); panel.Children.Add(link);

            var dialog = new ContentDialog
            {
                Title = Loc.T("Copertine online"),
                Content = panel,
                PrimaryButtonText = Loc.T("Salva"),
                CloseButtonText = Loc.T("Annulla"),
                DefaultButton = ContentDialogButton.Primary
            };
            if (await ShowModal(dialog) != ContentDialogResult.Primary) return !string.IsNullOrWhiteSpace(user.SgdbKey);

            var key = box.Text.Trim();
            user.SgdbKey = key;
            await SaveUser();
            await Covers.ClearMissesAsync();

            if (key.Length > 0)
            {
                Status.Text = Loc.T("Verifico la chiave…");
                bool ok = await SteamGridDb.ValidateAsync(key);
                Status.Text = ok ? Loc.T("Chiave SteamGridDB valida") : Loc.F("SteamGridDB: {0}", SteamGridDb.LastError ?? Loc.T("chiave non accettata"));
                if (!ok) return false;
            }
            vms.Clear();
            Rebuild();
            return key.Length > 0;
        }

        sealed class CoverChoice { public string Url; }

        // Scelta del gioco, se c'è ("none" = spento per lui); altrimenti quella per tutti
        string EffectFor(string id)
        {
            var k = user.Effects.TryGetValue(id, out var own) ? own : user.EffectAll;
            return string.IsNullOrEmpty(k) || k == "none" ? null : k;
        }

        async void EffectAll_Click(object s, RoutedEventArgs e)
        {
            user.EffectAll = (string)((FrameworkElement)s).Tag;
            user.Effects.Clear(); // "per tutti" vale davvero per tutti: cancella le scelte dei singoli giochi
            await SaveUser();
            foreach (var v in vms.Values)
                if (Shelf.ContainerFromItem(v) is GridViewItem ci) UpdateTile(ci);
        }

        async void SetEffect(Game g, string key)
        {
            if (key.Length == 0) user.Effects.Remove(g.Id); else user.Effects[g.Id] = key;
            await SaveUser();
            if (vms.TryGetValue(g.Id, out var v) && Shelf.ContainerFromItem(v) is GridViewItem ci) UpdateTile(ci); // lo si vede subito
        }

        async Task PickGifAsync(Game g)
        {
            try
            {
                Status.Text = Loc.T("Scegli la GIF nella finestra che si apre…");
                var r = await HelperBridge.SendAsync(new { cmd = "pickgif" });
                var b64 = (string)r["data"];
                if (string.IsNullOrEmpty(b64)) { Status.Text = (string)r["error"] ?? ""; return; }
                await Store.SaveGifAsync(g.Id, Convert.FromBase64String(b64));
                user.Gifs.Add(g.Id);
                await SaveUser();
                vms.Remove(g.Id);
                Rebuild();
                Status.Text = Loc.T("Animazione impostata: parte quando il gioco è selezionato");
            }
            catch (Exception ex) { Status.Text = ex.Message; }
        }

        async Task PickCoverAsync(Game g)
        {
            var format = user.Format;
            double w = format == "horizontal" ? 150 : format == "square" ? 110 : 96;
            double h = format == "horizontal" ? 70 : format == "square" ? 110 : 144;

            var box = new TextBox { Header = Loc.T("Cerca per nome o App ID Steam"), Text = g.Name ?? "" };
            var steamBtn = new Button { Content = "Steam" };
            var gridBtn = new Button { Content = "SteamGridDB", IsEnabled = !string.IsNullOrWhiteSpace(user.SgdbKey) };
            var fileBtn = new Button { Content = Loc.T("Da file…") };
            var info = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            var gv = new GridView
            {
                SelectionMode = ListViewSelectionMode.Single, Height = 280,
                XYFocusKeyboardNavigation = XYFocusKeyboardNavigationMode.Enabled
            };

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(steamBtn); buttons.Children.Add(gridBtn); buttons.Children.Add(fileBtn);
            var panel = new StackPanel { Spacing = 8, Width = 440 };
            panel.Children.Add(box); panel.Children.Add(buttons); panel.Children.Add(info); panel.Children.Add(gv);

            var dialog = new ContentDialog
            {
                Title = Loc.F("Copertina di {0}", g.Name),
                Content = panel,
                PrimaryButtonText = Loc.T("Usa questa"),
                SecondaryButtonText = Loc.T("Automatica"),
                CloseButtonText = Loc.T("Annulla"),
                IsPrimaryButtonEnabled = false
            };
            gv.SelectionChanged += (s2, e2) => dialog.IsPrimaryButtonEnabled = gv.SelectedItem != null;

            void Show(IEnumerable<(string url, string caption)> items)
            {
                gv.Items.Clear();
                foreach (var (url, caption) in items)
                {
                    var cell = new StackPanel { Tag = new CoverChoice { Url = url }, Spacing = 2 };
                    cell.Children.Add(new Image
                    {
                        Width = w, Height = h, Stretch = Stretch.UniformToFill,
                        Source = new BitmapImage(new Uri(url)) { DecodePixelWidth = 220 }
                    });
                    if (!string.IsNullOrEmpty(caption))
                        cell.Children.Add(new TextBlock { Text = caption, FontSize = 11, Width = w, TextTrimming = TextTrimming.CharacterEllipsis });
                    gv.Items.Add(cell);
                }
                info.Text = gv.Items.Count == 0 ? Loc.T("Nessun risultato.") : "";
            }

            steamBtn.Click += async (s2, e2) =>
            {
                info.Text = Loc.T("Cerco su Steam…");
                var hits = await SteamStore.SearchAsync(box.Text);
                var urls = await Task.WhenAll(hits.Select(async x => await SteamStore.FirstExistingAsync(await SteamStore.CoverUrlsAsync(x.Id, format))));
                Show(hits.Select((x, i) => (urls[i], x.Name)).Where(t => t.Item1 != null));
            };

            gridBtn.Click += async (s2, e2) =>
            {
                info.Text = Loc.T("Cerco su SteamGridDB…");
                var found = await SteamGridDb.GridsAsync(user.SgdbKey, new Game { Id = g.Id, Name = box.Text.Trim() }, format, 24);
                Show(found.Select(x => (x.Thumb, (string)null)));
                if (found.Count == 0 && SteamGridDb.LastError != null) info.Text = Loc.F("SteamGridDB: {0}", SteamGridDb.LastError);
            };

            byte[] local = null;
            fileBtn.Click += async (s2, e2) =>
            {
                try
                {
                    info.Text = Loc.T("Scegli un'immagine nella finestra che si apre…");
                    var r = await HelperBridge.SendAsync(new { cmd = "pickimage" });
                    var b64 = (string)r["data"];
                    if (!string.IsNullOrEmpty(b64)) { local = Convert.FromBase64String(b64); dialog.Hide(); }
                    else info.Text = (string)r["error"] ?? Loc.T("Nessun file scelto.");
                }
                catch (Exception ex) { info.Text = Loc.F("Impossibile aprire il file: {0}", ex.Message); }
            };

            // Primo elenco: SteamGridDB se c'è la chiave, altrimenti Steam
            dialog.Opened += (s2, e2) =>
            {
                if (gridBtn.IsEnabled) gridBtn.Command = null;
                (gridBtn.IsEnabled ? gridBtn : steamBtn).Focus(FocusState.Programmatic);
                if (gridBtn.IsEnabled) Invoke(gridBtn); else Invoke(steamBtn);
            };

            var result = await ShowModal(dialog);

            if (local != null) await Covers.SetLocalAsync(g, format, user, local);
            else if (result == ContentDialogResult.Primary && (gv.SelectedItem as FrameworkElement)?.Tag is CoverChoice chosen)
                await Covers.SetOverrideAsync(g, format, user, chosen.Url);
            else if (result == ContentDialogResult.Secondary)
                await Covers.SetOverrideAsync(g, format, user, null);
            else { Status.Text = ""; return; }

            await SaveUser();
            vms.Remove(g.Id);
            Rebuild();
        }

        // Simula il clic di un pulsante (per far partire la ricerca iniziale)
        static void Invoke(Button b)
        {
            var peer = Windows.UI.Xaml.Automation.Peers.FrameworkElementAutomationPeer.CreatePeerForElement(b)
                as Windows.UI.Xaml.Automation.Peers.ButtonAutomationPeer;
            (peer?.GetPattern(Windows.UI.Xaml.Automation.Peers.PatternInterface.Invoke)
                as Windows.UI.Xaml.Automation.Provider.IInvokeProvider)?.Invoke();
        }

        // ---------------------------------------------------- giochi manuali
        async void Add_Click(object s, RoutedEventArgs e) => await EditAsync(null);

        async Task EditAsync(Game existing)
        {
            var name = new TextBox { Header = Loc.T("Nome"), Text = existing?.Name ?? "" };
            var path = new TextBox { Header = Loc.T("Percorso o URL"), PlaceholderText = @"C:\Giochi\gioco.exe", Text = existing?.Target ?? "" };
            var args = new TextBox { Header = Loc.T("Argomenti (opzionale)"), Text = existing?.Args ?? "" };

            var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
            panel.Children.Add(name);
            panel.Children.Add(path);
            panel.Children.Add(args);

            // L'icona dell'eseguibile come icona del client: ha senso solo per un programma, non per un indirizzo
            bool IsUrl(string t) => Regex.IsMatch(t.Trim(), @"^[a-zA-Z][a-zA-Z0-9+.\-]+://");
            var exeIcon = new CheckBox { Content = Loc.T("Usa l'icona del programma come icona del client"), IsChecked = existing?.UseExeIcon ?? false, IsEnabled = !IsUrl(path.Text) };
            path.TextChanged += (s2, e2) => exeIcon.IsEnabled = !IsUrl(path.Text);
            panel.Children.Add(exeIcon);

            var dialog = new ContentDialog
            {
                Title = Loc.T(existing == null ? "Aggiungi gioco" : "Modifica gioco"),
                Content = panel,
                PrimaryButtonText = Loc.T("Salva"),
                CloseButtonText = Loc.T("Annulla"),
                DefaultButton = ContentDialogButton.Primary
            };

            if (await ShowModal(dialog) != ContentDialogResult.Primary) return;

            var target = path.Text.Trim().Trim('"');
            if (target.Length == 0) return;
            var title = name.Text.Trim();
            if (title.Length == 0)
                title = System.IO.Path.GetFileNameWithoutExtension(target);

            bool isUri = Regex.IsMatch(target, @"^[a-zA-Z][a-zA-Z0-9+.\-]+://");
            var game = new Game
            {
                Id = existing?.Id ?? "manual:" + Guid.NewGuid().ToString("N"),
                Name = title,
                Source = "manual",
                Kind = isUri ? "uri" : "exe",
                Target = target,
                Args = args.Text.Trim(),
                IconPath = isUri ? null : target,
                UseExeIcon = !isUri && exeIcon.IsChecked == true
            };

            user.Manual.RemoveAll(x => x.Id == game.Id);
            user.Manual.Add(game);
            vms.Remove(game.Id); // ricrea la tessera con i nuovi dati
            await SaveUser();
            Rebuild();
        }
    }
}
