using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.System;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;

namespace GameShelf.Widget
{
    /// <summary>Aggiungi gioco, Modifica e Avanzate: una pagina del menu laterale (al posto della finestra di dialogo).</summary>
    public sealed partial class MainPage
    {
        /// <summary>Quello che l'utente sta scrivendo: resta qui finché non salva o scarta (anche quando si apre «Sfoglia»).</summary>
        sealed class GameDraft
        {
            public Game Existing;
            public bool IsManual;
            public string Id, Name = "", Path = "", Args = "";
            public bool NameShown, IconOn = true, IconFromFile, GifOn;
            public string IconClient = "", IconFile = "";
            public Dictionary<string, bool> CoverAuto = new Dictionary<string, bool>();
            public Dictionary<string, string> Cover = new Dictionary<string, string>();
            public Dictionary<string, string> Gif = new Dictionary<string, string>(); // "" = tutti i formati

            public string Signature() => string.Join("\n", new[] { Name, Path, Args, NameShown.ToString(), IconOn.ToString(), IconFromFile.ToString(), IconClient, IconFile, GifOn.ToString() }
                .Concat(CoverAuto.Select(x => x.Key + x.Value)).Concat(Cover.Select(x => x.Key + x.Value)).Concat(Gif.Select(x => x.Key + x.Value)));
        }

        GameDraft draft;
        string draftStart, editError;
        bool discardClose; // alla conferma «Scarta» si chiude tutto il menu (e non solo la pagina)
        readonly List<List<Control>> editLines = new List<List<Control>>(); // controlli selezionabili, riga per riga

        bool EditPageOpen => drawerOpen && pageStack[pageStack.Count - 1] == "edit";

        GameDraft NewDraft(Game existing)
        {
            var d = new GameDraft
            {
                Existing = existing,
                IsManual = existing == null || existing.Source == "manual",
                Id = existing?.Id ?? "manual:" + Guid.NewGuid().ToString("N"),
                Name = existing?.Name ?? "", Path = existing?.Target ?? "", Args = existing?.Args ?? ""
            };
            d.NameShown = user.NameShown.Contains(d.Id);

            user.IconMode.TryGetValue(d.Id, out var mode);
            user.IconFile.TryGetValue(d.Id, out var iconFile);
            mode = mode ?? "";
            d.IconOn = mode != "none";
            d.IconFromFile = mode == "file" || mode == "exe";
            if (mode.StartsWith("client:")) d.IconClient = mode.Substring(7);
            d.IconFile = d.IconFromFile ? iconFile ?? existing?.IconPath ?? "" : "";

            foreach (var (tag, _) in FormatList)
            {
                user.CoverPaths.TryGetValue(d.Id + "|" + tag, out var cp);
                d.Cover[tag] = cp ?? "";
                d.CoverAuto[tag] = string.IsNullOrEmpty(cp);
            }
            foreach (var tag in new[] { "" }.Concat(FormatList.Select(f => f.Tag)))
            {
                user.GifPaths.TryGetValue(tag.Length == 0 ? d.Id : d.Id + "|" + tag, out var gp);
                d.Gif[tag] = gp ?? "";
            }
            d.GifOn = !user.GifOff.Contains(d.Id) && (GifKeysOf(d.Id).Count > 0 || d.Gif.Values.Any(x => x.Length > 0));
            return d;
        }

        void StartDraft(Game existing)
        {
            draft = NewDraft(existing);
            draftStart = draft.Signature();
            editError = null;
        }

        /// <summary>Dal menu principale: la pagina si apre sopra quella attuale e «indietro» ci ritorna.</summary>
        void OpenEdit(Game existing)
        {
            StartDraft(existing);
            DrawerGo("edit", navIdx);
        }

        /// <summary>Dal menu del gioco («Avanzate»): il pannello si apre direttamente sulla pagina e «indietro» lo chiude.</summary>
        async void OpenEditFromGame(Game g)
        {
            await Task.Delay(120);
            OpenDrawer();
            StartDraft(g);
            pageStack.Clear(); pageStack.Add("edit");
            navIndex.Clear(); navScroll.Clear();
            RenderDrawerPage(-1);
        }

        // ------------------------------------------------------------- uscita con modifiche non salvate
        /// <summary>true se l'uscita va prima confermata (la pagina di conferma è stata aperta).</summary>
        bool EditGuard(bool closing)
        {
            if (!drawerOpen || draft == null) return false;
            var page = pageStack[pageStack.Count - 1];
            if (page == "discard" || (!closing && page != "edit") || draft.Signature() == draftStart) return false;
            discardClose = closing;
            DrawerGo("discard", Math.Max(0, navIdx));
            return true;
        }

        /// <summary>Chiusura chiesta dall'utente (X, tasto del menu, tocco fuori).</summary>
        void TryCloseDrawer()
        {
            if (!EditGuard(true)) CloseDrawer();
        }

        void BuildDiscardPage()
        {
            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.T("Ci sono modifiche non salvate. Vuoi scartarle?"), TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(10, 12, 10, 8)
            });
            FooterButton(Loc.T("Continua"), () => DrawerGoBack());
            FooterButton(Loc.T("Scarta"), () =>
            {
                draft = null;
                if (discardClose || pageStack[0] == "edit") { CloseDrawer(); return; }
                // si toglie la conferma e poi si torna indietro dalla pagina di modifica
                pageStack.RemoveAt(pageStack.Count - 1);
                navIndex.RemoveAt(navIndex.Count - 1); navScroll.RemoveAt(navScroll.Count - 1);
                DrawerGoBack();
            });
        }

        // ------------------------------------------------------------- la pagina
        void EditLine(params Control[] controls) => editLines.Add(controls.ToList());

        void EditHook(Control c, string key)
        {
            c.Tag = key;
            c.GotFocus += (s, e) => NavFocused(c);
        }

        void EditToggle(string key, string text, string glyph, Func<bool> on, Action flip)
        {
            var row = MakeRow(DTog(text, glyph, on, flip), drawerRows.Count);
            row.Tag = key;
            DrawerList.Children.Add(row);
            EditLine(row);
        }

        TextBox EditBox(string key, string value, string hint, Action<string> set)
        {
            var tb = new TextBox
            {
                Text = value ?? "", PlaceholderText = hint, FontSize = 14, BorderThickness = new Thickness(2),
                HorizontalAlignment = HorizontalAlignment.Stretch
            };
            EditHook(tb, key);
            tb.TextChanged += (s, e) => set(tb.Text);
            navPaint[tb] = on => { if (on) tb.BorderBrush = Accent(); else tb.ClearValue(Control.BorderBrushProperty); };
            return tb;
        }

        Button EditButton(string key, object content, Action click)
        {
            var b = new Button { Content = content, FontSize = 14, MinHeight = 34, UseSystemFocusVisuals = false };
            SoftFocus(b);
            EditHook(b, key);
            b.Click += (s, e) => click();
            return b;
        }

        /// <summary>Etichetta (con icona), casella e, se serve, «Sfoglia» e la spunta «Auto» che disattiva entrambi.</summary>
        void EditField(string key, string label, string glyph, string value, string hint, Action<string> set, string kind = null, Func<bool> auto = null, Action<bool> setAuto = null)
        {
            bool off = auto != null && auto();
            if (label != null)
            {
                var head = new Grid { Margin = new Thickness(10, 8, 6, 2), ColumnSpacing = 10 };
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(22) });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                if (glyph != null) head.Children.Add(new FontIcon { Glyph = glyph, FontSize = 16, VerticalAlignment = VerticalAlignment.Center });
                var t = new TextBlock { Text = label, FontSize = 14, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
                Grid.SetColumn(t, 1);
                head.Children.Add(t);
                if (auto != null)
                {
                    var mark = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
                    mark.Children.Add(new FontIcon { Glyph = off ? "\uE73A" : "\uE739", FontSize = 15 });
                    mark.Children.Add(new TextBlock { Text = "Auto", FontSize = 13 });
                    var a = EditButton("auto-" + key, mark, () => { setAuto(!auto()); RenderDrawerPage(); });
                    Grid.SetColumn(a, 2);
                    head.Children.Add(a);
                    EditLine(a);
                }
                DrawerList.Children.Add(head);
            }

            var grid = new Grid { ColumnSpacing = 6, Margin = new Thickness(label == null ? 42 : 10, 2, 6, 2) };
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            var tb = EditBox("box-" + key, off ? "" : value, off ? Loc.T("Automatica") : hint, set);
            tb.IsEnabled = !off;
            grid.Children.Add(tb);
            Button br = null;
            if (kind != null)
            {
                var d = draft;
                br = EditButton("browse-" + key, Loc.T("Sfoglia"), async () =>
                {
                    var p = await BrowsePathAsync(kind);
                    if (d != draft || string.IsNullOrEmpty(p)) return;
                    set(p);
                    if (EditPageOpen) RenderDrawerPage();
                });
                br.IsEnabled = !off;
                Grid.SetColumn(br, 1);
                grid.Children.Add(br);
            }
            DrawerList.Children.Add(grid);
            if (!off)
            {
                if (br != null) EditLine(tb, br); else EditLine(tb);
            }
        }

        static Border EditSeparator() => new Border
        {
            Height = 1, Margin = new Thickness(8, 8, 8, 4), Opacity = 0.35,
            Background = new Windows.UI.Xaml.Media.SolidColorBrush(Windows.UI.Colors.Gray)
        };

        void BuildEditPage()
        {
            editLines.Clear();
            var d = draft;
            if (d == null) return;

            if (editError != null)
                DrawerList.Children.Add(new TextBlock { Text = editError, FontSize = 13, FontWeight = Windows.UI.Text.FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 8, 10, 0) });

            if (d.IsManual)
            {
                EditField("name", Loc.T("Nome"), "\uE8D2", d.Name, "", v => d.Name = v);
                EditField("path", Loc.T("Percorso o URL"), "\uE71B", d.Path, @"C:\Giochi\gioco.exe", v => d.Path = v, "exe");
                EditField("args", Loc.T("Argomenti (opzionale)"), "\uE713", d.Args, "", v => d.Args = v);
            }
            EditToggle("nameshown", Loc.T("Mostra sempre il nome del gioco"), "\uE8EC", () => d.NameShown, () => d.NameShown = !d.NameShown);

            // --- icona: interruttore; se acceso, quella del client (trovata dalla scansione) o un file scelto
            DrawerList.Children.Add(EditSeparator());
            EditToggle("icon", Loc.T("Icona"), "\uE7FC", () => d.IconOn, () => d.IconOn = !d.IconOn);
            if (d.IconOn)
            {
                var pair = new Grid { ColumnSpacing = 6, Margin = new Thickness(42, 2, 6, 4) };
                var line = new List<Control>();
                int col = 0;
                foreach (var (file, text) in new[] { (false, "Client"), (true, "Manuale") })
                {
                    var f = file;
                    pair.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    var b = EditButton("src-" + text, Loc.T(text), () => { d.IconFromFile = f; RenderDrawerPage(); });
                    b.HorizontalAlignment = HorizontalAlignment.Stretch;
                    if (d.IconFromFile == f)
                    {
                        b.BorderBrush = Accent(); b.BorderThickness = new Thickness(2);
                        b.FontWeight = Windows.UI.Text.FontWeights.SemiBold;
                    }
                    Grid.SetColumn(b, col++);
                    pair.Children.Add(b);
                    line.Add(b);
                }
                DrawerList.Children.Add(pair);
                editLines.Add(line);

                if (d.IconFromFile)
                    EditField("iconfile", null, null, d.IconFile, @"C:\Immagini\icona.png", v => d.IconFile = v, "icon");
                else if (d.IsManual)
                {
                    var row = MakeRow(DNav(Loc.T("Quale client"), null, "editclient",
                        () => d.IconClient.Length == 0 ? Loc.T("Automatico") : IconClients.FirstOrDefault(c => c.Tag == d.IconClient).Name), drawerRows.Count);
                    row.Tag = "iconclient";
                    DrawerList.Children.Add(row);
                    EditLine(row);
                }
            }

            // --- copertine
            DrawerList.Children.Add(EditSeparator());
            DrawerList.Children.Add(MakeSection(Loc.T("Copertine personalizzate")));
            foreach (var (tag, label) in FormatList)
            {
                var t = tag;
                EditField("cover-" + t, Loc.T("Copertina") + " " + Loc.T(label).ToLowerInvariant(), "\uE8B9", d.Cover[t], @"C:\Immagini\copertina.jpg",
                    v => d.Cover[t] = v, "image", () => d.CoverAuto[t], v => d.CoverAuto[t] = v);
            }

            // --- GIF: i campi compaiono solo con l'interruttore acceso
            DrawerList.Children.Add(EditSeparator());
            EditToggle("gif", Loc.T("Animazioni GIF"), "\uE714", () => d.GifOn, () => d.GifOn = !d.GifOn);
            if (d.GifOn)
            {
                EditField("gif-all", Loc.T("GIF per tutti i formati"), null, d.Gif[""], @"C:\Immagini\animazione.gif", v => d.Gif[""] = v, "gif");
                foreach (var (tag, label) in FormatList)
                {
                    var t = tag;
                    EditField("gif-" + t, Loc.T("GIF") + " " + Loc.T(label).ToLowerInvariant(), null, d.Gif[t], @"C:\Immagini\animazione.gif", v => d.Gif[t] = v, "gif");
                }
                DrawerList.Children.Add(new TextBlock { Text = Loc.T("La GIF di un formato ha la precedenza su quella per tutti i formati."), FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(10, 4, 10, 4) });
            }

            var save = FooterButton(Loc.T("Salva"), EditSave);
            EditHook(save, "save");
            var cancel = FooterButton(Loc.T("Annulla"), () => DrawerGoBack());
            EditHook(cancel, "cancel");
            EditLine(save, cancel);
        }

        List<DItem> EditClientItems()
        {
            var l = new List<DItem>();
            var d = draft;
            if (d == null) return l;
            l.Add(DOpt(Loc.T("Automatico"), () => d.IconClient.Length == 0, () => d.IconClient = ""));
            foreach (var c in IconClients) { var t = c.Tag; l.Add(DOpt(c.Name, () => d.IconClient == t, () => d.IconClient = t)); }
            return l;
        }

        // ------------------------------------------------------------- tasti
        /// <summary>true se il tasto serve alla casella di testo in uso (lettere, spazio, frecce a sinistra e destra...).</summary>
        bool EditTyping(VirtualKey key) =>
            EditPageOpen && !IsPadKey(key) && FocusManager.GetFocusedElement() is TextBox
            && key != VirtualKey.Escape && key != VirtualKey.Up && key != VirtualKey.Down && key != VirtualKey.Enter;

        /// <summary>Su/giù cambiano riga, sinistra/destra si muovono tra i controlli della riga.</summary>
        void EditMove(Windows.UI.Xaml.Input.FocusNavigationDirection dir)
        {
            var cur = navIdx >= 0 && navIdx < navList.Count ? navList[navIdx] : null;
            int line = editLines.FindIndex(x => x.Contains(cur));
            if (line < 0) { SetNav(0); return; }
            int pos = editLines[line].IndexOf(cur);
            if (dir == FocusNavigationDirection.Left || dir == FocusNavigationDirection.Right)
            {
                int k = pos + (dir == FocusNavigationDirection.Right ? 1 : -1);
                if (k >= 0 && k < editLines[line].Count) SetNav(navList.IndexOf(editLines[line][k]));
                return;
            }
            int next = line + (dir == FocusNavigationDirection.Down ? 1 : -1);
            if (next < 0 || next >= editLines.Count) return;
            SetNav(navList.IndexOf(editLines[next][0]));
        }

        /// <summary>A / Invio: sulla casella apre la tastiera su schermo (Invio passa alla riga sotto), sugli altri preme il pulsante.</summary>
        void EditActivate(Control cur, VirtualKey key)
        {
            if (cur is TextBox tb)
            {
                if (key != VirtualKey.GamepadA) { EditMove(FocusNavigationDirection.Down); return; }
                tb.Focus(FocusState.Programmatic);
                try { Windows.UI.ViewManagement.InputPane.GetForCurrentView().TryShow(); } catch { }
                return;
            }
            InvokeButton(cur as Button);
        }

        // ------------------------------------------------------------- salvataggio
        async void EditSave()
        {
            var d = draft;
            if (d == null) return;
            if (d.IsManual && d.Path.Trim().Trim('"').Length == 0)
            {
                editError = Loc.T("Indica il percorso o l'URL del gioco.");
                RenderDrawerPage();
                DrawerScroll.ChangeView(null, 0, null);
                return;
            }
            CloseDrawer();
            try { await ApplyDraftAsync(d); }
            catch (Exception ex) { Status.Text = ex.Message; }
        }

        async Task ApplyDraftAsync(GameDraft d)
        {
            string gid = d.Id;

            // --- il gioco
            Game game = d.Existing;
            if (d.IsManual)
            {
                var target = d.Path.Trim().Trim('"');
                var title = d.Name.Trim();
                if (title.Length == 0) title = System.IO.Path.GetFileNameWithoutExtension(target);
                bool isUri = IsUrl(target);
                game = new Game
                {
                    Id = gid, Name = title, Source = "manual", Kind = isUri ? "uri" : "exe",
                    Target = target, Args = d.Args.Trim(), WorkDir = d.Existing?.WorkDir,
                    IconPath = isUri ? null : target
                };
                user.Manual.RemoveAll(x => x.Id == game.Id);
                user.Manual.Add(game);
            }

            // --- icona
            var errors = new List<string>();
            string newMode = !d.IconOn ? "none" : d.IconFromFile ? "file" : d.IsManual && d.IconClient.Length > 0 ? "client:" + d.IconClient : "";
            string newFile = newMode == "file" ? d.IconFile.Trim().Trim('"') : "";
            if (newMode == "file" && newFile.Length == 0) { newMode = ""; errors.Add(Loc.T("Icona: nessun file indicato")); }
            if (newMode.Length == 0) { user.IconMode.Remove(gid); user.IconFile.Remove(gid); }
            else { user.IconMode[gid] = newMode; if (newFile.Length > 0) user.IconFile[gid] = newFile; else user.IconFile.Remove(gid); }
            await Store.DeleteBadgeIconAsync(gid);

            // --- copertine
            foreach (var (tag, _) in FormatList)
            {
                var key = gid + "|" + tag;
                var p = d.CoverAuto[tag] ? "" : d.Cover[tag].Trim().Trim('"');
                user.CoverPaths.TryGetValue(key, out var old);
                // percorso invariato: niente da fare, salvo che il file in cache sia sparito (cache svuotata) e vada riletto
                if (p == (old ?? "") && !(p.Length > 0 && !IsUrl(p) && !await Covers.HasCachedAsync(game, tag))) continue;
                try
                {
                    if (p.Length == 0)
                    {
                        await Covers.SetOverrideAsync(game, tag, user, null);
                        user.CoverPaths.Remove(key);
                    }
                    else if (IsUrl(p))
                    {
                        await Covers.SetOverrideAsync(game, tag, user, p);
                        user.CoverPaths[key] = p;
                    }
                    else if (await ApplyLocalCoverAsync(game, tag, p, errors)) user.CoverPaths[key] = p;
                }
                catch (Exception ex) { errors.Add(ex.Message); }
            }

            // --- GIF
            foreach (var kv in d.Gif)
            {
                var key = kv.Key.Length == 0 ? gid : gid + "|" + kv.Key;
                var p = kv.Value.Trim().Trim('"');
                user.GifPaths.TryGetValue(key, out var old);
                if (p == (old ?? "")) continue;
                try
                {
                    if (p.Length == 0)
                    {
                        if (user.Gifs.Remove(key)) await Store.DeleteGifAsync(key);
                        user.GifPaths.Remove(key);
                    }
                    else if (await ApplyGifAsync(key, p, errors)) user.GifPaths[key] = p;
                }
                catch (Exception ex) { errors.Add(ex.Message); }
            }
            // spento = le GIF restano salvate ma non si animano
            if (d.GifOn || GifKeysOf(gid).Count == 0) user.GifOff.Remove(gid); else user.GifOff.Add(gid);
            if (d.NameShown) user.NameShown.Add(gid); else user.NameShown.Remove(gid);

            await SaveUser();
            vms.Remove(gid); // ricrea la tessera con i nuovi dati
            Rebuild();
            Status.Text = errors.Count > 0 ? string.Join(" · ", errors) : "";
        }
    }
}
