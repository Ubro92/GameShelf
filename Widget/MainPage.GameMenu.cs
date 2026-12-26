using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.Foundation;
using Windows.System;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace GameShelf.Widget
{
    /// <summary>
    /// Menu del gioco: due pannelli dentro la pagina (menu e sottomenu a cascata), con lo stile del menu principale.
    /// La selezione la gestisce GameShelf, come nel menu laterale; «indietro» chiude prima il sottomenu.
    /// </summary>
    public sealed partial class MainPage
    {
        const double GmWidth = 230;

        bool gmOpen, gmLevelDirty;
        GameVM gmVm;
        string gmSub;                       // null | "fx" | "cat" | "fire" | "smoke" (le ultime due sono pagine dentro "fx")
        Rect gmTile;                        // la tessera, nelle coordinate della pagina: il menu si appoggia a un suo lato
        DateTime gmOpened;
        readonly List<Control> gmMain = new List<Control>();
        readonly List<Control> gmSubItems = new List<Control>();
        readonly Dictionary<Control, Action<bool>> gmPaint = new Dictionary<Control, Action<bool>>();
        string gmKey, gmSubKey;             // riga selezionata nei due pannelli
        ScrollViewer gmMainScroll, gmSubScroll;

        // ------------------------------------------------------------- apertura e chiusura
        void ShowGameMenu(GridViewItem c)
        {
            if (gmOpen || drawerOpen || modal > 0 || !(c.Content is GameVM vm)) return;
            int i = items.IndexOf(vm);
            if (i >= 0) Select(i); // l'anteprima dell'effetto si vede sul gioco selezionato
            var tile = (i >= 0 ? Shelf.ContainerFromItem(vm) as GridViewItem : null) ?? c;
            var p = tile.TransformToVisual(RootGrid).TransformPoint(new Point(0, 0));
            gmTile = new Rect(p.X, p.Y, tile.ActualWidth, tile.ActualHeight);

            gmVm = vm; gmSub = null; gmKey = "play"; gmSubKey = null;
            gmMainScroll = gmSubScroll = null;
            gmOpen = true;
            gmOpened = DateTime.UtcNow;
            modal++;
            GameMenuHost.Visibility = Visibility.Visible;
            RenderGameMenu();
        }

        void CloseGameMenu()
        {
            if (!gmOpen) return;
            gmOpen = false;
            modal = Math.Max(0, modal - 1);
            GameMenuCanvas.Children.Clear();
            gmMain.Clear(); gmSubItems.Clear(); gmPaint.Clear();
            GameMenuHost.Visibility = Visibility.Collapsed;
            if (gmLevelDirty) { gmLevelDirty = false; _ = SaveUser(); }
            Shelf.Focus(FocusState.Programmatic);
        }

        void GameMenuScrim_Tapped(object s, TappedRoutedEventArgs e) { e.Handled = true; CloseGameMenu(); }
        void GameMenuScrim_RightTapped(object s, RightTappedRoutedEventArgs e) { e.Handled = true; CloseGameMenu(); }

        void OpenGameSub(string sub)
        {
            gmSub = sub; gmSubKey = null; gmSubScroll = null;
            RenderGameMenu();
        }

        void CloseGameSub()
        {
            if (gmSub == "fire" || gmSub == "smoke") // si torna alla pagina dell'effetto, sulla voce da cui si era entrati
            {
                gmSubKey = gmSub == "fire" ? "colfire" : "colsmoke";
                gmSub = "fx"; gmSubScroll = null;
                RenderGameMenu();
                return;
            }
            gmKey = gmSub; // si torna sulla voce da cui si era entrati
            gmSub = null; gmSubKey = null; gmSubScroll = null;
            RenderGameMenu();
        }

        /// <summary>Chiude il menu e poi esegue l'azione (le finestre di dialogo si aprono sulla libreria).</summary>
        async void GameAction(Action a)
        {
            CloseGameMenu();
            await Task.Delay(120);
            try { a(); } catch (Exception ex) { Log("menu gioco: " + ex.Message); }
        }

        // ------------------------------------------------------------- disegno
        (Border Panel, ScrollViewer Scroll, StackPanel List) GameMenuPanel(double width)
        {
            var list = new StackPanel { Padding = new Thickness(5) };
            var scroll = new ScrollViewer
            {
                Content = list, VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, VerticalScrollMode = ScrollMode.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, HorizontalScrollMode = ScrollMode.Disabled, IsTabStop = false
            };
            var inner = new Border { Child = scroll, Background = DrawerInner.Background, CornerRadius = new CornerRadius(8) }; // stesso sfondo del menu principale
            var panel = new Border
            {
                Child = inner, Width = width, Background = Drawer.Background, BorderBrush = Drawer.BorderBrush,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8)
            };
            return (panel, scroll, list);
        }

        Button GameMenuRow(List<Control> nav, StackPanel host, string key, string text, string glyph, Action click,
            bool chevron = false, bool check = false, bool? sw = null)
        {
            var transparent = new SolidColorBrush(Colors.Transparent);
            var b = new Button
            {
                Tag = key, HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                MinHeight = 40, Padding = new Thickness(8, 4, 8, 4), Background = transparent, BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(6), UseSystemFocusVisuals = false,
                FocusVisualPrimaryThickness = new Thickness(0), FocusVisualSecondaryThickness = new Thickness(0)
            };
            b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80));
            b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80));
            b.Resources["ButtonBorderBrushPointerOver"] = transparent;
            b.Resources["ButtonBorderBrushPressed"] = transparent;

            var g = new Grid { ColumnSpacing = 10 };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            if (glyph != null) g.Children.Add(new FontIcon { Glyph = glyph, FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            var tx = new TextBlock { Text = text, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            Grid.SetColumn(tx, 1);
            g.Children.Add(tx);

            Action<bool> paintSwitch = null;
            FrameworkElement right = null;
            if (sw != null) right = MakeSwitch(sw.Value, out paintSwitch);
            else if (chevron) right = new FontIcon { Glyph = "", FontSize = 11, Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center };
            else if (check) right = new FontIcon { Glyph = "", FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            if (right != null) { Grid.SetColumn(right, 2); g.Children.Add(right); }
            b.Content = g;

            gmPaint[b] = on =>
            {
                if (on) { b.Background = Accent(); b.Foreground = new SolidColorBrush(Colors.White); }
                else
                {
                    bool parent = gmSub != null && nav == gmMain && key == gmSub; // voce del sottomenu aperto
                    b.Background = parent ? new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)) : transparent;
                    b.ClearValue(Control.ForegroundProperty);
                }
                paintSwitch?.Invoke(on);
            };
            b.Click += (s, e) =>
            {
                if (nav == gmMain) gmKey = key; else gmSubKey = key;
                click();
            };
            nav.Add(b);
            host.Children.Add(b);
            return b;
        }

        void RenderGameMenu()
        {
            if (!gmOpen) return;
            var g = gmVm.G;
            double mainOff = gmMainScroll?.VerticalOffset ?? 0, subOff = gmSubScroll?.VerticalOffset ?? 0;
            GameMenuCanvas.Children.Clear();
            gmMain.Clear(); gmSubItems.Clear(); gmPaint.Clear();

            double w = ActualWidth, h = ActualHeight, width = Math.Min(GmWidth, w - 12);

            // --- un solo pannello: il menu del gioco, oppure (Effetto, Categorie) una sua pagina con la freccia indietro
            var main = GameMenuPanel(width);
            if (gmSub == null) gmMainScroll = main.Scroll; else gmSubScroll = main.Scroll;
            var vm = gmVm;
            if (gmSub != null)
            {
                var inner = (Border)main.Panel.Child; // il titolo sta fuori dalla parte che scorre
                main.Panel.Child = null;
                // Grid e non StackPanel: la parte che scorre deve avere un'altezza finita, altrimenti la lista viene tagliata e non scorre
                var shell = new Grid();
                shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                var head = GameSubHeader(gmSub == "fx" ? Loc.T("Effetto") : gmSub == "fire" ? Loc.T("Colore fiamme") : gmSub == "smoke" ? Loc.T("Colore fumo") : Loc.T("Categorie"));
                shell.Children.Add(head);
                Grid.SetRow(inner, 1);
                shell.Children.Add(inner);
                main.Panel.Child = shell;
                if (gmSub == "fx") BuildEffectSub(main.List, g);
                else if (gmSub == "fire" || gmSub == "smoke") BuildColorSub(main.List, g, gmSub);
                else BuildCategorySub(main.List, g);
            }
            else {
            GameMenuRow(gmMain, main.List, "play", Loc.T("Avvia"), "", () => GameAction(async () => await LaunchAsync(vm)));
            GameMenuRow(gmMain, main.List, "cover", Loc.T("Cerca copertina"), "", () => GameAction(async () => await PickCoverAsync(g)));
            // con una GIF già scelta la voce attiva/disattiva l'animazione (i file restano); senza, apre la scelta del file
            if (GifKeysOf(g.Id).Count > 0)
                GameMenuRow(gmMain, main.List, "gif", Loc.T("Animazione GIF"), "",
                    async () => { await SetGifEnabledAsync(g.Id, user.GifOff.Contains(g.Id)); RenderGameMenu(); }, sw: !user.GifOff.Contains(g.Id));
            else
                GameMenuRow(gmMain, main.List, "gif", Loc.T("Animazione GIF"), "", () => GameAction(async () => await PickGifAsync(g)));
            GameMenuRow(gmMain, main.List, "fx", Loc.T("Effetto"), "", () => OpenGameSub("fx"), chevron: true);
            if (user.CatOn)
                GameMenuRow(gmMain, main.List, "cat", Loc.T("Categorie"), "", () => OpenGameSub("cat"), chevron: true);
            bool hidden = user.Hidden.Contains(g.Id);
            GameMenuRow(gmMain, main.List, "hide", Loc.T(hidden ? "Mostra nella libreria" : "Nascondi"), hidden ? "" : "",
                () => GameAction(async () =>
                {
                    if (hidden) user.Hidden.Remove(g.Id); else user.Hidden.Add(g.Id);
                    await SaveUser();
                    Rebuild();
                }));
            GameMenuRow(gmMain, main.List, "edit", Loc.T("Avanzate"), "", () => { CloseGameMenu(); OpenEditFromGame(g); });
            if (g.Source == "manual")
                GameMenuRow(gmMain, main.List, "remove", Loc.T("Rimuovi"), "", () => GameAction(() => RemoveGameAsync(g)));

            }
            PlaceGamePanel(main.Panel, width, gmTile);

            GameMenuCanvas.UpdateLayout();
            if (gmSub == null) { gmMainScroll.ChangeView(null, mainOff, null, true); gmSubScroll = null; }
            else gmSubScroll.ChangeView(null, subOff, null, true);

            var active = gmSub == null ? gmMain : gmSubItems;
            var key = gmSub == null ? gmKey : gmSubKey;
            var want = active.FirstOrDefault(c => (string)c.Tag == key)
                       ?? (gmSub == "fx" ? active.FirstOrDefault(c => (string)c.Tag == "fx:" + CurrentEffect(g)) : null)
                       ?? (gmSub == "fire" || gmSub == "smoke" ? active.FirstOrDefault(c => (string)c.Tag == gmSub + ":" + ColorKeyOf(g, gmSub)) : null)
                       ?? active.FirstOrDefault();
            foreach (var c in gmMain.Concat(gmSubItems)) if (c != want) gmPaint[c](false);
            SelectGameRow(want);
        }

        /// <summary>
        /// Appoggia il pannello a un lato della tessera: prima a destra, poi a sinistra, sotto, sopra, scegliendo il primo in cui
        /// entra tutto. Se non entra da nessuna parte usa il lato più capiente e riduce l'altezza (la lista scorre).
        /// </summary>
        static Size Room(double w, double h) => new Size(Math.Max(0, w), Math.Max(0, h)); // Size non accetta valori negativi (tessere sul bordo)

        void PlaceGamePanel(Border panel, double width, Rect tile)
        {
            const double Gap = 8, Edge = 6;
            double w = ActualWidth, h = ActualHeight;
            panel.MaxHeight = Math.Max(120, h - 2 * Edge);
            GameMenuCanvas.Children.Add(panel);
            panel.Measure(new Size(width, panel.MaxHeight));
            double ph = Math.Min(panel.DesiredSize.Height, panel.MaxHeight);

            // spazio libero (larghezza, altezza) per lato
            var room = new Dictionary<string, Size>
            {
                ["r"] = Room(w - tile.Right - Gap - Edge, h - 2 * Edge),
                ["l"] = Room(tile.Left - Gap - Edge, h - 2 * Edge),
                ["b"] = Room(w - 2 * Edge, h - tile.Bottom - Gap - Edge),
                ["t"] = Room(w - 2 * Edge, tile.Top - Gap - Edge)
            };
            string side = new[] { "r", "l", "b", "t" }.FirstOrDefault(k => room[k].Width >= width && room[k].Height >= ph);
            if (side == null)
                side = room.OrderByDescending(kv => Math.Min(kv.Value.Width, width) * Math.Min(kv.Value.Height, ph)).First().Key;
            double hh = Math.Min(ph, Math.Max(80, room[side].Height));
            panel.MaxHeight = hh;
            double x, y;
            switch (side)
            {
                case "r": x = tile.Right + Gap; y = tile.Top; break;
                case "l": x = tile.Left - Gap - width; y = tile.Top; break;
                case "b": x = tile.Left; y = tile.Bottom + Gap; break;
                default: x = tile.Left; y = tile.Top - Gap - hh; break;
            }
            Canvas.SetLeft(panel, Math.Max(Edge, Math.Min(x, w - width - Edge)));
            Canvas.SetTop(panel, Math.Max(Edge, Math.Min(y, h - hh - Edge)));
        }

        /// <summary>Titolo della pagina dentro il pannello (Effetto, Categorie), con la freccia per tornare al menu.</summary>
        FrameworkElement GameSubHeader(string title)
        {
            var g = new Grid { Padding = new Thickness(8, 6, 8, 6), ColumnSpacing = 10, Background = new SolidColorBrush(Colors.Transparent) };
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            g.Children.Add(new FontIcon { Glyph = "\uE72B", FontSize = 15, VerticalAlignment = VerticalAlignment.Center });
            var t = new TextBlock { Text = title, FontSize = 14, FontWeight = Windows.UI.Text.FontWeights.SemiBold, VerticalAlignment = VerticalAlignment.Center };
            Grid.SetColumn(t, 1);
            g.Children.Add(t);
            g.Tapped += (s, e) => { e.Handled = true; CloseGameSub(); };
            return g;
        }

        string CurrentEffect(Game g) => user.Effects.TryGetValue(g.Id, out var cur) ? cur : "";

        void BuildEffectSub(StackPanel list, Game g)
        {
            string current = CurrentEffect(g);
            foreach (var (key, label) in new[] { ("", "Predefinito"), ("none", "Nessuno") }.Concat(EffectList.Skip(1).Select(f => (f.Tag, f.Name))))
            {
                var k = key;
                GameMenuRow(gmSubItems, list, "fx:" + k, Loc.T(label), null, () =>
                {
                    SetEffect(g, k);
                    RenderGameMenu(); // il menu resta aperto: si confrontano gli effetti sul gioco
                }, check: current == k);
            }
            list.Children.Add(EditSeparator());

            // intensità: slide al posto delle tre voci fisse
            int level = user.FxLevel.TryGetValue(g.Id, out var lv) ? lv : 100;
            var title = new TextBlock { Text = Loc.T("Intensità") + "  " + level + "%", FontSize = 13, Margin = new Thickness(8, 2, 8, 0) };
            var slider = new Slider
            {
                Minimum = 20, Maximum = 200, StepFrequency = 5, Value = level, IsThumbToolTipEnabled = false,
                Margin = new Thickness(8, 0, 8, 0), UseSystemFocusVisuals = false
            };
            var box = new StackPanel();
            box.Children.Add(title); box.Children.Add(slider);
            var frame = new Border { Child = box, CornerRadius = new CornerRadius(6), Padding = new Thickness(0, 4, 0, 0) };
            list.Children.Add(frame);
            slider.Tag = "level";
            slider.ValueChanged += (s, e) =>
            {
                int v = (int)Math.Round(e.NewValue);
                if (v == 100) user.FxLevel.Remove(g.Id); else user.FxLevel[g.Id] = v;
                gmLevelDirty = true; // si salva alla chiusura del menu
                title.Text = Loc.T("Intensità") + "  " + v + "%";
                if (vms.TryGetValue(g.Id, out var vm) && Shelf.ContainerFromItem(vm) is GridViewItem ci) UpdateTile(ci);
            };
            gmPaint[slider] = on => frame.Background = new SolidColorBrush(on ? Color.FromArgb(0x44, 0x80, 0x80, 0x80) : Colors.Transparent);
            gmSubItems.Add(slider);

            // esposizione: vale solo con il tono filmico acceso (spenta, la barra resta ma è smorzata)
            var fo = OptOf(g);
            var etitle = new TextBlock { Text = Loc.T("Esposizione") + "  " + fo.Exp + "%", FontSize = 13, Margin = new Thickness(8, 2, 8, 0) };
            var eslider = new Slider
            {
                Minimum = 30, Maximum = 200, StepFrequency = 2, Value = fo.Exp, IsThumbToolTipEnabled = false,
                Margin = new Thickness(8, 0, 8, 0), UseSystemFocusVisuals = false
            };
            var ebox = new StackPanel { Opacity = fo.Tone ? 1 : 0.5 };
            ebox.Children.Add(etitle); ebox.Children.Add(eslider);
            var eframe = new Border { Child = ebox, CornerRadius = new CornerRadius(6), Padding = new Thickness(0, 4, 0, 0) };
            list.Children.Add(eframe);
            eslider.Tag = "exposure";
            eslider.ValueChanged += (s, e) =>
            {
                int v = (int)Math.Round(e.NewValue);
                var o = OptOf(g); o.Exp = v;
                SaveOpt(g, o);
                etitle.Text = Loc.T("Esposizione") + "  " + v + "%";
            };
            gmPaint[eslider] = on => eframe.Background = new SolidColorBrush(on ? Color.FromArgb(0x44, 0x80, 0x80, 0x80) : Colors.Transparent);
            gmSubItems.Add(eslider);

            GameMenuRow(gmSubItems, list, "flip", Loc.T("Inverti"), null, () =>
            {
                SetFlip(g, !user.FxFlip.Contains(g.Id));
                RenderGameMenu();
            }, sw: user.FxFlip.Contains(g.Id));

            GameMenuRow(gmSubItems, list, "tone", Loc.T("Tono filmico"), null, () =>
            {
                var o = OptOf(g); o.Tone = !o.Tone;
                SaveOpt(g, o);
                RenderGameMenu();
            }, sw: fo.Tone);

            if (EffectFor(g.Id) == "embers") // colori di fiamme e fumo: solo per la Brace
            {
                list.Children.Add(EditSeparator());
                GameMenuRow(gmSubItems, list, "colfire", Loc.T("Colore fiamme"), null, () => OpenGameSub("fire"), chevron: true);
                GameMenuRow(gmSubItems, list, "colsmoke", Loc.T("Colore fumo"), null, () => OpenGameSub("smoke"), chevron: true);
            }
        }

        FxOptions OptOf(Game g) => FxOptions.Parse(user.FxOpt.TryGetValue(g.Id, out var s) ? s : "");

        /// <summary>Memorizza le opzioni dell'effetto (si salvano alla chiusura del menu) e aggiorna subito la tessera.</summary>
        void SaveOpt(Game g, FxOptions o)
        {
            var t = o.ToString();
            if (t.Length == 0) user.FxOpt.Remove(g.Id); else user.FxOpt[g.Id] = t;
            gmLevelDirty = true;
            if (vms.TryGetValue(g.Id, out var vm) && Shelf.ContainerFromItem(vm) is GridViewItem ci) UpdateTile(ci);
        }

        /// <summary>Voce scelta di una pagina colore: l'id predefinito, oppure "custom" se è un colore libero.</summary>
        string ColorKeyOf(Game g, string sub)
        {
            var o = OptOf(g);
            var v = sub == "fire" ? o.Fire : o.Smoke;
            return FxOptions.IsHex(v) ? "custom" : v;
        }

        static readonly string[] FireColors = { "fire", "blue", "ice", "green", "violet" };
        static readonly string[] FireNames = { "Fuoco", "Blu", "Ghiaccio", "Verde", "Viola" };

        void BuildColorSub(StackPanel list, Game g, string sub)
        {
            bool fire = sub == "fire";
            string cur = ColorKeyOf(g, sub);
            string[] keys = fire ? FireColors : new[] { "soot", "flame" };
            string[] names = fire ? FireNames : new[] { "Soot", "Come le fiamme" };
            for (int i = 0; i < keys.Length; i++)
            {
                var k = keys[i];
                GameMenuRow(gmSubItems, list, sub + ":" + k, Loc.T(names[i]), null, () =>
                {
                    var o = OptOf(g);
                    if (fire) o.Fire = k; else o.Smoke = k;
                    SaveOpt(g, o);
                    RenderGameMenu();
                }, check: cur == k);
            }
            GameMenuRow(gmSubItems, list, sub + ":custom", Loc.T("Personalizzato…"), null, () => GameAction(async () =>
            {
                var o = OptOf(g);
                var hex = await PickColorAsync(Loc.T(fire ? "Colore fiamme" : "Colore fumo"), FxOptions.IsHex(fire ? o.Fire : o.Smoke) ? (fire ? o.Fire : o.Smoke) : (fire ? "#FF6A00" : "#5A5A64"));
                if (hex == null) return;
                if (fire) o.Fire = hex; else o.Smoke = hex;
                SaveOpt(g, o);
                gmLevelDirty = false;
                await SaveUser();
            }), check: cur == "custom");
        }

        /// <summary>Finestra per un colore libero: alcune tinte pronte e il codice esadecimale (#RRGGBB). Restituisce il codice, o null se si annulla.</summary>
        async Task<string> PickColorAsync(string title, string initial)
        {
            var tb = new TextBox { Text = initial ?? "#FF6A00", MaxLength = 7, MinWidth = 320 };
            var preview = new Border { Height = 28, CornerRadius = new CornerRadius(6) };
            Action refresh = () =>
            {
                Color c;
                preview.Background = new SolidColorBrush(FxOptions.TryHex(NormHex(tb.Text), out c) ? c : Colors.Transparent);
            };
            tb.TextChanged += (s, e) => refresh();
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            foreach (var hx in new[] { "#FF6A00", "#FF2A2A", "#FFC21A", "#22D36B", "#19C3FF", "#3366FF", "#A64DFF", "#FF4DB8" })
            {
                var code = hx;
                Color c;
                FxOptions.TryHex(code, out c);
                var b = new Button { Width = 34, Height = 34, Padding = new Thickness(0), Background = new SolidColorBrush(c), CornerRadius = new CornerRadius(6) };
                b.Click += (s, e) => tb.Text = code;
                swatches.Children.Add(b);
            }
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(swatches);
            panel.Children.Add(tb);
            panel.Children.Add(preview);
            refresh();
            var d = new ContentDialog
            {
                Title = title, Content = panel, PrimaryButtonText = Loc.T("Salva"), CloseButtonText = Loc.T("Annulla"),
                DefaultButton = ContentDialogButton.Primary
            };
            if (await ShowModal(d) != ContentDialogResult.Primary) return null;
            Color ok;
            var h = NormHex(tb.Text);
            return FxOptions.TryHex(h, out ok) ? h : null;
        }

        static string NormHex(string t)
        {
            t = (t ?? "").Trim().ToUpperInvariant();
            if (t.Length == 6) t = "#" + t;
            return t;
        }

        void BuildCategorySub(StackPanel list, Game g)
        {
            foreach (var c in user.Cats)
            {
                var cat = c;
                GameMenuRow(gmSubItems, list, "cat:" + cat.Id, cat.Name, null, async () =>
                {
                    if (!cat.Games.Remove(g.Id)) cat.Games.Add(g.Id);
                    await SaveUser();
                    Rebuild();
                    RenderGameMenu();
                }, check: cat.Games.Contains(g.Id));
            }
            GameMenuRow(gmSubItems, list, "cat-new", Loc.T("Nuova categoria…"), "", () => GameAction(async () =>
            {
                var name = await AskNameAsync(Loc.T("Nuova categoria"), "");
                if (string.IsNullOrEmpty(name)) return;
                var nc = new CustomCat { Id = NewCatId(), Name = name };
                nc.Games.Add(g.Id);
                user.Cats.Add(nc);
                await SaveUser();
                Rebuild();
            }));
        }

        // ------------------------------------------------------------- selezione e tasti
        void SelectGameRow(Control c)
        {
            if (c == null) return;
            bool inSub = gmSubItems.Contains(c);
            var list = inSub ? gmSubItems : gmMain;
            foreach (var other in list) if (other != c) gmPaint[other](false);
            if (inSub) gmSubKey = (string)c.Tag; else gmKey = (string)c.Tag;
            gmPaint[c](true);
            var scroll = inSub ? gmSubScroll : gmMainScroll;
            if (scroll?.Content is FrameworkElement content) KeepVisible(scroll, content, c);
            c.Focus(FocusState.Programmatic);
        }

        /// <summary>Scorre in anticipo: attorno alla voce selezionata resta visibile anche quella vicina.</summary>
        static void KeepVisible(ScrollViewer scroll, FrameworkElement content, FrameworkElement item)
        {
            const double Ahead = 56;
            try
            {
                double y = item.TransformToVisual(content).TransformPoint(new Point(0, 0)).Y;
                double view = scroll.ViewportHeight, off = scroll.VerticalOffset;
                if (view <= 0) return;
                if (y - Ahead < off) scroll.ChangeView(null, Math.Max(0, y - Ahead), null);
                else if (y + item.ActualHeight + Ahead > off + view) scroll.ChangeView(null, y + item.ActualHeight + Ahead - view, null);
            }
            catch { }
        }

        Control SelectedGameRow()
        {
            var list = gmSub == null ? gmMain : gmSubItems;
            var key = gmSub == null ? gmKey : gmSubKey;
            return list.FirstOrDefault(c => (string)c.Tag == key) ?? list.FirstOrDefault();
        }

        /// <summary>Tasti con il menu del gioco aperto: li usa tutti.</summary>
        bool GameMenuKey(VirtualKey key, string id)
        {
            bool closeAll = id == "mainmenu" || (id == "gamemenu" && (DateTime.UtcNow - gmOpened).TotalMilliseconds > 400);
            if (id == "back" || closeAll)
            {
                if (DrawerKeyRepeat()) return true;
                if (!closeAll && gmSub != null) CloseGameSub(); else CloseGameMenu();
                return true;
            }

            var list = gmSub == null ? gmMain : gmSubItems;
            var cur = SelectedGameRow();
            var dir = DirectionFor(key);
            if (dir != null)
            {
                if (dir == FocusNavigationDirection.Up || dir == FocusNavigationDirection.Down)
                {
                    int i = list.IndexOf(cur) + (dir == FocusNavigationDirection.Down ? 1 : -1);
                    if (i >= 0 && i < list.Count) SelectGameRow(list[i]);
                }
                else if (cur is Slider sl) sl.Value += dir == FocusNavigationDirection.Right ? 5 : -5;
                else if (dir == FocusNavigationDirection.Left) { if (gmSub != null) CloseGameSub(); }
                else if (gmSub == "fx" && (gmSubKey == "colfire" || gmSubKey == "colsmoke")) OpenGameSub(gmSubKey == "colfire" ? "fire" : "smoke");
                else if (gmSub == null && (gmKey == "fx" || gmKey == "cat")) OpenGameSub(gmKey);
                return true;
            }
            if (key == VirtualKey.GamepadA || key == VirtualKey.Enter || key == VirtualKey.Space) InvokeButton(cur as Button);
            return true;
        }

        async void RemoveGameAsync(Game g)
        {
            // Nascondere si annulla con "Mostra nascosti"; rimuovere un gioco manuale no: si chiede conferma
            var confirm = new ContentDialog
            {
                Title = Loc.T("Rimuovere il gioco?"),
                Content = new TextBlock { Text = Loc.F("«{0}» viene tolto dalla libreria (il gioco non viene disinstallato).", g.Name), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = Loc.T("Rimuovi"), CloseButtonText = Loc.T("Annulla"), DefaultButton = ContentDialogButton.Close
            };
            if (await ShowModal(confirm) != ContentDialogResult.Primary) return;
            user.Manual.RemoveAll(x => x.Id == g.Id);
            user.Effects.Remove(g.Id);
            await ForgetCustomAsync(g.Id);
            vms.Remove(g.Id);
            await SaveUser();
            Rebuild();
        }
    }
}
