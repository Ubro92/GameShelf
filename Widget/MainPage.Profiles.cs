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

        void ScheduleResize()
        {
            resizeTimer.Stop();
            resizeTimer.Start();
        }

        async void ResizeTimer_Tick(object sender, object e)
        {
            resizeTimer.Stop();
            if (profileKey != null && DisplayKey() != profileKey) { CheckProfile(); return; } // lo schermo è cambiato: la misura attuale non è del vecchio profilo
            SaveProfile();
            await SaveUser();
        }

        static string DisplayKey()
        {
            try
            {
                // Larghezza e altezza ordinate (gli handheld cambiano orientamento), scala di Windows e diagonale arrotondata
                var d = DisplayInformation.GetForCurrentView();
                var diag = d.DiagonalSizeInInches;
                uint w = d.ScreenWidthInRawPixels, h = d.ScreenHeightInRawPixels;
                return Math.Max(w, h) + "x" + Math.Min(w, h) + "@" + (int)d.ResolutionScale + (diag.HasValue ? "/" + Math.Round(diag.Value) : "");
            }
            catch { return "default"; }
        }

        async void CheckProfile()
        {
            var key = DisplayKey();
            if (key == profileKey) return;
            profileKey = key;
            settled = DateTime.UtcNow.AddSeconds(4);
            if (winWSlider != null) { winWSlider.Maximum = StartMaxW(); winHSlider.Maximum = StartMaxH(); } // altro schermo: il limite si ricalcola

            if (!user.Profiles.TryGetValue(key, out var p))
            {
                // Schermo nuovo: parte dall'aspetto attuale e la misura della finestra si memorizza appena si è assestata
                user.Profiles[key] = new Profile { Scale = user.TileScale };
                await Task.Delay(600);
                await ReapplySize(ActualWidth, ActualHeight); // cambia solo il DPI: la cornice della Game Bar va riallineata anche qui
                await Task.Delay(3900);
                ScheduleResize();
                return;
            }

            SetScale(p.Scale);
            var w = MyWidget;
            if (w == null || p.W < 100 || p.H < 100) return;
            // La Game Bar a volte non è ancora pronta, e dopo un cambio di DPI tiene la cornice nei vecchi pixel fisici: due passate
            await Task.Delay(600);
            await ReapplySize(p.W, p.H);
            await Task.Delay(1300);
            await ReapplySize(p.W, p.H);
        }

        /// <summary>
        /// Dopo un cambio di DPI la misura in pixel logici può restare uguale (es. 2340x794 al 100% e 2340x795 al 125%): la Game Bar la
        /// considera già soddisfatta e lascia la cornice nei vecchi pixel fisici, più grande del contenuto. Uno scarto di 2 pixel la costringe a ridisegnarla.
        /// </summary>
        async Task ReapplySize(double w, double h)
        {
            var win = MyWidget;
            if (win == null || w < 100 || h < 100) return;
            try
            {
                await win.TryResizeWindowAsync(new Size(Math.Max(MinWinW, w - 2), Math.Max(MinWinH, h - 2)));
                await Task.Delay(150);
                await win.TryResizeWindowAsync(new Size(w, h));
            }
            catch { }
        }

        void SaveProfile()
        {
            if (profileKey == null) return;
            if (!user.Profiles.TryGetValue(profileKey, out var p)) user.Profiles[profileKey] = p = new Profile();
            p.Scale = user.TileScale;
            if (DateTime.UtcNow > settled && MyWidget != null && ActualWidth >= 100 && ActualHeight >= 100)
            {
                p.W = Math.Round(ActualWidth);
                p.H = Math.Round(ActualHeight);
            }
        }
    }
}
