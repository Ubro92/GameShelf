using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Windows.Gaming.Input;
using Windows.UI;
using Windows.UI.Core;
using Windows.UI.Text;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;
using Windows.UI.Xaml.Shapes;

namespace GameShelf.Widget
{
    /// <summary>Categorie (per client, giochi aggiunti a mano, nascosti, personalizzate), posizione della barra e sfondi.</summary>
    public sealed partial class MainPage
    {
        string curCat = "all";
        CustomCat catEdit;
        bool catDirty;

        sealed class CatInfo { public string Id, Name, Client; }

        static readonly (string Tag, string Name)[] CatStyleList = { ("pills", "Estesa"), ("min", "Minimale") };
        static readonly (string Tag, string Name)[] BarPosList = { ("top", "In alto"), ("bottom", "In basso") };
        static readonly (string Tag, string Name)[] BgModeList = { ("acrylic", "Acrilico (attuale)"), ("uniform", "Uniforme alla Game Bar"), ("custom", "Personalizzato") };
        static readonly (string Tag, string Name)[] MenuBgList = { ("default", "Predefinito"), ("widget", "Come il widget"), ("custom", "Personalizzato") };

        // ------------------------------------------------------------- elenco dei giochi
        IEnumerable<Game> AllGames() =>
            cache.Where(g => On(g.Source)).Concat(user.Manual).GroupBy(g => g.Id).Select(x => x.First());

        IEnumerable<Game> VisibleGames() => AllGames().Where(g => user.ShowHidden || !user.Hidden.Contains(g.Id));

        bool InCategory(Game g)
        {
            if (!user.CatOn || curCat == "all") return true;
            if (curCat == "hid") return user.Hidden.Contains(g.Id);
            var c = user.Cats.FirstOrDefault(x => x.Id == curCat);
            if (c != null) return c.Games.Contains(g.Id);
            return g.Source == curCat;
        }

        string CatAllName() => string.IsNullOrWhiteSpace(user.CatAllName) ? Loc.T("Tutti") : user.CatAllName;
        string CatManName() => string.IsNullOrWhiteSpace(user.CatManName) ? Loc.T("Miei giochi") : user.CatManName;

        List<CatInfo> CatList()
        {
            var res = new List<CatInfo> { new CatInfo { Id = "all", Name = CatAllName() } };
            var vis = VisibleGames().ToList();
            foreach (var s in SourceList)
                if (!user.CatOff.Contains(s.Tag) && On(s.Tag) && vis.Any(g => g.Source == s.Tag))
                    res.Add(new CatInfo { Id = s.Tag, Name = CatSrcName(s.Tag, s.Name), Client = s.Tag });
            if (!user.CatOff.Contains("manual") && vis.Any(g => g.Source == "manual"))
                res.Add(new CatInfo { Id = "manual", Name = CatManName() });
            if (user.ShowHidden && AllGames().Any(g => user.Hidden.Contains(g.Id)))
                res.Add(new CatInfo { Id = "hid", Name = Loc.T("Nascosti") });
            foreach (var c in user.Cats) res.Add(new CatInfo { Id = c.Id, Name = c.Name });
            // ordine scelto dall'utente: «Tutti» resta prima, quelle non ancora ordinate seguono nella posizione di default
            if (user.CatOrder.Count > 0)
            {
                var rest = res.Skip(1).Select((c, i) => new { c, i })
                    .OrderBy(x => { int k = user.CatOrder.IndexOf(x.c.Id); return k < 0 ? 1000 + x.i : k; }).Select(x => x.c);
                res = new List<CatInfo> { res[0] }.Concat(rest).ToList();
            }
            return res;
        }

        string CatSrcName(string tag, string def) =>
            user.CatNameMap.TryGetValue(tag, out var n) && !string.IsNullOrWhiteSpace(n) ? n : (tag == "xbox" ? "Xbox" : def);

        /// <summary>Tutte le categorie che l'utente può ordinare (senza «Tutti»), anche quelle spente, nell'ordine scelto.</summary>
        List<string> CatPageIds()
        {
            var ids = new List<string>();
            foreach (var s in SourceList) if (On(s.Tag)) ids.Add(s.Tag);
            ids.Add("manual"); ids.Add("hid");
            foreach (var c in user.Cats) ids.Add(c.Id);
            if (user.CatOrder.Count == 0) return ids;
            return ids.Select((id, i) => new { id, i })
                .OrderBy(x => { int k = user.CatOrder.IndexOf(x.id); return k < 0 ? 1000 + x.i : k; }).Select(x => x.id).ToList();
        }

        string CatRowName(string id)
        {
            if (id == "all") return CatAllName();
            if (id == "manual") return CatManName();
            var cc = user.Cats.FirstOrDefault(c => c.Id == id);
            if (cc != null) return cc.Name;
            return CatSrcName(id, SourceList.Where(s => s.Tag == id).Select(s => s.Name).FirstOrDefault() ?? id);
        }

        /// <summary>Riga di una categoria: matita (rinomina), freccia su (sposta) e interruttore, oppure › per le personalizzate.</summary>
        DItem CatRowItem(string id)
        {
            var cc = user.Cats.FirstOrDefault(c => c.Id == id);
            var it = new DItem { Kind = DK.CatRow, CatId = id, Text = CatRowName(id), Subs = new List<DSub>() };
            if (cc != null) it.Sub = Loc.F("{0} giochi", cc.Games.Count);
            it.Subs.Add(new DSub { Glyph = "\uE70F", Tag = "ren", Do = () => RenameCatRow(id) });
            if (id != "all" && CatPageIds().IndexOf(id) > 0)
                it.Subs.Add(new DSub { Glyph = "\uE70E", Tag = "up", Do = () => MoveCatUp(id) });
            if (cc != null)
            {
                it.Subs.Add(new DSub { Glyph = "\uE76C", Tag = "open", Do = () => { catEdit = cc; DrawerGo("catedit", Math.Max(0, navIdx)); } });
                it.SubDef = it.Subs.Count - 1;
            }
            else if (id != "all")
            {
                it.Subs.Add(new DSub
                {
                    Tag = "sw", Switch = () => !user.CatOff.Contains(id),
                    Do = () => { if (!user.CatOff.Remove(id)) user.CatOff.Add(id); CatChanged(); pendingCatFocus = id; pendingCatSub = "sw"; RenderDrawerPage(); }
                });
                it.SubDef = it.Subs.Count - 1;
            }
            return it;
        }

        void MoveCatUp(string id)
        {
            var ids = CatPageIds();
            int i = ids.IndexOf(id);
            if (i <= 0) return;
            ids.RemoveAt(i); ids.Insert(i - 1, id);
            user.CatOrder = ids;
            pendingCatFocus = id; pendingCatSub = "up";
            CatChanged();
            RenderDrawerPage();
        }

        void RenameCatRow(string id) => RunAction(async () =>
        {
            var cc = user.Cats.FirstOrDefault(c => c.Id == id);
            var n = await AskNameAsync(Loc.T("Nome della categoria"), CatRowName(id), cc == null);
            if (n != null)
            {
                if (id == "all") user.CatAllName = n;
                else if (id == "manual") user.CatManName = n;
                else if (cc != null) { if (n.Length > 0) cc.Name = n; }
                else if (n.Length == 0) user.CatNameMap.Remove(id);
                else user.CatNameMap[id] = n;
                await SaveUser();
                Rebuild();
            }
            pendingCatFocus = id; pendingCatSub = "ren";
            ReopenDrawer("cats");
        });

        /// <summary>Se la categoria in uso non esiste più (spenta, vuota, eliminata) si torna a «Tutti».</summary>
        void FixCat()
        {
            if (!user.CatOn) { curCat = "all"; return; }
            if (curCat != "all" && !CatList().Any(c => c.Id == curCat)) curCat = "all";
        }

        // ------------------------------------------------------------- barra delle categorie
        void BuildCatBar()
        {
            lastCatScale = CatScale();
            bool on = user.CatOn;
            CatHost.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            // con le categorie lo stato passa a destra (con il numero dei giochi); senza, resta com'era
            Grid.SetColumn(Status, on ? 2 : 1);
            Grid.SetColumnSpan(Status, on ? 1 : 2);
            Status.HorizontalAlignment = on ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            Status.MaxWidth = on ? 120 : double.PositiveInfinity;
            UpdateCount();
            if (!on) { CatHost.Child = null; return; }
            var cats = CatList();
            if (user.CatStyle == "min")
            {
                // minimale: il nome sta al centro esatto della finestra (stesso spazio riservato a sinistra e a destra)
                Grid.SetColumn(CatHost, 0); Grid.SetColumnSpan(CatHost, 4);
                CatHost.Margin = new Thickness(120, 0, 120, 0);
                CatHost.Child = BuildMinBar(cats);
            }
            else
            {
                Grid.SetColumn(CatHost, 1); Grid.SetColumnSpan(CatHost, 1);
                CatHost.Margin = new Thickness(0);
                CatHost.Child = BuildStripBar(cats);
            }
        }

        void UpdateCount()
        {
            bool show = user.CatOn && string.IsNullOrEmpty(Status.Text);
            CountText.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            if (show) CountText.Text = Loc.F("{0} giochi", items.Count);
        }

        UIElement CatIcon(CatInfo c, double size)
        {
            if (c.Id == "manual") return new FontIcon { Glyph = "", FontSize = size * 0.8, VerticalAlignment = VerticalAlignment.Center };
            if (c.Id == "hid") return new FontIcon { Glyph = "", FontSize = size * 0.8, VerticalAlignment = VerticalAlignment.Center };
            if (c.Client == null) return null;
            if (ViewState.ClientIcons.Contains(c.Client))
                return new Image
                {
                    Width = size, Height = size, Stretch = Stretch.Uniform,
                    Source = new BitmapImage(new Uri("ms-appdata:///local/clients/" + c.Client + ".png")) { DecodePixelWidth = 48 }
                };
            return new Border
            {
                Width = size, Height = size, CornerRadius = new CornerRadius(size / 2),
                Background = new SolidColorBrush(Color.FromArgb(0xAA, 0x70, 0x70, 0x78)),
                Child = new TextBlock
                {
                    Text = c.Name.Substring(0, 1).ToUpperInvariant(), FontSize = size * 0.55, FontWeight = FontWeights.SemiBold,
                    Foreground = new SolidColorBrush(Colors.White), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            };
        }

        /// <summary>Scala del testo e dell'icona della barra: automatica = cresce con la larghezza della finestra (da 1000 px in su).</summary>
        double CatScale() => user.CatScaleAuto ? Math.Min(1.8, Math.Max(1.0, ActualWidth / 1000.0)) : Clamp(user.CatScalePct, 80, 250) / 100.0;
        double lastCatScale = 1;

        StackPanel CatContent(CatInfo c, double font, double icon)
        {
            double sc = CatScale();
            font = Math.Round(font * sc); icon = Math.Round(icon * sc);
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Math.Round(6 * sc), VerticalAlignment = VerticalAlignment.Center };
            UIElement ic = user.CatShowIcon ? CatIcon(c, icon) : null;
            // se non c'è niente da mostrare (nome spento e categoria senza icona, oppure tutto spento nello stile esteso) compare il nome
            bool name = user.CatShowName || (user.CatShowIcon && ic == null) || (!user.CatShowIcon && !user.CatShowName && user.CatStyle != "min");
            if (ic != null) sp.Children.Add(ic);
            if (name)
                sp.Children.Add(new TextBlock
                {
                    Text = c.Name, FontSize = font, VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis, MaxLines = 1
                });
            return sp;
        }

        Button CatButton(object content, bool pills, bool selected)
        {
            var none = new SolidColorBrush(Colors.Transparent);
            var gray = new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80));
            var grayHover = new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80));
            Brush bg;
            if (selected) { if (pills) bg = Accent(); else bg = new SolidColorBrush(Color.FromArgb(0x44, 0x80, 0x80, 0x80)); }
            else bg = pills ? (Brush)gray : none;
            Brush hover = selected && pills ? bg : grayHover;
            double px = pills ? 12 : 10;
            var b = new Button
            {
                Content = content, MinHeight = 0, MinWidth = 0, Padding = new Thickness(px, 5, px, 5),
                CornerRadius = new CornerRadius(pills ? 16 : 8), BorderThickness = new Thickness(0), Background = bg,
                IsTabStop = false, UseSystemFocusVisuals = false,
                FocusVisualPrimaryThickness = new Thickness(0), FocusVisualSecondaryThickness = new Thickness(0),
                VerticalAlignment = VerticalAlignment.Center
            };
            if (selected && pills)
            {
                var white = new SolidColorBrush(Colors.White);
                b.Foreground = white;
                b.Resources["ButtonForegroundPointerOver"] = white;
                b.Resources["ButtonForegroundPressed"] = white;
            }
            if (!pills && !selected) b.Opacity = 0.65;
            b.Resources["ButtonBackgroundPointerOver"] = hover;
            b.Resources["ButtonBackgroundPressed"] = hover;
            b.Resources["ButtonBorderBrushPointerOver"] = none;
            b.Resources["ButtonBorderBrushPressed"] = none;
            return b;
        }

        UIElement BuildStripBar(List<CatInfo> cats)
        {
            bool pills = true;
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
            Button selBtn = null;
            foreach (var c in cats)
            {
                var info = c;
                bool selected = c.Id == curCat;
                var b = CatButton(CatContent(c, 13, 16), pills, selected);
                b.Click += (s, e) => SetCategory(info.Id);
                if (selected) selBtn = b;
                sp.Children.Add(b);
            }
            // centrate nello spazio disponibile; se sono più larghe, scorrono
            sp.HorizontalAlignment = HorizontalAlignment.Center;
            var wrap = new Grid();
            wrap.Children.Add(sp);
            var sv = new ScrollViewer
            {
                Content = wrap, HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden, HorizontalScrollMode = ScrollMode.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollMode = ScrollMode.Disabled,
                VerticalAlignment = VerticalAlignment.Center
            };
            sv.SizeChanged += (s, e) => wrap.MinWidth = e.NewSize.Width;
            if (selBtn != null)
            {
                var target = selBtn;
                _ = Dispatcher.RunAsync(CoreDispatcherPriority.Low, () => target.StartBringIntoView());
            }
            return sv;
        }

        Button ArrowButton(string glyph, int dir)
        {
            var b = CatButton(new FontIcon { Glyph = glyph, FontSize = 12 }, true, false);
            b.CornerRadius = new CornerRadius(14);
            b.Width = 28; b.Height = 28; b.Padding = new Thickness(0);
            b.HorizontalContentAlignment = HorizontalAlignment.Center;
            b.Click += (s, e) => StepCategory(dir);
            return b;
        }

        UIElement BuildMinBar(List<CatInfo> cats)
        {
            int i = Math.Max(0, cats.FindIndex(c => c.Id == curCat));
            bool big = !user.CatDots; // senza puntini il nome e l'icona si ingrandiscono
            var center = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, MinWidth = (user.CatShowIcon || user.CatShowName) ? 150 : 0 };
            var content = CatContent(cats[i], big ? 19 : 15, big ? 24 : 18);
            content.HorizontalAlignment = HorizontalAlignment.Center;
            foreach (var tb in content.Children.OfType<TextBlock>()) tb.FontWeight = FontWeights.SemiBold;
            center.Children.Add(content);
            if (user.CatDots && cats.Count > 1)
            {
                var dots = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 5, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) };
                for (int d = 0; d < cats.Count; d++)
                {
                    Brush fill;
                    if (d == i) fill = Accent(); else fill = new SolidColorBrush(Color.FromArgb(0x66, 0x80, 0x80, 0x80));
                    dots.Children.Add(new Ellipse { Width = 6, Height = 6, Fill = fill });
                }
                center.Children.Add(dots);
            }
            var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 14, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            if (user.CatArrows) row.Children.Add(ArrowButton("", -1));
            row.Children.Add(center);
            if (user.CatArrows) row.Children.Add(ArrowButton("", 1));
            return row;
        }

        void SetCategory(string id)
        {
            if (id == curCat) return;
            curCat = id;
            if (user.CatRemember) { user.CatLast = id; _ = SaveUser(); }
            Rebuild();
            if (items.Count > 0) { Shelf.ScrollIntoView(items[0]); ScrollShelfTop(); }
            // il selettore riparte sempre dalla prima tessera: Rebuild() tiene il gioco selezionato se esiste ancora (succede in «Tutti»),
            // quindi va riportato in cima anche quando la selezione c'era già
            if (items.Count > 0 && (sel >= 0 || Gamepad.Gamepads.Count > 0)) Select(0);
        }

        /// <summary>true se le categorie sono attive (il tasto è stato usato).</summary>
        bool StepCategory(int dir)
        {
            if (!user.CatOn) return false;
            var l = CatList();
            if (l.Count < 2) return true;
            int i = Math.Max(0, l.FindIndex(c => c.Id == curCat));
            SetCategory(l[(i + dir + l.Count) % l.Count].Id);
            return true;
        }

        async void CatChanged()
        {
            await SaveUser();
            Rebuild();
        }

        void FlushCat()
        {
            if (!catDirty) return;
            catDirty = false;
            Rebuild();
        }

        static string NewCatId() => "c_" + Guid.NewGuid().ToString("N").Substring(0, 8);

        // ------------------------------------------------------------- posizione della barra, centratura, sfondi
        void ApplyBarPos()
        {
            bool bottom = user.BarPos == "bottom";
            RootGrid.RowDefinitions[0].Height = bottom ? new GridLength(1, GridUnitType.Star) : GridLength.Auto;
            RootGrid.RowDefinitions[1].Height = bottom ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            Grid.SetRow(HeaderBar, bottom ? 1 : 0);
            Grid.SetRow(Shelf, bottom ? 0 : 1);
            HeaderBar.Padding = bottom ? new Thickness(6, 4, 16, 6) : new Thickness(6, 6, 16, 0);
        }

        /// <summary>Le tessere restano al centro: lo spazio che avanza si divide in parti uguali a sinistra e a destra.</summary>
        static bool TryHex(string hex, out Color c)
        {
            c = Colors.Transparent;
            var m = Regex.Match((hex ?? "").Trim(), "^#?([0-9a-fA-F]{6})$");
            if (!m.Success) return false;
            int v = Convert.ToInt32(m.Groups[1].Value, 16);
            c = Color.FromArgb(255, (byte)((v >> 16) & 255), (byte)((v >> 8) & 255), (byte)(v & 255));
            return true;
        }

        Brush BgBrush(string mode, string hex, int opacity)
        {
            if (mode == "uniform")
                return new SolidColorBrush(ActualTheme == ElementTheme.Light ? Color.FromArgb(255, 0xF3, 0xF3, 0xF3) : Color.FromArgb(255, 0x25, 0x28, 0x2C));
            if (mode != "custom" || !TryHex(hex, out var c)) return null;
            c.A = (byte)Math.Round(255 * Math.Max(20, Math.Min(100, opacity)) / 100.0);
            return new SolidColorBrush(c);
        }

        void ApplyBackground()
        {
            var w = BgBrush(user.BgMode, user.BgColor, user.BgOpacity);
            BgLayer.Background = w;
            Brush m = null;
            if (user.MenuBgMode == "widget") m = w;
            else if (user.MenuBgMode == "custom") m = BgBrush("custom", user.MenuBgColor, user.MenuBgOpacity);
            DrawerInner.Background = m;
        }

        // ------------------------------------------------------------- finestre di dialogo
        /// <summary>Chiede un nome. null = annullato; "" solo se allowEmpty (nome predefinito).</summary>
        async Task<string> AskNameAsync(string title, string initial, bool allowEmpty = false)
        {
            var tb = new TextBox { Text = initial ?? "", MaxLength = 24, MinWidth = 320 };
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(tb);
            if (allowEmpty) panel.Children.Add(new TextBlock { Text = Loc.T("Lascia vuoto per il nome predefinito."), FontSize = 12, Opacity = 0.7 });
            var d = new ContentDialog
            {
                Title = title, Content = panel, PrimaryButtonText = Loc.T("Salva"), CloseButtonText = Loc.T("Annulla"),
                DefaultButton = ContentDialogButton.Primary
            };
            if (await ShowModal(d) != ContentDialogResult.Primary) return null;
            var t = tb.Text.Trim();
            return t.Length == 0 && !allowEmpty ? null : t;
        }

        /// <summary>Riapre il menu direttamente su una pagina (dopo una finestra di dialogo, che chiude il menu).</summary>
        void ReopenDrawer(params string[] pages)
        {
            OpenDrawer();
            foreach (var p in pages) { navIndex.Add(0); navScroll.Add(0); pageStack.Add(p); }
            RenderDrawerPage(-1);
        }

        void RenameBaseCat(bool all) => RunAction(async () =>
        {
            var n = await AskNameAsync(all ? Loc.T("Nome della categoria con tutti i giochi") : Loc.T("Nome della categoria dei giochi aggiunti a mano"),
                all ? CatAllName() : CatManName(), true);
            if (n != null)
            {
                if (all) user.CatAllName = n; else user.CatManName = n;
                await SaveUser();
                Rebuild();
            }
            ReopenDrawer("cats");
        });

        void NewCat() => RunAction(async () =>
        {
            var n = await AskNameAsync(Loc.T("Nuova categoria"), "");
            if (string.IsNullOrEmpty(n)) { ReopenDrawer("cats"); return; }
            var c = new CustomCat { Id = NewCatId(), Name = n };
            user.Cats.Add(c);
            catEdit = c;
            await SaveUser();
            Rebuild();
            ReopenDrawer("cats", "catedit");
        });

        void RenameCat(CustomCat c) => RunAction(async () =>
        {
            var n = await AskNameAsync(Loc.T("Nome della categoria"), c.Name);
            if (!string.IsNullOrEmpty(n)) { c.Name = n; await SaveUser(); Rebuild(); }
            ReopenDrawer("cats", "catedit");
        });

        void DeleteCat(CustomCat c) => RunAction(async () =>
        {
            var d = new ContentDialog
            {
                Title = Loc.T("Eliminare la categoria?"),
                Content = new TextBlock { Text = Loc.F("«{0}» viene eliminata (i giochi restano nella libreria).", c.Name), TextWrapping = TextWrapping.Wrap },
                PrimaryButtonText = Loc.T("Elimina"), CloseButtonText = Loc.T("Annulla"), DefaultButton = ContentDialogButton.Close
            };
            if (await ShowModal(d) == ContentDialogResult.Primary)
            {
                user.Cats.Remove(c);
                if (curCat == c.Id) curCat = "all";
                catEdit = null;
                await SaveUser();
                Rebuild();
                ReopenDrawer("cats");
            }
            else ReopenDrawer("cats", "catedit");
        });

        void EditColor(bool menu) => RunAction(async () =>
        {
            string color = menu ? user.MenuBgColor : user.BgColor;
            int op = menu ? user.MenuBgOpacity : user.BgOpacity;
            var hex = new TextBox { Header = Loc.T("Colore (#RRGGBB)"), Text = color ?? "#25282C", MaxLength = 7 };
            var slider = new Slider { Minimum = 20, Maximum = 100, StepFrequency = 5, Value = Math.Max(20, Math.Min(100, op)) };
            var opLabel = new TextBlock { Text = Loc.F("Opacità {0}%", (int)slider.Value) };
            var swatches = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
            foreach (var sw in new[] { "#25282C", "#1E1E1E", "#2B2B2B", "#000000", "#1F2A44", "#2D2438", "#F3F3F3" })
            {
                Color sc;
                TryHex(sw, out sc);
                var val = sw;
                var swb = new Button
                {
                    Width = 34, Height = 34, MinWidth = 0, Padding = new Thickness(0), Background = new SolidColorBrush(sc),
                    BorderThickness = new Thickness(1), BorderBrush = new SolidColorBrush(Color.FromArgb(0x66, 0x80, 0x80, 0x80))
                };
                swb.Click += (s, e) => hex.Text = val;
                swatches.Children.Add(swb);
            }
            // il widget si vede dietro la finestra: l'effetto è subito visibile (il menu invece si aggiorna alla chiusura)
            void Preview() { if (!menu) BgLayer.Background = BgBrush("custom", hex.Text, (int)slider.Value); }
            hex.TextChanged += (s, e) => Preview();
            slider.ValueChanged += (s, e) => { opLabel.Text = Loc.F("Opacità {0}%", (int)slider.Value); Preview(); };
            var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
            panel.Children.Add(swatches); panel.Children.Add(hex); panel.Children.Add(opLabel); panel.Children.Add(slider);
            var d = new ContentDialog
            {
                Title = menu ? Loc.T("Sfondo del menu principale") : Loc.T("Sfondo del widget"), Content = panel, Tag = "nodim",
                PrimaryButtonText = Loc.T("Salva"), CloseButtonText = Loc.T("Annulla"), DefaultButton = ContentDialogButton.Primary
            };
            var res = await ShowModal(d);
            Color picked;
            if (res == ContentDialogResult.Primary && TryHex(hex.Text, out picked))
            {
                string norm = "#" + ((picked.R << 16) | (picked.G << 8) | picked.B).ToString("X6");
                if (menu) { user.MenuBgColor = norm; user.MenuBgOpacity = (int)slider.Value; }
                else { user.BgColor = norm; user.BgOpacity = (int)slider.Value; }
                await SaveUser();
            }
            ApplyBackground();
            ReopenDrawer("bgs");
        });

        // ------------------------------------------------------------- pagine del menu laterale
        string CatPageTitle(string page)
        {
            switch (page)
            {
                case "cats": return Loc.T("Categorie");
                case "catstyle": return Loc.T("Stile della barra");
                case "tsort": return Loc.T("Ordine delle tessere");
                case "catedit": return catEdit != null ? catEdit.Name : Loc.T("Categoria");
                default: return null;
            }
        }

        List<DItem> CatItems(string page)
        {
            var l = new List<DItem>();
            switch (page)
            {
                case "cats":
                    l.Add(DTog(Loc.T("Mostra le categorie"), null, () => user.CatOn, () => { user.CatOn = !user.CatOn; CatChanged(); }));
                    if (!user.CatOn) break;
                    l.Add(DTog(Loc.T("Ricorda l'ultima categoria"), null, () => user.CatRemember, () =>
                    {
                        user.CatRemember = !user.CatRemember;
                        if (user.CatRemember) user.CatLast = curCat;
                        CatChanged();
                    }));
                    l.Add(DSec(Loc.T("Barra")));
                    l.Add(DTog(Loc.T("Barra in alto"), null, () => user.BarPos == "top", () => { user.BarPos = user.BarPos == "top" ? "bottom" : "top"; ApplyBarPos(); _ = SaveUser(); }));
                    l.Add(DNav(Loc.T("Stile della barra"), null, "catstyle", () => LabelOf(CatStyleList, user.CatStyle)));
                    l.Add(DTog(Loc.T("Mostra icona"), null, () => user.CatShowIcon, () => { user.CatShowIcon = !user.CatShowIcon; CatChanged(); }));
                    l.Add(DTog(Loc.T("Mostra nome categoria"), null, () => user.CatShowName, () => { user.CatShowName = !user.CatShowName; CatChanged(); }));
                    if (user.CatStyle == "min")
                    {
                        l.Add(DTog(Loc.T("Puntini di posizione"), null, () => user.CatDots, () => { user.CatDots = !user.CatDots; CatChanged(); }));
                        l.Add(DTog(Loc.T("Mostra le frecce"), null, () => user.CatArrows, () => { user.CatArrows = !user.CatArrows; CatChanged(); }));
                    }
                    l.AddRange(AutoSlider(Loc.T("Testo e icona della barra"), null, () => user.CatScaleAuto, v => { user.CatScaleAuto = v; BarScaleChanged(); }, 80, () => 250,
                        () => user.CatScalePct, v => { user.CatScalePct = v; BarScaleChanged(); }, () => (int)Math.Round(CatScale() * 100)));
                    l.Add(DSec(Loc.T("Categorie")));
                    l.Add(CatRowItem("all"));
                    foreach (var id in CatPageIds())
                    {
                        if (id == "hid")
                        {
                            var hid = DAct(Loc.T("Nascosti"), null, () => { }, () => false);
                            hid.Sub = Loc.T("Compare con «Mostra giochi nascosti» attivo");
                            l.Add(hid);
                        }
                        else l.Add(CatRowItem(id));
                    }
                    l.Add(DAct(Loc.T("Nuova categoria"), "\uE710", () => NewCat()));
                    l.Add(DAct(Loc.T("Ripristina nomi e ordine"), "\uE777", () =>
                    {
                        user.CatOrder = new List<string>(); user.CatNameMap.Clear(); user.CatAllName = ""; user.CatManName = "";
                        CatChanged();
                    }, null, true));
                    break;
                case "catstyle":
                    foreach (var f in CatStyleList) { var t = f.Tag; l.Add(DOpt(Loc.T(f.Name), () => user.CatStyle == t, () => { user.CatStyle = t; CatChanged(); })); }
                    break;
                case "catedit":
                    {
                        var c = catEdit;
                        if (c == null) break;
                        l.Add(DAct(Loc.F("Nome: {0}", c.Name), null, () => RenameCat(c)));
                        var games = AllGames().OrderBy(g => g.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
                        var order = SourceList.Select(s => s.Tag).Concat(new[] { "manual" }).ToList();
                        foreach (var grp in games.GroupBy(g => g.Source).OrderBy(x => { int i = order.IndexOf(x.Key); return i < 0 ? 99 : i; }))
                        {
                            string title = grp.Key == "manual" ? CatManName() : SourceList.Where(s => s.Tag == grp.Key).Select(s => s.Name).FirstOrDefault() ?? grp.Key;
                            l.Add(DSec(title));
                            foreach (var g in grp)
                            {
                                var id = g.Id;
                                l.Add(DTog(g.Name, null, () => c.Games.Contains(id), () =>
                                {
                                    if (!c.Games.Remove(id)) c.Games.Add(id);
                                    catDirty = true;
                                    _ = SaveUser();
                                }));
                            }
                        }
                    }
                    break;
                case "look":
                    l.Add(DNav(Loc.T("Posizione della barra"), null, "barpos", () => LabelOf(BarPosList, user.BarPos)));
                    l.Add(DNav(Loc.T("Sfondo del widget"), null, "bgmode", () => LabelOf(BgModeList, user.BgMode)));
                    if (user.BgMode == "custom")
                    {
                        var r = DAct(Loc.T("Colore e opacità del widget"), null, () => EditColor(false));
                        r.Sub = user.BgColor + " · " + user.BgOpacity + "%";
                        l.Add(r);
                    }
                    l.Add(DNav(Loc.T("Sfondo del menu principale"), null, "menubg", () => LabelOf(MenuBgList, user.MenuBgMode)));
                    if (user.MenuBgMode == "custom")
                    {
                        var r = DAct(Loc.T("Colore e opacità del menu"), null, () => EditColor(true));
                        r.Sub = user.MenuBgColor + " · " + user.MenuBgOpacity + "%";
                        l.Add(r);
                    }
                    break;
                case "barpos":
                    foreach (var f in BarPosList) { var t = f.Tag; l.Add(DOpt(Loc.T(f.Name), () => user.BarPos == t, () => { user.BarPos = t; ApplyBarPos(); _ = SaveUser(); })); }
                    break;
                case "bgmode":
                    foreach (var f in BgModeList) { var t = f.Tag; l.Add(DOpt(Loc.T(f.Name), () => user.BgMode == t, () => { user.BgMode = t; ApplyBackground(); _ = SaveUser(); })); }
                    break;
                case "menubg":
                    foreach (var f in MenuBgList) { var t = f.Tag; l.Add(DOpt(Loc.T(f.Name), () => user.MenuBgMode == t, () => { user.MenuBgMode = t; ApplyBackground(); _ = SaveUser(); })); }
                    break;
            }
            return l;
        }

        void BuildCatEditFooter()
        {
            var c = catEdit;
            if (c == null) return;
            FooterButton(Loc.T("Elimina"), () => DeleteCat(c));
            FooterButton(Loc.T("Fatto"), () => DrawerGoBack());
        }
    }
}
