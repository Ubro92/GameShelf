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
            if (GifKeysOf(g.Id).Count > 0)
                Add(Loc.T("Rimuovi animazione"), async () =>
                {
                    await RemoveGifsAsync(g.Id);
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

            Add(Loc.T("Modifica"), async () => await EditAsync(g));
            if (g.Source == "manual")
            {
                Add(Loc.T("Rimuovi"), async () =>
                {
                    user.Manual.RemoveAll(x => x.Id == g.Id);
                    await RemoveGifsAsync(g.Id);
                    user.Effects.Remove(g.Id);
                    vms.Remove(g.Id);
                    await SaveUser();
                    Rebuild();
                });
            }
        }

        List<string> GifKeysOf(string id) => user.Gifs.Where(k => k == id || k.StartsWith(id + "|")).ToList();

        async Task RemoveGifsAsync(string id)
        {
            foreach (var k in GifKeysOf(id)) { user.Gifs.Remove(k); await Store.DeleteGifAsync(k); }
            foreach (var k in user.GifPaths.Keys.Where(x => x == id || x.StartsWith(id + "|")).ToList()) user.GifPaths.Remove(k);
        }

        async Task<string> BrowsePathAsync(bool gif)
        {
            try
            {
                await HideBarForDialogAsync();
                var r = await HelperBridge.SendAsync(new { cmd = gif ? "pickgifpath" : "pickimagepath" });
                return (string)r["data"];
            }
            catch (Exception ex) { Status.Text = ex.Message; return null; }
        }

        // ---------------------------------------------------- giochi manuali
        async void Add_Click(object s, RoutedEventArgs e) => await EditAsync(null);

        async Task EditAsync(Game existing)
        {
            var name = new TextBox { Header = Loc.T("Nome"), Text = existing?.Name ?? "" };
            var path = new TextBox { Header = Loc.T("Percorso o URL"), PlaceholderText = @"C:\Giochi\gioco.exe", Text = existing?.Target ?? "" };
            var args = new TextBox { Header = Loc.T("Argomenti (opzionale)"), Text = existing?.Args ?? "" };

            var panel = new StackPanel { Spacing = 10, MinWidth = 320 };
            bool isManual = existing == null || existing.Source == "manual";
            if (isManual)
            {
                panel.Children.Add(name);
                panel.Children.Add(path);
                panel.Children.Add(args);
            }

            // L'icona dell'eseguibile come icona del client: ha senso solo per un programma, non per un indirizzo
            bool IsUrl(string t) => Regex.IsMatch(t.Trim(), @"^[a-zA-Z][a-zA-Z0-9+.\-]+://");
            var exeIcon = new CheckBox { Content = Loc.T("Usa l'icona del programma come icona del client"), IsChecked = existing?.UseExeIcon ?? false, IsEnabled = !IsUrl(path.Text) };
            path.TextChanged += (s2, e2) => exeIcon.IsEnabled = !IsUrl(path.Text);
            if (isManual) panel.Children.Add(exeIcon);

            // Copertine e GIF personalizzate: un percorso per ogni formato, così il cambio di formato non perde nulla
            var coverBoxes = new Dictionary<string, TextBox>();
            var gifBoxes = new Dictionary<string, TextBox>();
            string gid = existing?.Id;
            if (existing != null)
            {
                TextBox PathRow(string header, string initial, bool gif)
                {
                    var tb = new TextBox { Header = header, Text = initial ?? "", PlaceholderText = gif ? @"C:\Immagini\animazione.gif" : @"C:\Immagini\copertina.jpg", HorizontalAlignment = HorizontalAlignment.Stretch };
                    var br = new Button { Content = Loc.T("Sfoglia"), VerticalAlignment = VerticalAlignment.Bottom };
                    br.Click += async (s2, e2) =>
                    {
                        var p = await BrowsePathAsync(gif);
                        if (!string.IsNullOrEmpty(p)) tb.Text = p;
                    };
                    var row = new Grid { ColumnSpacing = 8 };
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                    row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                    Grid.SetColumn(br, 1);
                    row.Children.Add(tb); row.Children.Add(br);
                    panel.Children.Add(row);
                    return tb;
                }

                panel.Children.Add(new TextBlock { Text = Loc.T("Copertine personalizzate"), FontWeight = Windows.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
                panel.Children.Add(new TextBlock { Text = Loc.T("Lascia vuoto per la copertina automatica."), FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
                foreach (var (tag, label) in FormatList)
                {
                    user.CoverPaths.TryGetValue(gid + "|" + tag, out var cp);
                    coverBoxes[tag] = PathRow(Loc.T("Copertina") + " " + Loc.T(label).ToLowerInvariant(), cp, false);
                }
                panel.Children.Add(new TextBlock { Text = Loc.T("Animazioni GIF"), FontWeight = Windows.UI.Text.FontWeights.SemiBold, Margin = new Thickness(0, 8, 0, 0) });
                panel.Children.Add(new TextBlock { Text = Loc.T("La GIF di un formato ha la precedenza su quella per tutti i formati."), FontSize = 12, Opacity = 0.7, TextWrapping = TextWrapping.Wrap });
                user.GifPaths.TryGetValue(gid, out var gall);
                gifBoxes[""] = PathRow(Loc.T("GIF per tutti i formati"), gall, true);
                foreach (var (tag, label) in FormatList)
                {
                    user.GifPaths.TryGetValue(gid + "|" + tag, out var gp);
                    gifBoxes[tag] = PathRow(Loc.T("GIF") + " " + Loc.T(label).ToLowerInvariant(), gp, true);
                }
            }

            var dialog = new ContentDialog
            {
                Title = Loc.T(existing == null ? "Aggiungi gioco" : "Modifica gioco"),
                Content = existing == null ? (UIElement)panel : new ScrollViewer { Content = panel, MaxHeight = 520, VerticalScrollBarVisibility = ScrollBarVisibility.Auto },
                PrimaryButtonText = Loc.T("Salva"),
                CloseButtonText = Loc.T("Annulla"),
                DefaultButton = ContentDialogButton.Primary
            };

            if (await ShowModal(dialog) != ContentDialogResult.Primary) return;

            var errors = new List<string>();
            if (existing != null)
            {
                foreach (var (tag, _) in FormatList)
                {
                    var key = gid + "|" + tag;
                    var p = coverBoxes[tag].Text.Trim().Trim('"');
                    user.CoverPaths.TryGetValue(key, out var old);
                    if (p == (old ?? "")) continue;
                    try
                    {
                        if (p.Length == 0)
                        {
                            await Covers.SetOverrideAsync(existing, tag, user, null);
                            user.CoverPaths.Remove(key);
                        }
                        else
                        {
                            var r = await HelperBridge.SendAsync(new { cmd = "readimage", path = p });
                            var b64 = (string)r["data"];
                            if (string.IsNullOrEmpty(b64)) { errors.Add((string)r["error"] ?? p); continue; }
                            await Covers.SetLocalAsync(existing, tag, user, Convert.FromBase64String(b64));
                            user.CoverPaths[key] = p;
                        }
                    }
                    catch (Exception ex) { errors.Add(ex.Message); }
                }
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
                        else
                        {
                            var r = await HelperBridge.SendAsync(new { cmd = "readgif", path = p });
                            var b64 = (string)r["data"];
                            if (string.IsNullOrEmpty(b64)) { errors.Add((string)r["error"] ?? p); continue; }
                            await Store.SaveGifAsync(key, Convert.FromBase64String(b64));
                            user.Gifs.Add(key);
                            user.GifPaths[key] = p;
                        }
                    }
                    catch (Exception ex) { errors.Add(ex.Message); }
                }
                if (!isManual)
                {
                    await SaveUser();
                    vms.Remove(existing.Id);
                    Rebuild();
                    Status.Text = errors.Count > 0 ? string.Join(" · ", errors) : "";
                    return;
                }
            }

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
            if (errors.Count > 0) Status.Text = string.Join(" · ", errors);
        }
    }
}
