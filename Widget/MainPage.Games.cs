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
            Add(Loc.T("Cerca copertina"), async () => await PickCoverAsync(g));

            // Con una GIF già scelta la voce attiva/disattiva l'animazione (i file restano); senza, apre la scelta del file
            if (GifKeysOf(g.Id).Count > 0)
            {
                var gifItem = new ToggleMenuFlyoutItem { Text = Loc.T("Animazione GIF"), IsChecked = !user.GifOff.Contains(g.Id) };
                gifItem.Click += async (s, e) => await SetGifEnabledAsync(g.Id, user.GifOff.Contains(g.Id));
                menu.Items.Add(gifItem);
            }
            else Add(Loc.T("Animazione GIF"), async () => await PickGifAsync(g));

            var fx = new MenuFlyoutSubItem { Text = Loc.T("Effetto") };
            string current = user.Effects.TryGetValue(g.Id, out var cur) ? cur : "";
            foreach (var (key, label) in new[] { ("", "Predefinito"), ("none", "Nessuno") }.Concat(EffectList.Skip(1).Select(f => (f.Tag, f.Name))))
            {
                var choice = new ToggleMenuFlyoutItem { Text = Loc.T(label), IsChecked = current == key };
                choice.Click += (s, e) => SetEffect(g, key);
                fx.Items.Add(choice);
            }
            fx.Items.Add(new MenuFlyoutSeparator());
            var flipItem = new ToggleMenuFlyoutItem { Text = Loc.T("Inverti"), IsChecked = user.FxFlip.Contains(g.Id) };
            flipItem.Click += (s, e) => SetFlip(g, !user.FxFlip.Contains(g.Id));
            fx.Items.Add(flipItem);
            var lvlMenu = new MenuFlyoutSubItem { Text = Loc.T("Intensità") };
            int curLevel = user.FxLevel.TryGetValue(g.Id, out var lv0) ? lv0 : 100;
            foreach (var (pct, label) in new[] { (50, "Bassa"), (100, "Predefinita"), (150, "Alta") })
            {
                int lvPct = pct;
                var lit = new ToggleMenuFlyoutItem { Text = Loc.T(label), IsChecked = curLevel == lvPct };
                lit.Click += (s, e) => SetLevel(g, lvPct);
                lvlMenu.Items.Add(lit);
            }
            fx.Items.Add(lvlMenu);
            menu.Items.Add(fx);
            if (user.CatOn) menu.Items.Add(BuildCatSubMenu(g));
            bool hidden = user.Hidden.Contains(g.Id);
            Add(Loc.T(hidden ? "Mostra nella libreria" : "Nascondi"), async () =>
            {
                if (hidden) user.Hidden.Remove(g.Id); else user.Hidden.Add(g.Id);
                await SaveUser();
                Rebuild();
            });

            Add(Loc.T("Avanzate"), async () => await EditAsync(g));
            if (g.Source == "manual")
            {
                Add(Loc.T("Rimuovi"), async () =>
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
                });
            }
        }

        List<string> GifKeysOf(string id) => user.Gifs.Where(k => k == id || k.StartsWith(id + "|")).ToList();

        static bool KeyOf(string key, string id) => key == id || key.StartsWith(id + "|");

        async Task RemoveGifsAsync(string id)
        {
            foreach (var k in GifKeysOf(id)) { user.Gifs.Remove(k); await Store.DeleteGifAsync(k); }
            foreach (var k in user.GifPaths.Keys.Where(x => KeyOf(x, id)).ToList()) user.GifPaths.Remove(k);
            user.GifOff.Remove(id);
        }

        /// <summary>Un gioco rimosso porta via anche le sue personalizzazioni.</summary>
        async Task ForgetCustomAsync(string id)
        {
            await RemoveGifsAsync(id);
            foreach (var k in user.CoverPaths.Keys.Where(x => KeyOf(x, id)).ToList()) user.CoverPaths.Remove(k);
            user.IconMode.Remove(id); user.IconFile.Remove(id);
            user.NameShown.Remove(id); user.FxFlip.Remove(id); user.FxLevel.Remove(id);
            await Store.DeleteBadgeIconAsync(id);
        }

        async Task SetGifEnabledAsync(string id, bool on)
        {
            if (on) user.GifOff.Remove(id); else user.GifOff.Add(id);
            await SaveUser();
            vms.Remove(id);
            Rebuild();
        }

        /// <summary>Finestra di sistema per scegliere un file (la Game Bar si nasconde); restituisce il percorso o null.</summary>
        async Task<string> BrowsePathAsync(string kind)
        {
            try
            {
                await HideBarForDialogAsync();
                var r = await HelperBridge.SendAsync(new { cmd = "pick" + kind + "path" }); // image | gif | icon | exe
                return (string)r["data"];
            }
            catch (Exception ex) { Status.Text = ex.Message; return null; }
        }

        static bool IsUrl(string t) => Regex.IsMatch((t ?? "").Trim(), @"^[a-zA-Z][a-zA-Z0-9+.\-]+://");

        static readonly (string Tag, string Name)[] IconClients =
            { ("steam", "Steam"), ("epic", "Epic Games"), ("gog", "GOG"), ("ubisoft", "Ubisoft Connect"), ("ea", "EA app"), ("rockstar", "Rockstar Games") };

        // ---------------------------------------------------- aggiungere e modificare
        async void Add_Click(object s, RoutedEventArgs e) => await EditAsync(null);

        /// <summary>Aggiungi gioco (existing = null), Modifica di un gioco manuale o Avanzate di uno trovato dalla scansione.</summary>
        async Task EditAsync(Game existing)
        {
            bool isManual = existing == null || existing.Source == "manual";
            string gid = existing?.Id ?? "manual:" + Guid.NewGuid().ToString("N");

            var name = new TextBox { Header = Loc.T("Nome"), Text = existing?.Name ?? "" };
            TextBox path = null; // creato più sotto, insieme al pulsante Sfoglia
            var args = new TextBox { Header = Loc.T("Argomenti (opzionale)"), Text = existing?.Args ?? "" };

            var panel = new StackPanel { Spacing = 10, MinWidth = 420, Margin = new Thickness(0, 0, 16, 0) }; // il margine a destra lascia posto alla barra di scorrimento

            // Riga "campo percorso + Sfoglia"; kind = tipo di file da scegliere (image | gif | icon | exe)
            var browseButtons = new List<Button>();
            (TextBox Box, StackPanel Row) PathRow(string header, string initial, string kind, string hint)
            {
                var tb = new TextBox { Header = header, Text = initial ?? "", PlaceholderText = hint, HorizontalAlignment = HorizontalAlignment.Stretch };
                var br = new Button { Content = Loc.T("Sfoglia"), VerticalAlignment = VerticalAlignment.Bottom };
                br.Click += async (s2, e2) =>
                {
                    var p = await BrowsePathAsync(kind);
                    if (!string.IsNullOrEmpty(p)) tb.Text = p;
                };
                var grid = new Grid { ColumnSpacing = 8 };
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                Grid.SetColumn(br, 1);
                grid.Children.Add(tb); grid.Children.Add(br);
                var holder = new StackPanel(); holder.Children.Add(grid);
                browseButtons.Add(br);
                return (tb, holder);
            }
            if (isManual)
            {
                var pathRow = PathRow(Loc.T("Percorso o URL"), existing?.Target, "exe", @"C:\Giochi\gioco.exe");
                path = pathRow.Box;
                panel.Children.Add(name); panel.Children.Add(pathRow.Row); panel.Children.Add(args);
            }

            void Label(string text, string note)
            {
                panel.Children.Add(new TextBlock { Text = text, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
                if (note != null) panel.Children.Add(new TextBlock { Text = note, FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
            }

            // --- Icona del client (il piccolo badge sulla tessera)
            user.IconMode.TryGetValue(gid, out var curMode);
            user.IconFile.TryGetValue(gid, out var curIconFile);
            if (curMode == "exe") curMode = "file"; // scelte vecchie: stesso campo
            string modeKind = string.IsNullOrEmpty(curMode) ? "" : curMode == "none" ? "none" : curMode.StartsWith("client:") ? "client" : "file";

            Label(Loc.T("Icona del client"), null);
            var modeBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            var modes = new List<(string Tag, string Name)> { ("", Loc.T("Automatica")) };
            if (isManual) modes.Add(("client", Loc.T("Un client")));
            modes.Add(("file", Loc.T("Da un file (exe, ico, png)")));
            modes.Add(("none", Loc.T("Nessuna")));
            foreach (var m in modes) modeBox.Items.Add(new ComboBoxItem { Content = m.Name, Tag = m.Tag });
            modeBox.SelectedIndex = Math.Max(0, modes.FindIndex(m => m.Tag == modeKind));
            var modeNote = new TextBlock { FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap };
            var clientBox = new ComboBox { HorizontalAlignment = HorizontalAlignment.Stretch };
            foreach (var c in IconClients) clientBox.Items.Add(new ComboBoxItem { Content = c.Name, Tag = c.Tag });
            string curClient = curMode != null && curMode.StartsWith("client:") ? curMode.Substring(7) : IconClients[0].Tag;
            clientBox.SelectedIndex = Math.Max(0, Array.FindIndex(IconClients, c => c.Tag == curClient));
            var fileRow = PathRow(Loc.T("File"), modeKind == "file" ? (curIconFile ?? existing?.IconPath) : null, "icon", @"C:\Giochi\gioco.exe");
            panel.Children.Add(modeBox); panel.Children.Add(modeNote); panel.Children.Add(clientBox); panel.Children.Add(fileRow.Row);
            string SelMode() => (modeBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "";
            void ShowModeFields()
            {
                var m = SelMode();
                clientBox.Visibility = m == "client" ? Visibility.Visible : Visibility.Collapsed;
                fileRow.Row.Visibility = m == "file" ? Visibility.Visible : Visibility.Collapsed;
                modeNote.Text = m == "none" ? Loc.T("Nessuna icona del client su questo gioco.")
                    : m == "client" ? Loc.T("Mostra l'icona del client scelto.")
                    : m == "file" ? Loc.T("Usa l'icona di un programma (.exe) o un'immagine (.ico, .png, .jpg).")
                    : !isManual ? Loc.T("Usa l'icona del client che ha trovato il gioco.")
                    : IsUrl(path.Text) ? Loc.T("Usa l'icona del client dell'indirizzo (steam://, com.epicgames.launcher://…).")
                    : Loc.T("Usa l'icona del programma del gioco.");
            }
            modeBox.SelectionChanged += (s2, e2) => ShowModeFields();
            if (isManual) path.TextChanged += (s2, e2) => ShowModeFields();
            ShowModeFields();

            // --- Copertine e GIF: un percorso per formato, così il cambio di formato non perde nulla
            var coverBoxes = new Dictionary<string, TextBox>();
            var gifBoxes = new Dictionary<string, TextBox>();
            Label(Loc.T("Copertine personalizzate"), Loc.T("Lascia vuoto per la copertina automatica."));
            foreach (var (tag, label) in FormatList)
            {
                user.CoverPaths.TryGetValue(gid + "|" + tag, out var cp);
                var row = PathRow(Loc.T("Copertina") + " " + Loc.T(label).ToLowerInvariant(), cp, "image", @"C:\Immagini\copertina.jpg");
                coverBoxes[tag] = row.Box; panel.Children.Add(row.Row);
            }

            Label(Loc.T("Animazioni GIF"), Loc.T("La GIF di un formato ha la precedenza su quella per tutti i formati."));
            var gifSwitch = new ToggleSwitch { IsOn = !user.GifOff.Contains(gid), OnContent = Loc.T("Animazione attiva"), OffContent = Loc.T("Animazione disattivata") };
            panel.Children.Add(gifSwitch);
            var gifFirst = browseButtons.Count;
            user.GifPaths.TryGetValue(gid, out var gall);
            var allRow = PathRow(Loc.T("GIF per tutti i formati"), gall, "gif", @"C:\Immagini\animazione.gif");
            gifBoxes[""] = allRow.Box; panel.Children.Add(allRow.Row);
            foreach (var (tag, label) in FormatList)
            {
                user.GifPaths.TryGetValue(gid + "|" + tag, out var gp);
                var row = PathRow(Loc.T("GIF") + " " + Loc.T(label).ToLowerInvariant(), gp, "gif", @"C:\Immagini\animazione.gif");
                gifBoxes[tag] = row.Box; panel.Children.Add(row.Row);
            }
            // con le GIF disattivate i campi restano com'erano ma non si modificano
            void GifFieldsState()
            {
                foreach (var tb in gifBoxes.Values) tb.IsEnabled = gifSwitch.IsOn;
                for (int i = gifFirst; i < browseButtons.Count; i++) browseButtons[i].IsEnabled = gifSwitch.IsOn;
            }
            gifSwitch.Toggled += (s2, e2) => GifFieldsState();
            GifFieldsState();

            // --- nome sulla tessera: di norma si vede solo senza copertina (o con selezione, se non nascosto)
            Label(Loc.T("Tessera"), null);
            var nameShown = new CheckBox { Content = Loc.T("Mostra sempre il nome del gioco"), IsChecked = user.NameShown.Contains(gid) };
            panel.Children.Add(nameShown);

            var dialog = new ContentDialog
            {
                Title = existing == null ? Loc.T("Aggiungi gioco") : isManual ? Loc.T("Modifica gioco") : Loc.F("Avanzate · {0}", existing.Name),
                Content = new ScrollViewer { Content = panel, MaxHeight = Math.Max(180, ActualHeight - 210), VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                PrimaryButtonText = Loc.T("Salva"),
                CloseButtonText = Loc.T("Annulla"),
                DefaultButton = ContentDialogButton.Primary
            };

            if (await ShowModal(dialog) != ContentDialogResult.Primary) return;

            // --- il gioco
            Game game = existing;
            if (isManual)
            {
                var target = path.Text.Trim().Trim('"');
                if (target.Length == 0) return;
                var title = name.Text.Trim();
                if (title.Length == 0) title = System.IO.Path.GetFileNameWithoutExtension(target);
                bool isUri = IsUrl(target);
                game = new Game
                {
                    Id = gid, Name = title, Source = "manual", Kind = isUri ? "uri" : "exe",
                    Target = target, Args = args.Text.Trim(), WorkDir = existing?.WorkDir,
                    IconPath = isUri ? null : target
                };
                user.Manual.RemoveAll(x => x.Id == game.Id);
                user.Manual.Add(game);
            }

            // --- icona del client
            var errors = new List<string>();
            string mode = SelMode();
            string newMode = mode == "client" ? "client:" + ((clientBox.SelectedItem as ComboBoxItem)?.Tag as string ?? IconClients[0].Tag) : mode;
            string newFile = mode == "file" ? fileRow.Box.Text.Trim().Trim('"') : "";
            if (mode == "file" && newFile.Length == 0) { newMode = ""; errors.Add(Loc.T("Icona: nessun file indicato")); }
            if (newMode.Length == 0) { user.IconMode.Remove(gid); user.IconFile.Remove(gid); }
            else { user.IconMode[gid] = newMode; if (newFile.Length > 0) user.IconFile[gid] = newFile; else user.IconFile.Remove(gid); }
            await Store.DeleteBadgeIconAsync(gid);

            // --- copertine
            foreach (var (tag, _) in FormatList)
            {
                var key = gid + "|" + tag;
                var p = coverBoxes[tag].Text.Trim().Trim('"');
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
            foreach (var kv in gifBoxes)
            {
                var key = kv.Key.Length == 0 ? gid : gid + "|" + kv.Key;
                var p = kv.Value.Text.Trim().Trim('"');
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
            if (gifSwitch.IsOn) user.GifOff.Remove(gid); else user.GifOff.Add(gid);
            if (nameShown.IsChecked == true) user.NameShown.Add(gid); else user.NameShown.Remove(gid);

            await SaveUser();
            vms.Remove(gid); // ricrea la tessera con i nuovi dati
            Rebuild();
            Status.Text = errors.Count > 0 ? string.Join(" · ", errors) : "";
        }

        /// <summary>Legge un'immagine dal percorso (tramite l'helper) e la salva come copertina di quel formato.</summary>
        async Task<bool> ApplyLocalCoverAsync(Game g, string format, string file, List<string> errors)
        {
            var r = await HelperBridge.SendAsync(new { cmd = "readimage", path = file });
            var b64 = (string)r["data"];
            if (string.IsNullOrEmpty(b64)) { errors.Add((string)r["error"] ?? file); return false; }
            await Covers.SetLocalAsync(g, format, user, Convert.FromBase64String(b64));
            return true;
        }

        /// <summary>Legge una GIF dal percorso (tramite l'helper) e la salva con la chiave "id" o "id|formato".</summary>
        async Task<bool> ApplyGifAsync(string key, string file, List<string> errors)
        {
            var r = await HelperBridge.SendAsync(new { cmd = "readgif", path = file });
            var b64 = (string)r["data"];
            if (string.IsNullOrEmpty(b64)) { errors.Add((string)r["error"] ?? file); return false; }
            await Store.SaveGifAsync(key, Convert.FromBase64String(b64));
            user.Gifs.Add(key);
            return true;
        }
    }
}
