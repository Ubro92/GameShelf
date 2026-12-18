using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.System;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Animation;
using Windows.UI.Xaml.Shapes;

namespace GameShelf.Widget
{
    /// <summary>Menu laterale (☰): un pannello dentro la finestra del widget, con sottopagine a scorrimento.</summary>
    public sealed partial class MainPage
    {
        enum DK { Section, Action, Toggle, Nav, Option, Slot, Step, Slider, CatRow }

        class DSub { public string Glyph, Tag; public Func<bool> Switch, Lit; public Action Do; }

        class DItem
        {
            public DK Kind;
            public string Text, Glyph, Page, Sub;
            public Func<string> Value;
            public Func<bool> On, Enabled;
            public Action Do;
            public bool Stay; // dopo l'azione la pagina resta aperta e si ridisegna
            // Riga con valore regolabile (sinistra/destra) e, a volte, AUTO (A / clic)
            public Func<string> StepText;
            public Action<int> Step;
            public Func<bool> AutoOn;
            public (double W, double H)[] Shapes; // al posto del testo: piccole sagome (la attiva è piena)
            public Func<int> StepIndex;           // sagoma attiva
            public Func<int, string> Fmt;         // Slider: come si scrive il valore
            public Action AutoToggle;
            // Slider: valore intero tra Min e Max
            public int Min, Max;
            public Func<int> Get;
            public Action<int> Set;
            // Riga categoria: comandi a destra (matita, freccia su, interruttore...) tra cui si passa con sinistra/destra
            public List<DSub> Subs;
            public int SubDef;
            public string CatId;
            public DItem WithSub(string sub) { Sub = sub; return this; }
        }

        bool drawerOpen;
        readonly List<string> pageStack = new List<string> { "root" };
        readonly List<int> navIndex = new List<int>();      // riga da cui si è entrati in ogni sottopagina
        readonly List<double> navScroll = new List<double>(); // posizione di scorrimento della pagina lasciata
        readonly List<Button> drawerRows = new List<Button>();
        StackPanel sizeContent;
        bool profilesOpen; // «Profili schermo» a fisarmonica nella pagina Finestra e schermi
        string versionText = "GameShelf";
        DateTime lastDrawerKey = DateTime.MinValue;

        bool SizePageOpen => drawerOpen && (pageStack[pageStack.Count - 1] == "size" || pageStack[pageStack.Count - 1] == "grid"); // il resto resta visibile: si vede subito l'effetto
        readonly Dictionary<Control, DItem> rowItem = new Dictionary<Control, DItem>();
        double lastPressFrac = 0.5; DateTime lastPressT = DateTime.MinValue;

        static readonly (string Tag, string Name)[] SourceList =
        {
            ("steam", "Steam"), ("epic", "Epic Games"), ("gog", "GOG"),
            ("ubisoft", "Ubisoft Connect"), ("ea", "EA app"), ("rockstar", "Rockstar Games"), ("xbox", "Xbox / Microsoft Store")
        };
        static readonly (string Tag, string Name)[] FormatList =
            { ("vertical", "Verticale"), ("horizontal", "Orizzontale"), ("square", "Quadrata") };
        static readonly (string Tag, string Name)[] CornerList =
        {
            ("tl", "In alto a sinistra"), ("tr", "In alto a destra"), ("bl", "In basso a sinistra"),
            ("br", "In basso a destra"), ("none", "Nascosta")
        };
        static readonly (string Tag, string Name)[] EffectList =
        {
            ("", "Nessuno"), ("shine", "Riflesso"), ("zoom", "Zoom lento"), ("breath", "Respiro"), ("fog", "Nebbia"),
            ("embers", "Brace"), ("flare", "Flare"), ("particles", "Particelle"), ("rain", "Pioggia"),
            ("lightning", "Fulmini"), ("wind", "Vento"), ("snow", "Neve"), ("cherry", "Ciliegio")
        };
        static readonly (string Tag, string Name)[] LangList = { ("it", "Italiano"), ("en", "English") };

        static string LabelOf((string Tag, string Name)[] list, string tag)
        {
            foreach (var i in list) if (i.Tag == (tag ?? "")) return Loc.T(i.Name);
            return Loc.T(list[0].Name);
        }

        static ToggleMenuFlyoutItem TagItem(string tag, bool on = false) => new ToggleMenuFlyoutItem { Tag = tag, IsChecked = on };

        // ------------------------------------------------------------- contenuto delle pagine
        static DItem DSec(string t) => new DItem { Kind = DK.Section, Text = t };
        static DItem DAct(string t, string g, Action a, Func<bool> en = null, bool stay = false) =>
            new DItem { Kind = DK.Action, Text = t, Glyph = g, Do = a, Enabled = en, Stay = stay };
        static DItem DTog(string t, string g, Func<bool> on, Action a) => new DItem { Kind = DK.Toggle, Text = t, Glyph = g, On = on, Do = a };
        static DItem DNav(string t, string g, string page, Func<string> val = null) => new DItem { Kind = DK.Nav, Text = t, Glyph = g, Page = page, Value = val };
        /// <summary>Riga che cicla tra i valori: A, clic e destra vanno al successivo, sinistra al precedente.</summary>
        static DItem DCycle(string t, string g, Func<string> val, Action<int> step) => new DItem { Kind = DK.Step, Text = t, Glyph = g, StepText = val, Step = step };
        static DItem DOpt(string t, Func<bool> on, Action a) => new DItem { Kind = DK.Option, Text = t, On = on, Do = a };

        string PageTitle(string page)
        {
            switch (page)
            {
                case "sources": return Loc.T("Sorgenti");
                case "format": return Loc.T("Formato copertine");
                case "size": return Loc.T("Finestra e schermi");
                case "controls": return Loc.T("Controlli");
                case "grid": return Loc.T("Icone e griglia");
                case "bgs": return Loc.T("Sfondo");
                case "icon": return Loc.T("Icona del client");
                case "effects": return Loc.T("Effetti per tutti i giochi");
                case "lang": return Loc.T("Lingua");
                case "data": return Loc.T("Dati e backup");
                case "diag": return Loc.T("Diagnostica");
                case "restart": return Loc.T("Riavvia Game Bar");
                case "profiles": return Loc.T("Profili schermo");
                case "update": return Loc.T("Aggiornamenti");
                case "updatedetail": return updSel == null ? Loc.T("Aggiornamenti") : VersionOf(updSel.Build) + (updSel.Beta ? " (beta)" : "");
                case "clearcache": return Loc.T("Svuota cache");
                case "export": return Loc.T("Salva backup");
                case "import": return Loc.T("Ripristina backup");
                case "edit":
                    return draft?.Existing == null ? Loc.T("Aggiungi gioco") : draft.IsManual ? Loc.T("Modifica gioco") : Loc.F("Avanzate · {0}", draft.Existing.Name);
                case "editclient": return Loc.T("Quale client");
                case "discard": return Loc.T("Scartare le modifiche?");
                case "gridreset": return Loc.T("Ripristina");
                case "dlg": return dlgCur?.Title?.ToString() ?? Loc.T("Menu");
                default: return CatPageTitle(page) ?? Loc.T("Menu");
            }
        }

        List<DItem> DrawerItems(string page)
        {
            var l = new List<DItem>();
            switch (page)
            {
                case "root":
                    l.Add(DSec(Loc.T("Libreria")));
                    l.Add(DAct(Loc.T("Aggiungi gioco"), "\uE710", () => OpenEdit(null)));
                    l.Add(DAct(Loc.T("Aggiorna libreria"), "\uE72C", () => RunAction(() => Refresh_Click(null, null))));
                    l.Add(DNav(Loc.T("Sorgenti"), "\uE8F1", "sources", () => Loc.F("{0} di {1}", SourceList.Count(x => On(x.Tag)), SourceList.Length)));
                    l.Add(DTog(Loc.T("Mostra giochi nascosti"), "\uE7B3", () => user.ShowHidden, () => ShowHidden_Click(null, null)));
                    l.Add(DAct(Loc.T("Copertine online (SteamGridDB)"), "\uE8B9", () => RunAction(() => Sgdb_Click(null, null))));
                    l.Add(DSec(Loc.T("Personalizza")));
                    l.Add(DNav(Loc.T("Icone e griglia"), "\uE80A", "grid"));
                    l.Add(DNav(Loc.T("Categorie"), "\uE8FD", "cats", () => user.CatOn ? Loc.T("Attive") : Loc.T("Disattivate")));
                    l.Add(DNav(Loc.T("Sfondo"), "\uE790", "bgs"));
                    l.Add(DNav(Loc.T("Effetti per tutti i giochi"), "\uE945", "effects", () => LabelOf(EffectList, user.EffectAll == "none" ? "" : user.EffectAll)));
                    l.Add(DNav(Loc.T("Finestra e schermi"), "\uE740", "size"));
                    l.Add(DNav(Loc.T("Controlli"), "\uE765", "controls"));
                    l.Add(DSec(Loc.T("Strumenti")));
                    l.Add(DNav(Loc.T("Dati e backup"), "\uE8B7", "data"));
                    l.Add(DNav(Loc.T("Lingua"), "\uE774", "lang", () => LabelOf(LangList, Loc.Lang)));
                    l.Add(DNav(Loc.T("Controlla aggiornamenti"), "\uE895", "update"));
                    l.Add(DNav(Loc.T("Diagnostica"), "\uE9D9", "diag"));
                    l.Add(DAct(Loc.T("Riavvia Game Bar"), "\uE7E8", () => RunAction(async () => { if (await ConfirmAsync(Loc.T("Riavvia Game Bar"), Loc.T("Vuoi riavviare la Game Bar?"), Loc.T("Riavvia"))) DoRestartBar(); })));
                    break;
                case "sources":
                    foreach (var s in SourceList)
                    {
                        var tag = s.Tag;
                        l.Add(DTog(s.Name, null, () => On(tag), () => Source_Click(TagItem(tag, !On(tag)), null)));
                    }
                    l.Add(DSec(Loc.T("Scansione")));
                    l.Add(DTog(Loc.T("Scansione avanzata"), "\uE721", () => !user.LightScan, () => { user.LightScan = !user.LightScan; _ = SaveUser(); })
                        .WithSub(user.LightScan
                            ? Loc.T("La scansione legge i dati forniti dai client, meno affidabile in caso di disinstallazione o in presenza di memorie esterne. Aggiornare la libreria manualmente dal menu effettua una scansione avanzata")
                            : Loc.T("Controlla direttamente le cartelle dei giochi. Più lenta, ma verifica che esistano ancora ed elimina eventuali conflitti nella rilevazione")));
                    break;
                case "format":
                    foreach (var f in FormatList) { var t = f.Tag; l.Add(DOpt(Loc.T(f.Name), () => user.Format == t, () => Format_Click(TagItem(t), null))); }
                    break;
                case "icon":
                    foreach (var f in CornerList) { var t = f.Tag; l.Add(DOpt(Loc.T(f.Name), () => user.BadgeCorner == t, () => Corner_Click(TagItem(t), null))); }
                    break;
                case "effects":
                    foreach (var f in EffectList)
                    {
                        var t = f.Tag;
                        l.Add(DOpt(Loc.T(f.Name), () => (user.EffectAll == "none" ? "" : user.EffectAll ?? "") == t, () => EffectAll_Click(TagItem(t), null)));
                    }
                    l.Add(DSec(Loc.T("Animazione")));
                    l.Add(DTog(Loc.T("Animazioni sempre attive"), "\uE768", () => user.AlwaysAnimate, () => Always_Click(null, null)));
                    break;
                case "lang":
                    foreach (var f in LangList) { var t = f.Tag; l.Add(DOpt(f.Name, () => Loc.Lang == t, () => Lang_Click(TagItem(t), null))); }
                    break;
                case "data":
                    l.Add(DNav(Loc.T("Salva backup"), "\uE74E", "export"));
                    l.Add(DNav(Loc.T("Ripristina backup"), "\uE8E5", "import"));
                    l.Add(DAct(Loc.T("Svuota cache"), "\uE74D", () => RunAction(async () => { if (await ConfirmAsync(Loc.T("Svuota cache"), Loc.T("Elimina tutte le copertine e le icone salvate. Si riscaricano quando servono. Le copertine scelte da file andranno scelte di nuovo."), Loc.T("Svuota"))) DoClearCache(); })));
                    break;
                case "editclient":
                    l.AddRange(EditClientItems());
                    break;
                default:
                    l.AddRange(GridItems(page) ?? CatItems(page));
                    break;
            }
            return l;
        }

        // ------------------------------------------------------------- apertura, chiusura, navigazione
        void MenuButton_Click(object s, RoutedEventArgs e)
        {
            if (drawerOpen) TryCloseDrawer(); else OpenDrawer();
        }

        void DrawerBack_Click(object s, RoutedEventArgs e) => DrawerGoBack();
        void DrawerClose_Click(object s, RoutedEventArgs e) => TryCloseDrawer();

        void DrawerScrim_Tapped(object s, TappedRoutedEventArgs e)
        {
            e.Handled = true;
            if (!SizePageOpen) TryCloseDrawer(); // nella pagina Dimensione il resto resta visibile e non si chiude con un tocco
        }

        // Alone leggero sui pulsanti dell'intestazione quando hanno la selezione
        void HeaderButton_FocusChanged(object s, RoutedEventArgs e)
        {
            var b = (Button)s;
            bool on = b.FocusState != FocusState.Unfocused;
            bool light = ActualTheme == ElementTheme.Light;
            b.Background = new SolidColorBrush(!on ? Colors.Transparent : light ? Color.FromArgb(40, 0, 0, 0) : Color.FromArgb(46, 255, 255, 255));
        }

        /// <summary>Se un secondo evento dello stesso tasto arriva subito dopo, va ignorato (B ed Esc arrivano quasi insieme).</summary>
        bool DrawerKeyRepeat()
        {
            var now = DateTime.UtcNow;
            bool repeat = (now - lastDrawerKey).TotalMilliseconds < 300;
            lastDrawerKey = now;
            return repeat;
        }

        void SizeDrawer()
        {
            double w = ActualWidth;
            Drawer.Width = w <= 0 ? 380 : w <= 440 ? w : Math.Min(400, w * 0.88);
        }

        /// <summary>Colori espliciti per campi di testo e pulsanti nel menu: niente fondo bianco al focus né testi che spariscono.</summary>
        void ApplyDrawerTheme() => FillTheme(DrawerHost.Resources);

        /// <summary>Stessi colori del menu per le finestre di conferma al centro.</summary>
        void StyleDialog(ContentDialog d)
        {
            FillTheme(d.Resources);
            var back = DrawerInner.Background;
            d.Resources["ContentDialogBackground"] = back;
            d.Resources["ContentDialogBorderBrush"] = Drawer.BorderBrush;
            d.Background = back;
            d.BorderBrush = Drawer.BorderBrush;
            d.BorderThickness = new Thickness(1);
            d.CornerRadius = new CornerRadius(8);
            d.DefaultButton = ContentDialogButton.None; // nessun pulsante colorato: come i pulsanti del menu
            d.RequestedTheme = ActualTheme;
        }

        void FillTheme(ResourceDictionary r)
        {
            bool light = ActualTheme == ElementTheme.Light;
            Color Rgb(byte a) => light ? Color.FromArgb(a, 0, 0, 0) : Color.FromArgb(a, 255, 255, 255);
            var fg = new SolidColorBrush(light ? Colors.Black : Colors.White);
            void Set(string k, Brush v) => r[k] = v;
            var field = new SolidColorBrush(Rgb(0x1A));
            foreach (var k in new[] { "TextControlBackground", "TextControlBackgroundPointerOver", "TextControlBackgroundFocused", "TextControlBackgroundDisabled" })
                Set(k, k.EndsWith("Focused") ? new SolidColorBrush(Rgb(0x26)) : field);
            foreach (var k in new[] { "TextControlForeground", "TextControlForegroundPointerOver", "TextControlForegroundFocused", "TextControlHeaderForeground" })
                Set(k, fg);
            foreach (var k in new[] { "TextControlPlaceholderForeground", "TextControlPlaceholderForegroundPointerOver", "TextControlPlaceholderForegroundFocused" })
                Set(k, new SolidColorBrush(Rgb(0x88)));
            foreach (var k in new[] { "TextControlBorderBrush", "TextControlBorderBrushPointerOver" })
                Set(k, new SolidColorBrush(Rgb(0x44)));
            Set("TextControlBorderBrushFocused", Accent());
            foreach (var k in new[] { "ButtonForeground", "ButtonForegroundPointerOver", "ButtonForegroundPressed" })
                Set(k, fg);
            Set("ButtonBackground", new SolidColorBrush(Rgb(0x22)));
            Set("ButtonBackgroundPointerOver", new SolidColorBrush(Rgb(0x33)));
            Set("ButtonBackgroundPressed", new SolidColorBrush(Rgb(0x44)));
            Set("ButtonBorderBrush", new SolidColorBrush(Rgb(0x33)));
        }

        void OpenDrawer()
        {
            if (drawerOpen) return;
            drawerOpen = true;
            modal++;
            pageStack.Clear(); pageStack.Add("root");
            navIndex.Clear(); navScroll.Clear();
            SizeDrawer();
            ApplyDrawerTheme();
            DrawerHost.Visibility = Visibility.Visible;
            RenderDrawerPage(-1);
            Slide(-Drawer.Width - 20, 0, null);
        }

        void CloseDrawer()
        {
            if (!drawerOpen) return;
            DlgAbandon(); // una finestra aperta nel menu si chiude come «Annulla»
            drawerOpen = false;
            draft = null;
            CancelCapture(false, null);
            updChecked = false; // alla prossima apertura il controllo riparte
            StopDiagTimer();
            modal = Math.Max(0, modal - 1);
            if (winDirty) CommitWindowSize();
            FlushCat();
            Slide(0, -Drawer.Width - 20, () => { if (!drawerOpen) DrawerHost.Visibility = Visibility.Collapsed; });
            Shelf.Focus(FocusState.Programmatic); // riporta l'input sulla libreria
        }

        void DrawerGo(string page, int fromIndex)
        {
            navIndex.Add(fromIndex);
            navScroll.Add(DrawerScroll.VerticalOffset);
            pageStack.Add(page);
            if (page == "export") backupInit = false;
            if (page == "import") importDoc = null;
            PageAnim(1);
            RenderDrawerPage(-1);
        }

        void DrawerGoBack()
        {
            if (EditGuard(false)) return;
            if (pageStack.Count <= 1) { CloseDrawer(); return; }
            if (winDirty) CommitWindowSize();
            FlushCat();
            pageStack.RemoveAt(pageStack.Count - 1);
            int idx = navIndex[navIndex.Count - 1]; navIndex.RemoveAt(navIndex.Count - 1);
            double off = navScroll[navScroll.Count - 1]; navScroll.RemoveAt(navScroll.Count - 1);
            PageAnim(-1);
            RenderDrawerPage(idx, off);
        }

        /// <summary>Chiude il pannello e, a chiusura quasi finita, esegue l'azione (le finestre di dialogo si aprono sulla libreria).</summary>
        async void RunAction(Action a)
        {
            CloseDrawer();
            await Task.Delay(180);
            try { a(); } catch (Exception ex) { Log("menu: " + ex.Message); }
        }

        // ------------------------------------------------------------- disegno
        /// <param name="focus">-2: ridisegna mantenendo la riga selezionata; -1: seleziona la prima riga (o l'opzione attiva); altro: indice della riga.</param>
        void RenderDrawerPage(int focus = -2, double? scroll = null)
        {
            string page = pageStack[pageStack.Count - 1];
            bool auto = focus == -2;
            if (auto) focus = navIdx;
            bool noFocus = auto && focus < 0;
            double off = scroll ?? (focus == -1 && !auto ? 0 : DrawerScroll.VerticalOffset);

            if (page != "controls") CancelCapture(false, null);
            // nella pagina di modifica le righe compaiono e spariscono: la selezione si ritrova per nome, non per posizione
            string keep = (page == "edit" || page == "dlg") && navIdx >= 0 && navIdx < navList.Count ? navList[navIdx].Tag as string : null;
            StopDiagTimer();
            int prevNav = navIdx;
            if (prevNav >= 0 && prevNav < navList.Count) PaintNav(navList[prevNav], false); // niente evidenziazioni rimaste sugli elementi riusati (pagina Dimensione)
            navPaint.Clear();
            rowItem.Clear();
            navIdx = -1;
            DrawerList.Children.Clear();
            drawerRows.Clear();
            DrawerButtons.Children.Clear();
            DrawerFooter.Visibility = Visibility.Collapsed;
            DrawerScroll.IsTabStop = false;
            bool root = page == "root";
            DrawerBack.Visibility = pageStack.Count == 1 ? Visibility.Collapsed : Visibility.Visible;
            DrawerTitle.Text = PageTitle(page);
            ToolTipService.SetToolTip(DrawerBack, Loc.T("Indietro"));
            ToolTipService.SetToolTip(DrawerClose, Loc.T("Chiudi"));

            bool onSize = page == "size";
            DrawerScrim.Background = new SolidColorBrush(onSize || page == "grid" || (page == "dlg" && DlgNoDim) ? Colors.Transparent : Color.FromArgb(0x66, 0, 0, 0));

            int selected = -1;
            if (onSize)
            {
                SyncSlider();
                DrawerList.Children.Add(sizeContent);
                DrawerList.Children.Add(MakeRow(DAct(Loc.T("Profili schermo"), "\uE7F4", () => profilesOpen = !profilesOpen, null, true), drawerRows.Count));
                if (profilesOpen)
                {
                    DrawerList.Children.Add(new TextBlock
                    {
                        Text = Loc.T("Per ogni schermo e risoluzione GameShelf ricorda la dimensione delle icone e della finestra (formato: risoluzione@scala/diagonale). Con > è indicato lo schermo in uso."),
                        TextWrapping = TextWrapping.Wrap, FontSize = 13, Opacity = 0.8, Margin = new Thickness(10, 4, 10, 6)
                    });
                    DrawerList.Children.Add(new TextBlock
                    {
                        Text = BuildProfilesText(), TextWrapping = TextWrapping.Wrap, FontSize = 12, IsTextSelectionEnabled = true,
                        FontFamily = new FontFamily("Consolas"), Margin = new Thickness(10, 0, 10, 8)
                    });
                }
            }
            else if (page == "diag") BuildDiagPage();
            else if (page == "restart") BuildRestartPage();
            else if (page == "profiles") BuildProfilesPage();
            else if (page == "controls") BuildShortcutsPage();
            else if (page == "update") BuildUpdatePage();
            else if (page == "updatedetail") BuildUpdateDetailPage();
            else if (page == "clearcache") BuildClearCachePage();
            else if (page == "export") BuildExportPage();
            else if (page == "import") BuildImportPage();
            else if (page == "edit") BuildEditPage();
            else if (page == "dlg") BuildDlgPage();
            else if (page == "discard") BuildDiscardPage();
            else if (page == "gridreset") BuildGridResetPage();
            else
            {
                foreach (var it in DrawerItems(page))
                {
                    if (it.Kind == DK.Section) { DrawerList.Children.Add(MakeSection(it.Text)); continue; }
                    if (it.Kind == DK.Option && selected < 0 && it.On()) selected = drawerRows.Count;
                    DrawerList.Children.Add(it.Kind == DK.Slider ? MakeSliderRow(it, drawerRows.Count) : MakeRow(it, drawerRows.Count));
                }
                if (root) DrawerList.Children.Add(new TextBlock { Text = versionText, FontSize = 12, Opacity = 0.55, Margin = new Thickness(10, 12, 10, 4) });
                if (page == "catedit") BuildCatEditFooter();
            }
            DrawerList.UpdateLayout();
            DrawerScroll.ChangeView(null, off, null, true);

            BuildNavList(page);
            if (navList.Count == 0) return;
            int want;
            if (noFocus) want = Math.Max(0, prevNav);
            else if (onSize || drawerRows.Count == 0) want = 0;
            else want = focus >= 0 ? Math.Min(focus, navList.Count - 1) : selected >= 0 ? selected : 0;
            if (pendingCatFocus != null)
            {
                // dopo aver spostato una categoria il selettore segue la riga, sullo stesso comando
                for (int r = 0; r < drawerRows.Count; r++)
                    if (rowItem.TryGetValue(drawerRows[r], out var ri) && ri.CatId == pendingCatFocus)
                    {
                        want = r; subRowIdx = r; subIdx = Math.Max(0, ri.Subs.FindIndex(x => x.Tag == pendingCatSub));
                        break;
                    }
                pendingCatFocus = null;
            }
            if (keep != null)
            {
                int k = navList.FindIndex(x => x.Tag as string == keep);
                if (k >= 0) want = k;
            }
            SetNav(want);
        }

        // ------------------------------------------------------------- selezione gestita da GameShelf
        // Dentro la Game Bar il focus XAML non è affidabile (si perde quando la Game Bar toglie e ridà l'attivazione al widget):
        // come per la libreria, la riga selezionata la tiene GameShelf e i tasti li legge direttamente. Il focus XAML è solo un tentativo in più.
        readonly List<Control> navList = new List<Control>();
        readonly Dictionary<Control, Action<bool>> navPaint = new Dictionary<Control, Action<bool>>();
        int navIdx = -1;
        bool navHorizontal; // pagine con solo pulsanti in basso (Diagnostica, Riavvia): sinistra/destra cambiano pulsante, su/giù scorrono il testo
        DispatcherTimer commitTimer;
        string pendingCatFocus, pendingCatSub; // riga categoria da riselezionare dopo un ridisegno
        int subIdx = -1, subRowIdx = -1;      // comando attivo dentro una riga categoria (valido per la riga subRowIdx)
        int pendSub = -1; DateTime pendSubT = DateTime.MinValue; // comando toccato con il mouse
        DateTime lastAdj = DateTime.MinValue;
        int lastDir;

        void BuildNavList(string page)
        {
            navList.Clear();
            if (page == "edit" || page == "dlg")
            {
                navList.AddRange(editLines.SelectMany(x => x));
                navHorizontal = false;
                return;
            }
            if (page == "size")
            {
                foreach (var ch in sizeContent.Children)
                {
                    if (ch is Slider sl) navList.Add(sl);
                    else if (ch is StackPanel sp) foreach (var bt in sp.Children.OfType<Button>()) navList.Add(bt);
                }
            }
            navList.AddRange(drawerRows);
            foreach (var bt in DrawerButtons.Children.OfType<Button>()) navList.Add(bt);
            navHorizontal = drawerRows.Count == 0 && page != "size";
        }

        void PaintNav(Control c, bool on)
        {
            if (c == null) return;
            if (navPaint.TryGetValue(c, out var p)) { p(on); return; }
            if (c is Slider sl)
            {
                int i = sizeContent.Children.IndexOf(sl);
                if (i > 0 && sizeContent.Children[i - 1] is TextBlock label)
                {
                    label.Opacity = on ? 1 : 0.6;
                    label.FontWeight = on ? Windows.UI.Text.FontWeights.Bold : Windows.UI.Text.FontWeights.Normal;
                    if (on) label.Foreground = Accent(); else label.ClearValue(TextBlock.ForegroundProperty);
                }
            }
            else if (c is Button b)
            {
                if (on) { b.Background = Accent(); b.Foreground = new SolidColorBrush(Colors.White); }
                else { b.ClearValue(Control.BackgroundProperty); b.ClearValue(Control.ForegroundProperty); }
            }
        }

        void ScrollForNav(int idx)
        {
            if (idx < 0 || idx >= navList.Count) return;
            if (pageStack[pageStack.Count - 1] == "edit" || pageStack[pageStack.Count - 1] == "dlg")
            {
                // le prime e le ultime voci portano la lista in cima o in fondo; in mezzo scorre in anticipo
                if (idx == 0) DrawerScroll.ChangeView(null, 0, null);
                else if (idx >= navList.Count - 2) DrawerScroll.ChangeView(null, DrawerScroll.ScrollableHeight, null);
                else KeepVisible(DrawerScroll, DrawerList, navList[idx]);
                return;
            }
            // Gli ultimi elementi portano la lista in fondo, i primi in cima (la barra di scorrimento è nascosta)
            if (idx < drawerRows.Count && drawerRows.Count > 4)
            {
                if (idx >= drawerRows.Count - 3) { DrawerScroll.ChangeView(null, DrawerScroll.ScrollableHeight, null); return; }
                if (idx <= 1) { DrawerScroll.ChangeView(null, 0, null); return; }
            }
            navList[idx].StartBringIntoView();
        }

        void SetNav(int idx)
        {
            if (navList.Count == 0) return;
            idx = Math.Max(0, Math.Min(navList.Count - 1, idx));
            if (navIdx >= 0 && navIdx < navList.Count && navIdx != idx)
            {
                if (navList[navIdx] is Slider old && old.IsFocusEngaged) old.IsFocusEngaged = false; // lo slider agganciato si rilascia senza toccarne il valore
                PaintNav(navList[navIdx], false);
            }
            navIdx = idx;
            PaintNav(navList[idx], true);
            ScrollForNav(idx);
            navList[idx].Focus(FocusState.Programmatic); // se il focus XAML funziona, meglio; altrimenti si va avanti lo stesso
        }

        /// <summary>Il focus XAML è arrivato su un elemento (mouse, tocco o tastiera): la selezione lo segue.</summary>
        void NavFocused(Control c)
        {
            int i = navList.IndexOf(c);
            if (i < 0 || i == navIdx) return;
            if (navIdx >= 0 && navIdx < navList.Count) PaintNav(navList[navIdx], false);
            navIdx = i;
            PaintNav(c, true);
            ScrollForNav(i);
        }

        /// <summary>Dopo che la Game Bar ridà l'attivazione al widget prova a riportare anche il focus XAML sulla riga selezionata.</summary>
        void FocusNav()
        {
            if (navIdx >= 0 && navIdx < navList.Count) navList[navIdx].Focus(FocusState.Programmatic);
        }

        static void InvokeButton(Button b)
        {
            if (b == null || !b.IsEnabled) return;
            new ButtonAutomationPeer(b).Invoke();
        }

        void AdjustSlider(Slider sl, int dir)
        {
            // Larghezza/Altezza: un click = 1 punto, tenuto premuto = 10 (i tasti ripetuti arrivano a pochi centesimi l'uno dall'altro)
            var now = DateTime.UtcNow;
            double step = (dir == lastDir && (now - lastAdj).TotalMilliseconds < 220) ? 10 : 1;
            lastAdj = now; lastDir = dir;
            sl.Value = Math.Max(sl.Minimum, Math.Min(sl.Maximum, sl.Value + dir * step));
            // la finestra si ridimensiona un attimo dopo l'ultima pressione (con il mouse succede al rilascio)
            if (commitTimer == null)
            {
                commitTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(600) };
                commitTimer.Tick += (s2, e2) => { commitTimer.Stop(); CommitWindowSize(); };
            }
            commitTimer.Stop(); commitTimer.Start();
        }

        static Panel RowOf(Control c) => c?.Parent is StackPanel sp && sp.Orientation == Orientation.Horizontal ? sp : null;

        /// <summary>Tasti con il menu aperto. true se usati.</summary>
        bool DrawerNavKey(VirtualKey key)
        {
            var cur = navIdx >= 0 && navIdx < navList.Count ? navList[navIdx] : null;
            var dir = DirectionFor(key);
            if (pageStack[pageStack.Count - 1] == "dlg") return DlgKey(key, dir, cur);
            if (pageStack[pageStack.Count - 1] == "edit")
            {
                if (dir != null) { EditMove(dir.Value); return true; }
                if (key == VirtualKey.GamepadA || key == VirtualKey.Enter || key == VirtualKey.Space) { EditActivate(cur, key); return true; }
                return false;
            }
            if (dir != null)
            {
                bool vert = dir == FocusNavigationDirection.Up || dir == FocusNavigationDirection.Down;
                if (!vert && cur != null && rowItem.TryGetValue(cur, out var rowIt) && rowIt.Kind == DK.Slider)
                {
                    int sd = dir == FocusNavigationDirection.Right ? 1 : -1;
                    var now = DateTime.UtcNow;
                    int stp = (sd == lastDir && (now - lastAdj).TotalMilliseconds < 220) ? 10 : 1; // tenuto premuto = 10 alla volta
                    lastAdj = now; lastDir = sd;
                    int nv = Math.Max(rowIt.Min, Math.Min(rowIt.Max, rowIt.Get() + sd * stp));
                    if (nv != rowIt.Get()) rowIt.Set(nv);
                    RenderDrawerPage();
                    return true;
                }
                if (!vert && cur != null && rowItem.TryGetValue(cur, out var catIt) && catIt.Kind == DK.CatRow)
                {
                    int k = subRowIdx == navIdx ? subIdx : catIt.SubDef;
                    k = Math.Max(0, Math.Min(catIt.Subs.Count - 1, k + (dir == FocusNavigationDirection.Right ? 1 : -1)));
                    subIdx = k; subRowIdx = navIdx;
                    RenderDrawerPage();
                    return true;
                }
                if (!vert && cur != null && rowItem.TryGetValue(cur, out var stepItem) && stepItem.Kind == DK.Step)
                {
                    stepItem.Step(dir == FocusNavigationDirection.Right ? 1 : -1);
                    RenderDrawerPage();
                    return true;
                }
                if (cur is Slider sl && !vert) { AdjustSlider(sl, dir == FocusNavigationDirection.Right ? 1 : -1); return true; }
                if (navHorizontal)
                {
                    if (vert) DrawerScroll.ChangeView(null, DrawerScroll.VerticalOffset + (dir == FocusNavigationDirection.Down ? 90 : -90), null);
                    else SetNav(navIdx + (dir == FocusNavigationDirection.Right ? 1 : -1));
                    return true;
                }
                // pulsanti affiancati (Dimensione: «Icone predefinite» e «Fatto»): sinistra/destra passano da uno all'altro, su/giù saltano oltre la riga
                var row = RowOf(cur);
                if (!vert)
                {
                    if (row != null)
                    {
                        int n = navIdx + (dir == FocusNavigationDirection.Right ? 1 : -1);
                        if (n >= 0 && n < navList.Count && RowOf(navList[n]) == row) SetNav(n);
                    }
                    return true; // anche sinistra/destra sulle righe: non devono passare alla Game Bar
                }
                int d = dir == FocusNavigationDirection.Down ? 1 : -1;
                int j = navIdx + d;
                while (row != null && j >= 0 && j < navList.Count && RowOf(navList[j]) == row) j += d;
                if (j < 0 || j >= navList.Count) return true;
                var rj = RowOf(navList[j]);
                if (rj != null && d < 0) while (j > 0 && RowOf(navList[j - 1]) == rj) j--; // salendo su una riga di pulsanti si arriva al primo
                SetNav(j);
                return true;
            }
            switch (key)
            {
                case VirtualKey.GamepadA:
                case VirtualKey.Enter:
                case VirtualKey.Space:
                    InvokeButton(cur as Button);
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------- pagine con testo e pulsanti in basso
        DispatcherTimer diagTimer;

        void StopDiagTimer() { diagTimer?.Stop(); diagTimer = null; }

        Button FooterButton(string text, Action click, bool enabled = true)
        {
            var b = new Button { Content = text, FontSize = 14, MinHeight = 38, Padding = new Thickness(14, 4, 14, 4), IsEnabled = enabled };
            SoftFocus(b);
            b.Click += (s, e) => click();
            DrawerButtons.Children.Add(b);
            DrawerFooter.Visibility = Visibility.Visible;
            return b;
        }

        static async void Flash(Button b, string text)
        {
            var old = b.Content;
            b.Content = text;
            await Task.Delay(1500);
            b.Content = old;
        }

        void BuildDiagPage()
        {
            bool off = user.DiagOff;
            DrawerList.Children.Add(new TextBlock
            {
                Text = off ? Loc.T("La diagnostica è disattivata. Premi Attiva per riprendere a registrare.")
                           : Loc.T("Mostra cosa ha trovato GameShelf per ogni client e se riceve tastiera e controller. Se manca qualcosa, premi Copia o Salva e invia il testo."),
                TextWrapping = TextWrapping.Wrap, FontSize = 14, Opacity = 0.8, Margin = new Thickness(10, 8, 10, 8)
            });
            if (!off)
            {
                var box = new TextBlock
                {
                    Text = BuildDiagText(), TextWrapping = TextWrapping.Wrap, FontSize = 12, IsTextSelectionEnabled = true,
                    FontFamily = new FontFamily("Consolas"), Margin = new Thickness(10, 0, 10, 8)
                };
                DrawerList.Children.Add(box);
                diagTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
                diagTimer.Tick += (s, e) => { var t = BuildDiagText(); if (t != box.Text) box.Text = t; };
                diagTimer.Start();
            }
            var copy = FooterButton(Loc.T("Copia"), async () => { var err = await CopyTextAsync(BuildDiagText()); Flash(copyBtn, err == null ? Loc.T("Copiato") : Loc.T("Non riuscito")); }, !off);
            copyBtn = copy;
            var save = FooterButton(Loc.T("Salva"), async () => { await SaveDiagAsync(); Flash(saveBtn, lastSaveError == null ? Loc.T("Salvato") : Loc.T("Non riuscito")); }, !off);
            saveBtn = save;
            FooterButton(Loc.T(off ? "Attiva" : "Disattiva"), () => { DiagToggle_Click(null, null); RenderDrawerPage(0); });
        }
        Button copyBtn, saveBtn;

        void BuildRestartPage()
        {
            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.T("Vuoi riavviare la Game Bar?"), TextWrapping = TextWrapping.Wrap, FontSize = 16, Margin = new Thickness(10, 12, 10, 8)
            });
            FooterButton(Loc.T("Annulla"), () => DrawerGoBack());
            FooterButton(Loc.T("Riavvia"), () => { CloseDrawer(); DoRestartBar(); });
        }

        void BuildProfilesPage()
        {
            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.T("Per ogni schermo e risoluzione GameShelf ricorda la dimensione delle icone e della finestra (formato: risoluzione@scala/diagonale). Con > è indicato lo schermo in uso."),
                TextWrapping = TextWrapping.Wrap, FontSize = 14, Opacity = 0.8, Margin = new Thickness(10, 8, 10, 8)
            });
            DrawerList.Children.Add(new TextBlock
            {
                Text = BuildProfilesText(), TextWrapping = TextWrapping.Wrap, FontSize = 12, IsTextSelectionEnabled = true,
                FontFamily = new FontFamily("Consolas"), Margin = new Thickness(10, 0, 10, 8)
            });
            FooterButton(Loc.T("Chiudi"), () => DrawerGoBack());
        }

        void BuildClearCachePage()
        {
            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.T("Elimina tutte le copertine e le icone salvate. Si riscaricano quando servono. Le copertine scelte da file andranno scelte di nuovo."),
                TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(10, 12, 10, 8)
            });
            FooterButton(Loc.T("Annulla"), () => DrawerGoBack());
            FooterButton(Loc.T("Svuota"), () => { CloseDrawer(); DoClearCache(); });
        }

        static TextBlock MakeSection(string text) => new TextBlock
        {
            Text = text.ToUpperInvariant(), FontSize = 12, FontWeight = Windows.UI.Text.FontWeights.SemiBold,
            Opacity = 0.6, Margin = new Thickness(10, 14, 10, 4)
        };

        Button MakeRow(DItem it, int index)
        {
            var transparent = new SolidColorBrush(Colors.Transparent);
            var b = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                MinHeight = 46, Padding = new Thickness(10, 4, 10, 4),
                Background = transparent, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(6),
                UseSystemFocusVisuals = false,
                FocusVisualPrimaryThickness = new Thickness(0), FocusVisualSecondaryThickness = new Thickness(0),
                IsEnabled = it.Enabled == null || it.Enabled()
            };
            b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80));
            b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80));
            b.Resources["ButtonBackgroundDisabled"] = transparent;
            b.Resources["ButtonBorderBrushPointerOver"] = transparent;
            b.Resources["ButtonBorderBrushPressed"] = transparent;
            b.Resources["ButtonBorderBrushDisabled"] = transparent;

            var g = new Grid { ColumnSpacing = 10 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            bool optOn = it.Kind == DK.Option && it.On();
            string glyph = it.Kind == DK.Option ? (optOn ? "" : null) : it.Glyph;
            if (glyph != null)
            {
                var icon = new FontIcon { Glyph = glyph, FontSize = 17, VerticalAlignment = VerticalAlignment.Center };
                if (optOn) icon.Foreground = Accent();
                g.Children.Add(icon);
            }

            var tx = new TextBlock
            {
                Text = it.Text, FontSize = 15, VerticalAlignment = VerticalAlignment.Center,
                TextWrapping = TextWrapping.Wrap, MaxLines = string.IsNullOrEmpty(it.Sub) ? 2 : 8, TextTrimming = TextTrimming.CharacterEllipsis,
                FontWeight = optOn ? Windows.UI.Text.FontWeights.SemiBold : Windows.UI.Text.FontWeights.Normal
            };
            if (!string.IsNullOrEmpty(it.Sub))
            {
                tx.Inlines.Add(new Windows.UI.Xaml.Documents.LineBreak());
                tx.Inlines.Add(new Windows.UI.Xaml.Documents.Run { Text = it.Sub, FontSize = 12, FontWeight = Windows.UI.Text.FontWeights.Normal });
            }
            Grid.SetColumn(tx, 1);
            g.Children.Add(tx);

            if (it.Kind == DK.Nav || it.Kind == DK.Slot)
            {
                string v = it.Value?.Invoke();
                if (!string.IsNullOrEmpty(v))
                {
                    bool slot = it.Kind == DK.Slot, set = slot && it.On != null && it.On();
                    var val = new TextBlock
                    {
                        Text = v, FontSize = slot ? 14 : 13, Opacity = slot ? (set ? 1 : 0.5) : 0.6, MaxWidth = slot ? 150 : 130,
                        TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                        FontWeight = set ? Windows.UI.Text.FontWeights.SemiBold : Windows.UI.Text.FontWeights.Normal
                    };
                    Grid.SetColumn(val, 2);
                    g.Children.Add(val);
                }
            }
            Action<bool> paintShapes = null;
            if (it.Kind == DK.Step && it.Shapes != null)
            {
                int cur = it.StepIndex();
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10, VerticalAlignment = VerticalAlignment.Center };
                var boxes = new List<Border>();
                for (int k = 0; k < it.Shapes.Length; k++)
                {
                    var sh = new Border { Width = it.Shapes[k].W, Height = it.Shapes[k].H, BorderThickness = new Thickness(2), CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Opacity = k == cur ? 1 : 0.45 };
                    boxes.Add(sh); sp.Children.Add(sh);
                }
                paintShapes = on =>
                {
                    var c = on ? Colors.White : ActualTheme == ElementTheme.Light ? Colors.Black : Colors.White;
                    for (int k = 0; k < boxes.Count; k++)
                    {
                        boxes[k].BorderBrush = new SolidColorBrush(c);
                        boxes[k].Background = k == cur ? new SolidColorBrush(c) : new SolidColorBrush(Colors.Transparent);
                    }
                };
                paintShapes(false);
                Grid.SetColumn(sp, 2); Grid.SetColumnSpan(sp, 2);
                g.Children.Add(sp);
            }
            else if (it.Kind == DK.Step)
            {
                bool auto = it.AutoOn != null && it.AutoOn();
                string sv = it.StepText?.Invoke() ?? "";
                var val = new TextBlock
                {
                    Text = auto ? "AUTO · " + sv : "\u25C0  " + sv + "  \u25B6", FontSize = 14, MaxWidth = 170,
                    TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center,
                    FontWeight = Windows.UI.Text.FontWeights.SemiBold, Opacity = auto ? 0.8 : 1
                };
                Grid.SetColumn(val, 2); Grid.SetColumnSpan(val, 2);
                g.Children.Add(val);
            }
            Action<bool> paint = null;
            var subBox = new List<Border>();
            if (it.Kind == DK.CatRow)
            {
                var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
                for (int k = 0; k < it.Subs.Count; k++)
                {
                    int kk = k; var sub = it.Subs[k];
                    UIElement inner;
                    if (sub.Switch != null) inner = MakeSwitch(sub.Switch(), out paint);
                    else inner = new FontIcon { Glyph = sub.Glyph, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
                    var box = new Border
                    {
                        MinWidth = 32, Height = 30, Padding = new Thickness(3), CornerRadius = new CornerRadius(5), Child = inner,
                        BorderThickness = new Thickness(2), BorderBrush = new SolidColorBrush(Colors.Transparent), Background = new SolidColorBrush(Colors.Transparent)
                    };
                    if (sub.Lit != null && sub.Lit()) box.Background = Accent(); // sagoma accesa (es. collegamento attivo)
                    box.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((s2, e2) => { pendSub = kk; pendSubT = DateTime.UtcNow; }), true);
                    subBox.Add(box);
                    sp.Children.Add(box);
                }
                Grid.SetColumn(sp, 2); Grid.SetColumnSpan(sp, 2);
                g.Children.Add(sp);
            }
            if (it.Kind == DK.Nav)
            {
                var chev = new FontIcon { Glyph = "", FontSize = 12, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center };
                Grid.SetColumn(chev, 3);
                g.Children.Add(chev);
            }

            if (it.Kind == DK.Toggle)
            {
                var sw = MakeSwitch(it.On(), out paint);
                Grid.SetColumn(sw, 3);
                g.Children.Add(sw);
            }
            b.Content = g;

            Action<bool> hl = on =>
            {
                if (on) { b.Background = Accent(); b.Foreground = new SolidColorBrush(Colors.White); }
                else { b.Background = transparent; b.ClearValue(Control.ForegroundProperty); }
                paint?.Invoke(on);
                paintShapes?.Invoke(on);
                if (subBox.Count > 0)
                {
                    int act = subRowIdx == navList.IndexOf(b) ? subIdx : it.SubDef;
                    for (int k = 0; k < subBox.Count; k++)
                        subBox[k].BorderBrush = new SolidColorBrush(on && k == act ? Colors.White : Colors.Transparent);
                }
            };
            navPaint[b] = hl;
            b.GotFocus += (s, e) => NavFocused(b);
            b.LostFocus += (s, e) => { if (navList.IndexOf(b) != navIdx) hl(false); };
            b.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((s, e) =>
            {
                lastPressT = DateTime.UtcNow;
                lastPressFrac = b.ActualWidth > 0 ? e.GetCurrentPoint(b).Position.X / b.ActualWidth : 0.5;
            }), true);
            b.Click += (s, e) => OnRow(it, index);
            rowItem[b] = it;
            drawerRows.Add(b); // le righe selezionabili, nell'ordine in cui compaiono
            return b;
        }

        /// <summary>Riga con uno slide: mouse/tocco trascinano, sinistra/destra cambiano di 1 (tenuti premuti di 10).</summary>
        Button MakeSliderRow(DItem it, int index)
        {
            var transparent = new SolidColorBrush(Colors.Transparent);
            var b = new Button
            {
                HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                MinHeight = 40, Padding = new Thickness(10, 2, 10, 2), Background = transparent, BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(6), UseSystemFocusVisuals = false,
                FocusVisualPrimaryThickness = new Thickness(0), FocusVisualSecondaryThickness = new Thickness(0)
            };
            b.Resources["ButtonBackgroundPointerOver"] = transparent;
            b.Resources["ButtonBackgroundPressed"] = transparent;
            b.Resources["ButtonBorderBrushPointerOver"] = transparent;
            b.Resources["ButtonBorderBrushPressed"] = transparent;

            var g = new Grid { ColumnSpacing = 12, Margin = new Thickness(22, 0, 0, 0) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var track = new Grid { Height = 28, VerticalAlignment = VerticalAlignment.Center, Background = transparent };
            var rail = new Border { Height = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Background = new SolidColorBrush(Color.FromArgb(0x55, 0x90, 0x90, 0x90)) };
            var fill = new Border { Height = 4, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left, Background = Accent() };
            var thumb = new Ellipse { Width = 16, Height = 16, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center, Fill = Accent() };
            track.Children.Add(rail); track.Children.Add(fill); track.Children.Add(thumb);
            var val = new TextBlock { FontSize = 14, MinWidth = 54, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, FontWeight = Windows.UI.Text.FontWeights.SemiBold };
            Grid.SetColumn(val, 1);
            g.Children.Add(track); g.Children.Add(val);
            b.Content = g;

            Action refresh = () =>
            {
                int v = Math.Max(it.Min, Math.Min(it.Max, it.Get()));
                double f = (v - it.Min) / (double)Math.Max(1, it.Max - it.Min);
                double w = Math.Max(0, track.ActualWidth - 16);
                fill.Width = f * w + 8;
                thumb.Margin = new Thickness(f * w, 0, 0, 0);
                val.Text = it.Fmt != null ? it.Fmt(v) : v + (it.Sub ?? "%");
            };
            track.SizeChanged += (s, e) => refresh();
            refresh();

            bool drag = false;
            Action<PointerRoutedEventArgs> setFrom = e =>
            {
                double w = track.ActualWidth - 16;
                if (w <= 0) return;
                double f = Math.Max(0, Math.Min(1, (e.GetCurrentPoint(track).Position.X - 8) / w));
                int v = (int)Math.Round(it.Min + f * (it.Max - it.Min));
                if (v != it.Get()) it.Set(v);
                refresh();
            };
            // i gestori stanno sulla riga (il pulsante si prende il puntatore): conta solo la pressione sopra lo slide
            b.AddHandler(UIElement.PointerPressedEvent, new PointerEventHandler((s, e) =>
            {
                var pt = e.GetCurrentPoint(track).Position;
                if (pt.X < -6 || pt.X > track.ActualWidth + 6 || pt.Y < -6 || pt.Y > track.ActualHeight + 6) return;
                drag = true; setFrom(e);
            }), true);
            b.AddHandler(UIElement.PointerMovedEvent, new PointerEventHandler((s, e) => { if (drag) setFrom(e); }), true);
            PointerEventHandler end = (s, e) =>
            {
                if (!drag) return;
                drag = false;
                var idx = navList.IndexOf(b);
                _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Low, () => RenderDrawerPage(idx >= 0 ? idx : -2)); // ridisegna le righe che dipendono dal valore
            };
            b.AddHandler(UIElement.PointerReleasedEvent, end, true);
            b.AddHandler(UIElement.PointerCanceledEvent, end, true);
            b.AddHandler(UIElement.PointerCaptureLostEvent, end, true);

            Action<bool> hl = on =>
            {
                b.Background = on ? new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)) : transparent;
                var white = new SolidColorBrush(Colors.White);
                fill.Background = on ? Accent() : new SolidColorBrush(Color.FromArgb(0xAA, 0x60, 0x90, 0xC0));
                thumb.Fill = on ? white : (Brush)Accent();
                thumb.Stroke = on ? Accent() : null; thumb.StrokeThickness = on ? 2 : 0;
                val.Opacity = on ? 1 : 0.8;
            };
            navPaint[b] = hl;
            hl(false);
            b.GotFocus += (s, e) => NavFocused(b);
            b.LostFocus += (s, e) => { if (navList.IndexOf(b) != navIdx) hl(false); };
            rowItem[b] = it;
            drawerRows.Add(b);
            return b;
        }

        static Border MakeSwitch(bool on, out Action<bool> paint)
        {
            var knob = new Ellipse
            {
                Width = 10, Height = 10, VerticalAlignment = VerticalAlignment.Center,
                HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left,
                Margin = new Thickness(3, 0, 3, 0)
            };
            var sw = new Border
            {
                Width = 36, Height = 20, CornerRadius = new CornerRadius(10), BorderThickness = new Thickness(1.5),
                Child = knob, VerticalAlignment = VerticalAlignment.Center
            };
            var white = new SolidColorBrush(Colors.White);
            var grey = new SolidColorBrush(Color.FromArgb(0xCC, 0x90, 0x90, 0x90));
            paint = focused =>
            {
                if (focused)
                {
                    sw.Background = on ? (Brush)white : new SolidColorBrush(Colors.Transparent);
                    sw.BorderBrush = white;
                    knob.Fill = on ? Accent() : white;
                }
                else
                {
                    sw.Background = on ? Accent() : new SolidColorBrush(Colors.Transparent);
                    sw.BorderBrush = on ? Accent() : grey;
                    knob.Fill = on ? white : grey;
                }
            };
            paint(false);
            return sw;
        }

        void OnRow(DItem it, int index)
        {
            switch (it.Kind)
            {
                case DK.Nav: it.Do?.Invoke(); DrawerGo(it.Page, index); break;
                case DK.Option: it.Do(); DrawerGoBack(); break;
                case DK.Toggle: it.Do(); RenderDrawerPage(index); break;
                case DK.Slider: break;
                case DK.CatRow:
                    {
                        bool pointer = (DateTime.UtcNow - pendSubT).TotalMilliseconds < 400 && pendSub >= 0;
                        int k = pointer ? pendSub : (subRowIdx == navIdx && subIdx >= 0 ? subIdx : it.SubDef);
                        k = Math.Max(0, Math.Min(it.Subs.Count - 1, k));
                        pendSub = -1;
                        it.Subs[k].Do?.Invoke();
                        break;
                    }
                case DK.Step:
                    {
                        // mouse/tocco: a destra della riga ▶ aumenta, poco prima ◀ diminuisce; altrove (e con A) si attiva AUTO
                        bool pointer = (DateTime.UtcNow - lastPressT).TotalMilliseconds < 400;
                        if (it.AutoToggle == null) it.Step(1); // riga che cicla: A o clic passano al valore dopo
                        else if (pointer && lastPressFrac > 0.82) it.Step(1);
                        else if (pointer && lastPressFrac > 0.62) it.Step(-1);
                        else it.AutoToggle?.Invoke();
                        RenderDrawerPage();
                        break;
                    }
                default:
                    it.Do();
                    if (it.Stay) RenderDrawerPage(index);
                    break;
            }
        }

        // ------------------------------------------------------------- animazioni
        void Slide(double from, double to, Action done)
        {
            var a = new DoubleAnimation
            {
                From = from, To = to, Duration = TimeSpan.FromMilliseconds(170),
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut }
            };
            Storyboard.SetTarget(a, DrawerShift);
            Storyboard.SetTargetProperty(a, "X");
            var sb = new Storyboard();
            sb.Children.Add(a);
            if (done != null) sb.Completed += (s, e) => done();
            sb.Begin();
        }

        void PageAnim(int dir)
        {
            var tt = DrawerList.RenderTransform as TranslateTransform;
            if (tt == null) DrawerList.RenderTransform = tt = new TranslateTransform();
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var ax = new DoubleAnimation { From = dir * 36, To = 0, Duration = TimeSpan.FromMilliseconds(150), EasingFunction = ease };
            Storyboard.SetTarget(ax, tt);
            Storyboard.SetTargetProperty(ax, "X");
            var ao = new DoubleAnimation { From = 0, To = 1, Duration = TimeSpan.FromMilliseconds(150) };
            Storyboard.SetTarget(ao, DrawerList);
            Storyboard.SetTargetProperty(ao, "Opacity");
            var sb = new Storyboard();
            sb.Children.Add(ax); sb.Children.Add(ao);
            sb.Begin();
        }
    }
}
