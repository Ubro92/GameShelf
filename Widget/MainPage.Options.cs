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
        void MainMenu_Opening(object s, object e)
        {
            FmtVertical.IsChecked = user.Format == "vertical";
            FmtHorizontal.IsChecked = user.Format == "horizontal";
            FmtSquare.IsChecked = user.Format == "square";
            MenuSteam.IsChecked = On("steam");
            MenuEpic.IsChecked = On("epic");
            MenuGog.IsChecked = On("gog");
            MenuUbisoft.IsChecked = On("ubisoft");
            MenuEa.IsChecked = On("ea");
            MenuXbox.IsChecked = On("xbox");
            HiddenIcon.Glyph = user.ShowHidden ? "\uE73A" : "\uE739"; // casella spuntata / vuota
            NamesIcon.Glyph = user.HideNames ? "\uE73A" : "\uE739";
            AlwaysIcon.Glyph = user.AlwaysAnimate ? "\uE73A" : "\uE739";
            CornerTl.IsChecked = user.BadgeCorner == "tl";
            CornerTr.IsChecked = user.BadgeCorner == "tr";
            CornerBl.IsChecked = user.BadgeCorner == "bl";
            CornerBr.IsChecked = user.BadgeCorner == "br";
            CornerNone.IsChecked = user.BadgeCorner == "none";
            foreach (var i in EffectsMenu.Items.OfType<ToggleMenuFlyoutItem>()) i.IsChecked = (string)i.Tag == user.EffectAll;
            LangIt.IsChecked = Loc.Lang == "it";
            LangEn.IsChecked = Loc.Lang == "en";
        }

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
            AlwaysIcon.Glyph = user.AlwaysAnimate ? "\uE73A" : "\uE739";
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
            string Tr(object key, string current)
            {
                if (!menuText.TryGetValue(key, out var it)) menuText[key] = it = current;
                return Loc.T(it);
            }
            void Walk(IEnumerable<MenuFlyoutItemBase> list)
            {
                foreach (var i in list)
                {
                    if (i is MenuFlyoutSubItem sub) { sub.Text = Tr(sub, sub.Text); Walk(sub.Items); }
                    else if (i is MenuFlyoutItem mi && mi != MenuVersion && mi != DiagToggle) mi.Text = Tr(mi, mi.Text);
                }
            }
            Walk(MainMenu.Items);
            UpdateDiagToggle();
            BuildSizeFlyout();
            SyncSlider();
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
                Content = new TextBlock { Text = Loc.T("Chiude la Game Bar e la riapre: serve se dopo un cambio di scala di Windows la finestra del widget resta di misura sbagliata. Si chiudono anche gli altri widget aperti; GameShelf va riaperto dalla Game Bar."), TextWrapping = TextWrapping.Wrap, MaxWidth = 420 },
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
