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

        // ---------------------------------------------------- opzioni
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

        void ApplyLanguage()
        {
            BuildSizeFlyout();
            SyncSlider();
            if (drawerOpen) RenderDrawerPage(); // il menu aperto si ridisegna nella nuova lingua
        }

        async void ShowHidden_Click(object s, RoutedEventArgs e)
        {
            user.ShowHidden = !user.ShowHidden;
            await SaveUser();
            Rebuild();
        }

        // Dopo un cambio di scala di Windows la Game Bar può tenere la cornice vecchia: l'unico rimedio è riavviarla (lo fa l'helper)
        async void RestartBar_Click(object s, RoutedEventArgs e)
        {
            var dialog = new ContentDialog
            {
                Title = Loc.T("Riavvia Game Bar"),
                Content = new TextBlock { Text = Loc.T("Vuoi riavviare la Game Bar?"), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
                PrimaryButtonText = Loc.T("Riavvia"),
                CloseButtonText = Loc.T("Annulla"),
                DefaultButton = ContentDialogButton.Close
            };
            if (await ShowModal(dialog) != ContentDialogResult.Primary) return;
            await SaveUser();
            _ = HelperBridge.SendAsync(new { cmd = "restartbar" });
        }
    }
}
