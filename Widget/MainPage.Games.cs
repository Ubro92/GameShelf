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
