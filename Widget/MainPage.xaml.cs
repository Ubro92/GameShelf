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
        class TileState { public bool Hover; public string Fx; public bool Flip; public double Level = 1; public string Opt = ""; public bool Hooked; public int Retries; }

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
                    if (sel < 0 && items.Count > 0 && modal == 0) Select(0);
                });
            };
            // Con il menu laterale aperto il focus non può uscire verso la libreria
            GettingFocus += (s, e) =>
            {
                if (drawerOpen && !IsInside(e.NewFocusedElement, Drawer)) e.TryCancel();
                else if (gmOpen && !IsInside(e.NewFocusedElement, GameMenuCanvas)) e.TryCancel();
            };
            SizeChanged += (s, e) => { if (drawerOpen) SizeDrawer(); CloseGameMenu(); };
            // Pulsanti extra e rotellina del mouse per le scorciatoie (anche se l'evento è già stato gestito dal controllo sotto)
            AddHandler(PointerPressedEvent, new PointerEventHandler(Page_MousePressed), true);
            AddHandler(PointerWheelChangedEvent, new PointerEventHandler(Page_MouseWheel), true);
            resizeTimer.Tick += ResizeTimer_Tick;

            Status.RegisterPropertyChangedCallback(TextBlock.TextProperty, (o, p) => UpdateCount());

            var v = Package.Current.Id.Version;
            versionText = "GameShelf " + v.Major + "." + v.Minor + "." + v.Build;

            // Segue il tema chiaro/scuro della Game Bar.
            var widget = MyWidget;
            if (widget != null)
            {
                RequestedTheme = widget.RequestedTheme;
                widget.RequestedThemeChanged += async (s, a) =>
                    await Dispatcher.RunAsync(CoreDispatcherPriority.Normal, () => { RequestedTheme = widget.RequestedTheme; ApplyBackground(); });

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
            if (user.CatStyle == "compact") user.CatStyle = "min"; // lo stile «Compatta» non esiste più
            if (user.CatNames) { user.CatNames = false; user.CatShowIcon = false; _ = SaveUser(); } // «Solo il nome» → icona spenta, nome acceso
            ApplyMenuSkip();
            ApplyView();
            curCat = user.CatOn && user.CatRemember && !string.IsNullOrEmpty(user.CatLast) ? user.CatLast : "all";
            ApplyBarPos();
            ApplyBackground();
            ApplyScrollbar();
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

            // Icone dei client: le chiedo al helper subito (poi restano in cache), senza aspettare la fine della scansione
            int before = ViewState.ClientIcons.Count;
            await Store.LoadClientIconsAsync(true);
            if (ViewState.ClientIcons.Count != before) { vms.Clear(); Rebuild(); }

            await RescanAsync();  // ...e aggiorna in background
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
            widgetVisible = visible;
            Log(visible ? "widget visibile" : "widget nascosto");
            if (!visible)
            {
                CloseGameMenu();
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

        /// <summary>Conferma sì/no in una finestra al centro.</summary>
        async Task<bool> ConfirmAsync(string title, string text, string yes)
        {
            var d = new ContentDialog
            {
                Title = title, Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = yes, CloseButtonText = Loc.T("Annulla"), DefaultButton = ContentDialogButton.Close
            };
            return await ShowModal(d) == ContentDialogResult.Primary;
        }

        /// <summary>Messaggio con un solo pulsante, al centro.</summary>
        async Task InfoAsync(string title, string text)
        {
            var d = new ContentDialog { Title = title, Content = new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap }, CloseButtonText = "OK", DefaultButton = ContentDialogButton.Close };
            await ShowModal(d);
        }

        int modal; // menu o finestre di dialogo aperti: in quel caso i tasti li gestisce XAML
        async Task<ContentDialogResult> ShowModal(ContentDialog d, Action opened = null)
        {
            modal++;
            try
            {
                // conferme sì/no (solo un testo): finestra nativa al centro; con campi da compilare resta nel menu laterale
                if (d.Content is TextBlock || d.Content == null) { StyleDialog(d); return await d.ShowAsync(); }
                return await ShowAsPanel(d, opened);
            }
            finally { modal--; }
        }

        // Registro eventi di input (visibile in Diagnostica)
        readonly List<string> eventLog = new List<string>();

        static bool IsInside(DependencyObject d, DependencyObject container)
        {
            for (; d != null; d = VisualTreeHelper.GetParent(d))
                if (ReferenceEquals(d, container)) return true;
            return false;
        }

        void ApplyMenuSkip() { MenuButton.IsTabStop = !user.SelSkipMenu; }

        void ScrollShelfTop()
        {
            try { FindScroller(Shelf)?.ChangeView(null, 0, null, true); } catch { }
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
            if (drawerOpen) FocusNav(); // il focus sul menu aperto
            else Shelf.Focus(FocusState.Programmatic); // senza un elemento con focus la Game Bar tiene per sé tasti e D-pad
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
            FixCat();
            var sorted = VisibleGames().Where(InCategory);
            var list = (user.TileSort == "alpha"
                    ? sorted.OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase)
                    : sorted.OrderByDescending(g => user.Recent.TryGetValue(g.Id, out var t) ? t : 0L)
                            .ThenBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase))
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
            BuildCatBar();
        }

        void Shelf_ContainerContentChanging(ListViewBase sender, ContainerContentChangingEventArgs a)
        {
            var c = a.ItemContainer as GridViewItem;
            if (c == null) return;
            c.Margin = gridMargin; // spaziatura della griglia (colonne e righe)

            if (!(c.Tag is TileState)) // una sola volta per contenitore
            {
                var st = new TileState();
                c.Tag = st;
                c.PointerWheelChanged += Container_Wheel;
                c.GotFocus += (s, e) => UpdateTile(c);
                c.LostFocus += (s, e) => UpdateTile(c);
                // menu del gioco: clic destro o pressione lunga (tastiera e controller passano dalle scorciatoie:
                // la loro richiesta arriva senza posizione e va ignorata)
                c.ContextRequested += (s, e) =>
                {
                    e.Handled = true;
                    if (e.TryGetPosition(c, out _)) ShowGameMenu(c);
                };
                c.PointerEntered += (s, e) => { st.Hover = true; UpdateTile(c); };
                c.PointerExited += (s, e) => { st.Hover = false; UpdateTile(c); };
            }

            if (!a.InRecycleQueue && a.Item is GameVM vm)
            {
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
                // Flare si adatta alla copertina: prima si misura l'angolo, poi l'effetto parte (di norma pochi millisecondi)
                if (want == "flare" && (user.FxFlip.Contains(vm.G.Id) ? vm.CornerLumRight : vm.CornerLum) < 0) { _ = MeasureThenUpdate(vm, c); want = st.Fx; }
                bool flip = user.FxFlip.Contains(vm.G.Id);
                double level = user.FxLevel.TryGetValue(vm.G.Id, out var lv) ? lv / 100.0 : 1.0;
                string optKey = user.FxOpt.TryGetValue(vm.G.Id, out var ok0) ? ok0 : "";
                if (want != st.Fx || (want != null && (flip != st.Flip || Math.Abs(level - st.Level) > 0.001 || optKey != st.Opt)))
                {
                    if (st.Fx != null) Effects.Stop(art, host);
                    st.Flip = flip; st.Level = level; st.Opt = optKey;
                    st.Fx = want != null && Effects.Start(root, art, host, want, flip ? vm.CornerLumRight : vm.CornerLum, flip, level, FxOptions.Parse(optKey)) ? want : null;
                    foreach (var note in Effects.TakeNotes()) Log("effetti: " + note);
                }
            }
            if (root.FindName("TitleBar") is UIElement bar)
                bar.Visibility = (!vm.HasArt || user.NameShown.Contains(vm.G.Id) || (!user.HideNames && (focused || hover))) ? Visibility.Visible : Visibility.Collapsed;
        }

        async Task MeasureThenUpdate(GameVM vm, GridViewItem c)
        {
            await vm.EnsureLumAsync();
            UpdateTile(c);
        }

        // Giochi aggiunti a mano <-> file di testo: una riga per gioco, campi separati da " | "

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
                await Probe(w, reqW, reqH);
                var got = new Size(Math.Round(ActualWidth), Math.Round(ActualHeight));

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

        /// <summary>Chiede la misura e, dopo un attimo, legge quella ottenuta.</summary>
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
            winWLabel = new TextBlock { FontSize = 15 };
            winWSlider = new Slider { Minimum = MinWinW, Maximum = StartMaxW(), StepFrequency = 1 };
            winHLabel = new TextBlock { FontSize = 15 };
            winHSlider = new Slider { Minimum = MinWinH, Maximum = StartMaxH(), StepFrequency = 1 };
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
            Tune(winWSlider, winWLabel, 10, 50, false);
            Tune(winHSlider, winHLabel, 10, 50, false);

            var panel = new StackPanel { Spacing = 6 };
            if (MyWidget != null)
            {
                panel.Children.Add(winWLabel); panel.Children.Add(winWSlider);
                panel.Children.Add(winHLabel); panel.Children.Add(winHSlider);
            }
            panel.Margin = new Thickness(10, 6, 10, 6);
            sizeContent = panel;
        }

        /// <summary>Slider usabile col controller: evidenzia l'etichetta invece del riquadro e, quando è agganciato (A), sinistra/destra = passo piccolo, su/giù = passo grande.</summary>
        static void Tune(Slider sl, TextBlock label, double small, double large, bool engage = true)
        {
            sl.IsFocusEngagementEnabled = engage;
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
                    // su/giù non cambiano il valore: lasciano lo slider e passano alla riga successiva
                    case VirtualKey.Up: case VirtualKey.GamepadDPadUp: case VirtualKey.GamepadLeftThumbstickUp:
                    case VirtualKey.Down: case VirtualKey.GamepadDPadDown: case VirtualKey.GamepadLeftThumbstickDown:
                        sl.IsFocusEngaged = false; return;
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
            winWSlider.Value = Math.Max(winWSlider.Minimum, Math.Min(winWSlider.Maximum, Math.Round(ActualWidth)));
            winHSlider.Value = Math.Max(winHSlider.Minimum, Math.Min(winHSlider.Maximum, Math.Round(ActualHeight)));
            winWLabel.Text = Loc.F("Larghezza finestra  {0}", (int)winWSlider.Value);
            winHLabel.Text = Loc.F("Altezza finestra  {0}", (int)winHSlider.Value);
            syncing = false;
        }


        void SetScale(double scale)
        {
            scale = ClampScale(Math.Round(scale, 3));
            if (Math.Abs(scale - user.TileScale) < 0.0004) return;

            user.TileScale = scale;
            ViewState.Scale = scale;
            CenterShelf();
            foreach (var vm in vms.Values) vm.RaiseSize();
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

        // Pizzico con due dita: ingrandisce / riduce le icone (come Ctrl + rotellina)
        double pinchStart = 1.0;

        void Shelf_ManipulationStarted(object s, ManipulationStartedRoutedEventArgs e) => pinchStart = user.TileScale;

        void Shelf_ManipulationDelta(object s, ManipulationDeltaRoutedEventArgs e)
        {
            if (drawerOpen || e.PointerDeviceType != Windows.Devices.Input.PointerDeviceType.Touch) return;
            double f = e.Cumulative.Scale;
            if (f <= 0 || Math.Abs(f - 1.0) < 0.02) return;
            SetScale(pinchStart * f);
        }

        async void Format_Click(object s, RoutedEventArgs e)
        {
            user.Format = (string)((FrameworkElement)s).Tag;
            ViewState.Format = user.Format;
            CenterShelf();
            vms.Clear(); // le tessere vanno ricreate: cambiano dimensioni e copertine
            await SaveUser();
            Rebuild();
            ScheduleResize();
        }

        // ---- profili per schermo e risoluzione (utile sugli handheld che cambiano risoluzione o si collegano a un monitor)
        string profileKey;
        bool widgetVisible = true;
        DateTime settled = DateTime.MaxValue; // la misura della finestra si memorizza solo dopo che si è assestata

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
            double slot = ViewState.TileW + gridMargin.Left + gridMargin.Right; // tessera + margini del contenitore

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
            if (sel < Math.Max(1, lastCols)) ScrollShelfTop(); // prima riga: torna in cima (ScrollIntoView lascia fuori il padding superiore)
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
            if (Shelf.ContainerFromItem(items[sel]) is GridViewItem c) ShowGameMenu(c);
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
            // Una casella delle scorciatoie aspetta il tasto: lo prende lei
            if (capType != null) return CaptureKey(key);
            if ((DateTime.UtcNow - lastCapture).TotalMilliseconds < 450) return true; // il tasto appena assegnato (e il suo eco) non deve fare nulla

            string id = ActionFor(IsPadKey(key) ? "pad" : "kb", key.ToString());

            if (gmOpen) return GameMenuKey(key, id);

            // Menu laterale aperto: "indietro" torna indietro (dal menu principale lo chiude), "menu principale" lo chiude; il resto lo gestisce il menu
            if (drawerOpen)
            {
                if (EditTyping(key)) return false; // si sta scrivendo in una casella
                bool back = id == "back";
                if (!back && id != "mainmenu")
                {
                    if ((key == VirtualKey.GamepadX || key == VirtualKey.Delete) && ClearSelectedSlot()) return true;
                    return DrawerNavKey(key);
                }
                if (DrawerKeyRepeat()) return true;
                if (back) DrawerGoBack(); else TryCloseDrawer();
                return true;
            }

            // Finestre di dialogo aperte: ci pensa XAML
            if (modal > 0) return false;

            // Una freccia o uno stick assegnati a un'azione fanno quella, non muovono la selezione
            if (id != null)
            {
                var cur = FocusManager.GetFocusedElement() as DependencyObject;
                bool controlHasFocus = cur is Control && !(cur is Page) && !IsInside(cur, Shelf);
                if (id == "launch" && controlHasFocus) return false; // il pulsante col focus prende Invio / A
                if (ActionRepeat(id)) return true;
                return DoShortcut(id);
            }

            var dir = DirectionFor(key);
            if (dir != null)
            {
                var focused = FocusManager.GetFocusedElement();
                // Dal pulsante del menu: giù torna ai giochi, le altre direzioni le lascio alla Game Bar
                // (con la barra in basso le direzioni si invertono: verso i giochi si sale)
                bool barBottom = user.BarPos == "bottom";
                var toShelf = barBottom ? FocusNavigationDirection.Up : FocusNavigationDirection.Down;
                var toBar = barBottom ? FocusNavigationDirection.Down : FocusNavigationDirection.Up;
                if (ReferenceEquals(focused, MenuButton))
                {
                    if (dir != toShelf) return false; // le altre direzioni: la Game Bar può passare agli altri widget
                    Shelf.Focus(FocusState.Programmatic); Select(sel < 0 ? 0 : sel);
                    return true;
                }
                if (focused == null || focused is Page) Shelf.Focus(FocusState.Programmatic); // focus perso: lo recupero al primo tasto
                if (MoveSelection(dir.Value)) return true;
                // dalla riga più vicina alla barra si passa al pulsante del menu
                bool edgeRow = barBottom ? sel >= 0 && sel / lastCols == (items.Count - 1) / lastCols : sel >= 0 && sel < lastCols;
                if (dir == toBar && edgeRow)
                {
                    if (user.SelSkipMenu) return true; // il selettore resta sulle tessere: il pulsante del menu si usa solo con mouse o tocco
                    MenuButton.Focus(FocusState.Programmatic); return true;
                }
                return false;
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
            if (!drawerOpen && !gmOpen) Shelf.Focus(FocusState.Pointer);
        }

        void Page_PreviewKeyDown(object s, KeyRoutedEventArgs e)
        {
            if (HandleKey(e.Key)) e.Handled = true;
        }

        bool windowActive = true;

        sealed class CoverChoice { public string Url; }
        Action dlgContext; // X del controller nella finestra aperta nel menu (es. salvare l'immagine selezionata)
    }
}
