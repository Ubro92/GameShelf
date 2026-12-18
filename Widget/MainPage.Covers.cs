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
    public sealed partial class MainPage
    {

        // ---------------------------------------------------- SteamGridDB
        async void Sgdb_Click(object s, RoutedEventArgs e) => await AskKeyAsync();

        async Task<bool> AskKeyAsync()
        {
            var box = new TextBox { Text = user.SgdbKey ?? "", PlaceholderText = Loc.T("incolla qui la chiave") };
            var label = new TextBlock { Text = Loc.T("Chiave API SteamGridDB"), FontSize = 13, Opacity = 0.8 };
            var paste = new Button { Content = new TextBlock { Text = Loc.T("Incolla dagli appunti"), FontSize = 14 }, HorizontalAlignment = HorizontalAlignment.Stretch };
            var info = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            var note = new TextBlock
            {
                Text = Loc.T("Serve per scaricare le copertine mancanti o alternative. Resta salvata solo su questo PC. La trovi su steamgriddb.com → Preferences → API."),
                TextWrapping = TextWrapping.Wrap, Opacity = 0.7, FontSize = 12
            };
            var link = new HyperlinkButton
            {
                Content = new TextBlock { Text = Loc.T("Apri la pagina della chiave"), FontSize = 14, TextWrapping = TextWrapping.Wrap },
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
            panel.Children.Add(label); panel.Children.Add(box); panel.Children.Add(paste); panel.Children.Add(info);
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
                await InfoAsync(Loc.T("Copertine online"), Status.Text);
                if (!ok) return false;
            }
            vms.Clear();
            Rebuild();
            return key.Length > 0;
        }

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

        async void SetFlip(Game g, bool on)
        {
            if (on) user.FxFlip.Add(g.Id); else user.FxFlip.Remove(g.Id);
            await SaveUser();
            if (vms.TryGetValue(g.Id, out var v) && Shelf.ContainerFromItem(v) is GridViewItem ci) UpdateTile(ci);
        }

        async void SetLevel(Game g, int pct)
        {
            if (pct == 100) user.FxLevel.Remove(g.Id); else user.FxLevel[g.Id] = pct;
            await SaveUser();
            if (vms.TryGetValue(g.Id, out var v) && Shelf.ContainerFromItem(v) is GridViewItem ci) UpdateTile(ci);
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
                var file = await BrowsePathAsync("gif");
                if (string.IsNullOrEmpty(file)) { Status.Text = ""; return; }
                var errors = new List<string>();
                if (!await ApplyGifAsync(g.Id, file, errors)) { Status.Text = string.Join(" · ", errors); return; }
                user.GifPaths[g.Id] = file;
                user.GifOff.Remove(g.Id);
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

            var boxLabel = new TextBlock { Text = Loc.T("Cerca per nome o App ID Steam"), FontSize = 13, Opacity = 0.8 };
            var box = new TextBox { Text = g.Name ?? "" };
            var steamBtn = new Button { Content = "Steam" };
            var gridBtn = new Button { Content = "SteamGridDB", IsEnabled = !string.IsNullOrWhiteSpace(user.SgdbKey) };
            var fileBtn = new Button { Content = Loc.T("Sfoglia") };
            var info = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            // Risultati: righe di pulsanti (non una GridView: dentro il menu si vedeva una sola copertina e non era selezionabile)
            var resultsHost = new StackPanel { Spacing = 8 };
            var cells = new List<Button>();
            CoverChoice selected = null;
            int perRow = Math.Max(1, (int)((Math.Min(Drawer.Width <= 0 ? 380 : Drawer.Width, 400) - 40) / (w + 14)));

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            buttons.Children.Add(steamBtn); buttons.Children.Add(gridBtn); buttons.Children.Add(fileBtn);
            var moreBtn = new Button { Content = Loc.T("Carica altri"), HorizontalAlignment = HorizontalAlignment.Stretch, IsEnabled = false };
            var panel = new StackPanel { Spacing = 8, Width = 440 };
            panel.Children.Add(boxLabel); panel.Children.Add(box); panel.Children.Add(buttons); panel.Children.Add(info); panel.Children.Add(resultsHost); panel.Children.Add(moreBtn);
            panel.Children.Add(new TextBlock { Text = Loc.T("Tasto destro o X: salva l'immagine su disco"), FontSize = 12, Opacity = 0.6, TextWrapping = TextWrapping.Wrap });

            var dialog = new ContentDialog
            {
                Title = Loc.F("Copertina di {0}", g.Name),
                Content = panel,
                PrimaryButtonText = Loc.T("Usa questa"),
                SecondaryButtonText = Loc.T("Automatica"),
                CloseButtonText = Loc.T("Annulla"),
                IsPrimaryButtonEnabled = false
            };
            void PaintCells()
            {
                var sel = new SolidColorBrush(Color.FromArgb(0x77, Accent().Color.R, Accent().Color.G, Accent().Color.B));
                foreach (var c in cells) c.Background = c.Tag == selected ? (Brush)sel : new SolidColorBrush(Colors.Transparent);
                dialog.IsPrimaryButtonEnabled = selected != null;
            }

            Button MakeCell(string thumb, string url, string caption)
            {
                var choice = new CoverChoice { Url = url };
                var img = new Image { Width = w, Height = h, Stretch = Stretch.UniformToFill, Source = new BitmapImage(new Uri(thumb)) { DecodePixelWidth = 220 } };
                // se la miniatura non si carica la cella resta visibile (grigia, con "!")
                var holder = new Grid { Width = w, Height = h, Background = new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80)) };
                holder.Children.Add(img);
                ((BitmapImage)img.Source).ImageFailed += (s3, e3) => holder.Children.Add(new TextBlock { Text = "!", FontSize = 18, Opacity = 0.6, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
                var content = new StackPanel { Spacing = 2 };
                content.Children.Add(holder);
                if (!string.IsNullOrEmpty(caption))
                    content.Children.Add(new TextBlock { Text = caption, FontSize = 11, Width = w, TextTrimming = TextTrimming.CharacterEllipsis });
                var b = new Button { Tag = choice, Content = content, Padding = new Thickness(3), Background = new SolidColorBrush(Colors.Transparent), BorderThickness = new Thickness(2), UseSystemFocusVisuals = false };
                b.Click += (s3, e3) =>
                {
                    if (selected == choice) { DlgDone(ContentDialogResult.Primary); return; } // secondo clic / A sulla stessa: la usa
                    selected = choice; PaintCells();
                };
                b.RightTapped += (s3, e3) => { selected = choice; PaintCells(); e3.Handled = true; dlgContext?.Invoke(); };
                return b;
            }

            void Show(IEnumerable<(string thumb, string url, string caption)> items, bool append = false)
            {
                if (!append)
                {
                    // le miniature della ricerca precedente si rilasciano: niente immagini accumulate
                    foreach (var c in cells)
                        foreach (var im in ((StackPanel)c.Content).Children.OfType<Grid>().SelectMany(x => x.Children.OfType<Image>())) im.Source = null;
                    cells.Clear(); selected = null;
                }
                foreach (var (thumb, url, caption) in items) cells.Add(MakeCell(thumb, url, caption));

                foreach (var row in resultsHost.Children.OfType<StackPanel>()) row.Children.Clear();
                resultsHost.Children.Clear();
                for (int k = 0; k < cells.Count; k += perRow)
                {
                    var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                    foreach (var c in cells.Skip(k).Take(perRow)) row.Children.Add(c);
                    resultsHost.Children.Add(row);
                }
                PaintCells();
                info.Text = cells.Count == 0 ? Loc.T("Nessun risultato.") : Loc.F("{0} risultati", cells.Count) + (SteamGridDb.LastInfo != null && !append ? " (" + SteamGridDb.LastInfo + ")" : "");
                // i controlli nuovi vanno raggiunti anche con il controller: la pagina si ricostruisce
                if (drawerOpen && pageStack[pageStack.Count - 1] == "dlg") RenderDrawerPage(-2);
            }

            steamBtn.Click += async (s2, e2) =>
            {
                info.Text = Loc.T("Cerco su Steam…");
                moreBtn.IsEnabled = false;
                var hits = await SteamStore.SearchAsync(box.Text);
                var urls = await Task.WhenAll(hits.Select(async x => await SteamStore.FirstExistingAsync(await SteamStore.CoverUrlsAsync(x.Id, format))));
                Show(hits.Select((x, i) => (urls[i], urls[i], x.Name)).Where(t => t.Item1 != null));
            };

            int gridPage = 0;
            async Task GridSearch(bool more)
            {
                info.Text = Loc.T("Cerco su SteamGridDB…");
                moreBtn.IsEnabled = false;
                if (!more) gridPage = 0; else gridPage++;
                var found = await SteamGridDb.GridsAsync(user.SgdbKey, new Game { Id = g.Id, Name = box.Text.Trim() }, format, 50, gridPage);
                Show(found.Select(x => (x.Thumb, x.Url, x.Game)), more);
                moreBtn.IsEnabled = found.Count >= 10; // una pagina piena: probabilmente ce ne sono altre
                if (found.Count == 0 && SteamGridDb.LastError != null) info.Text = Loc.F("SteamGridDB: {0}", SteamGridDb.LastError);
            }
            gridBtn.Click += async (s2, e2) => await GridSearch(false);
            moreBtn.Click += async (s2, e2) => await GridSearch(true);

            // salvare l'immagine selezionata su disco (opzionale: scegliendola va comunque in cache)
            async Task SaveSelected()
            {
                var choice = selected;
                if (choice == null) { info.Text = Loc.T("Seleziona prima un'immagine."); return; }
                info.Text = Loc.T("Scarico l'immagine…");
                var bytes = await Covers.FetchAsync(choice.Url);
                if (bytes == null) { info.Text = Loc.T("Impossibile scaricare l'immagine."); return; }
                string ext = System.IO.Path.GetExtension(new Uri(choice.Url).AbsolutePath);
                if (string.IsNullOrEmpty(ext) || ext.Length > 5) ext = ".jpg";
                await HideBarForDialogAsync();
                var r = await HelperBridge.SendAsync(new { cmd = "saveimage", name = Store.Safe(g.Name ?? "copertina") + "_" + format + ext, data = Convert.ToBase64String(bytes) });
                var path = (string)r["path"];
                info.Text = string.IsNullOrEmpty(path) ? "" : Loc.F("Salvata in {0}", path);
            }
            dlgContext = async () => { try { await SaveSelected(); } catch (Exception ex) { info.Text = ex.Message; } };
            string localFile = null;
            fileBtn.Click += async (s2, e2) =>
            {
                try
                {
                    info.Text = Loc.T("Scegli un'immagine nella finestra che si apre…");
                    var file = await BrowsePathAsync("image");
                    if (!string.IsNullOrEmpty(file)) { localFile = file; DlgDone(ContentDialogResult.None); }
                    else info.Text = Loc.T("Nessun file scelto.");
                }
                catch (Exception ex) { info.Text = Loc.F("Impossibile aprire il file: {0}", ex.Message); }
            };

            // Primo elenco: SteamGridDB se c'è la chiave, altrimenti Steam
            Action opened = () =>
            {
                if (gridBtn.IsEnabled) gridBtn.Command = null;
                (gridBtn.IsEnabled ? gridBtn : steamBtn).Focus(FocusState.Programmatic);
                if (gridBtn.IsEnabled) Invoke(gridBtn); else Invoke(steamBtn);
            };

            var result = await ShowModal(dialog, opened);

            // La scelta finisce anche nel campo del formato in uso di Avanzate (percorso del file o indirizzo)
            var key = g.Id + "|" + format;
            if (localFile != null)
            {
                var errors = new List<string>();
                if (!await ApplyLocalCoverAsync(g, format, localFile, errors)) { Status.Text = string.Join(" · ", errors); return; }
                user.CoverPaths[key] = localFile;
            }
            else if (result == ContentDialogResult.Primary && selected is CoverChoice chosen)
            {
                await Covers.SetOverrideAsync(g, format, user, chosen.Url);
                user.CoverPaths[key] = chosen.Url;
            }
            else if (result == ContentDialogResult.Secondary)
            {
                await Covers.SetOverrideAsync(g, format, user, null);
                user.CoverPaths.Remove(key);
            }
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
    }
}
