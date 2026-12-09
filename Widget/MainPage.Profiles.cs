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
            reframe = true;
            Log("DPI: nuovo profilo " + key + (widgetVisible ? ", widget visibile" : ", widget nascosto"));
            settled = DateTime.UtcNow.AddSeconds(8);
            if (winWSlider != null) { winWSlider.Maximum = StartMaxW(); winHSlider.Maximum = StartMaxH(); } // altro schermo: il limite si ricalcola

            if (!user.Profiles.TryGetValue(key, out var p))
            {
                // Schermo nuovo: parte dall'aspetto attuale e la misura della finestra si memorizza appena si è assestata
                user.Profiles[key] = new Profile { Scale = user.TileScale };
                await Task.Delay(600);
                await ReapplySize(ActualWidth, ActualHeight); // cambia solo il DPI: la cornice della Game Bar va riallineata anche qui
                await Task.Delay(1300);
                await ReapplySize(ActualWidth, ActualHeight);
                if (widgetVisible) reframe = false;
                await Task.Delay(6500);
                ScheduleResize();
                return;
            }

            SetScale(p.Scale);
            var w = MyWidget;
            if (w == null || p.W < 100 || p.H < 100) return;
            // La Game Bar a volte non è ancora pronta, e dopo un cambio di DPI tiene la cornice nei vecchi pixel fisici: tre passate
            await Task.Delay(600);
            await ReapplySize(p.W, p.H);
            await Task.Delay(1300);
            await ReapplySize(p.W, p.H);
            await Task.Delay(2500);
            await ReapplySize(p.W, p.H);
            if (widgetVisible) reframe = false;
        }

        // Se il cambio di DPI è avvenuto a widget nascosto la cornice non si è ridisegnata: lo faccio alla riapertura
        async void ReframeIfNeeded()
        {
            reframe = false;
            await Task.Delay(500);
            if (profileKey == null || !user.Profiles.TryGetValue(profileKey, out var p)) return;
            bool has = p.W >= 100 && p.H >= 100;
            await ReapplySize(has ? p.W : ActualWidth, has ? p.H : ActualHeight);
        }

        // Il cambio di DPI a volte arriva prima che Windows aggiorni la scala: riprovo a leggere il profilo più tardi
        void DpiRecheck()
        {
            CheckProfile();
            foreach (var ms in new[] { 800, 2500 })
            {
                var t = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
                t.Tick += (o, a) => { t.Stop(); CheckProfile(); };
                t.Start();
            }
        }

        /// <summary>
        /// Dopo un cambio di DPI la misura in pixel logici può restare uguale (es. 2340x794 al 100% e 2340x795 al 125%): la Game Bar la
        /// considera già soddisfatta e lascia la cornice nei vecchi pixel fisici, più grande del contenuto. Passare per una misura
        /// diversa (di 48 pixel) la costringe a ridisegnarla. L'esito di ogni richiesta finisce in Diagnostica.
        /// </summary>
        async Task ReapplySize(double w, double h)
        {
            var win = MyWidget;
            if (win == null || w < 100 || h < 100) return;
            try
            {
                double nw = w - 48 >= MinWinW ? w - 48 : w + 48, nh = h - 48 >= MinWinH ? h - 48 : h + 48;
                bool a = await win.TryResizeWindowAsync(new Size(nw, nh));
                await Task.Delay(300);
                bool b = await win.TryResizeWindowAsync(new Size(w, h));
                await Task.Delay(250);
                Log(string.Format("DPI: provvisoria {0}x{1} {2}, finale {3}x{4} {5}, misura {6}x{7}", (int)nw, (int)nh, a, (int)w, (int)h, b, (int)ActualWidth, (int)ActualHeight));
            }
            catch (Exception ex) { Log("DPI: " + ex.Message); }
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
