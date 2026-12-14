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
            Log("DPI: nuovo profilo " + key + (widgetVisible ? ", widget visibile" : ", widget nascosto"));
            settled = DateTime.UtcNow.AddSeconds(4);
            if (winWSlider != null) { winWSlider.Maximum = StartMaxW(); winHSlider.Maximum = StartMaxH(); } // altro schermo: il limite si ricalcola

            offW = offH = 0;
            if (!user.Profiles.TryGetValue(key, out var p))
            {
                // Schermo nuovo: parte dall'aspetto attuale e la misura della finestra si memorizza appena si è assestata
                user.Profiles[key] = new Profile { Scale = user.TileScale };
                await Task.Delay(4500);
                ScheduleResize();
                return;
            }

            SetScale(p.Scale);
            offW = p.OffW; offH = p.OffH;
            var w = MyWidget;
            if (w == null || p.W < 100 || p.H < 100) return;
            for (int i = 0; i < 2; i++) // la Game Bar a volte non è ancora pronta: riprovo una volta
            {
                await Task.Delay(i == 0 ? 600 : 1500);
                try { if (await w.TryResizeWindowAsync(new Size(p.W, p.H))) break; } catch { }
            }
        }

        // ultima misura chiesta alla Game Bar (da noi): è quella voluta, a differenza di quella che la Game Bar può ritoccare da sola
        DateTime lastAsk = DateTime.MinValue;
        double askW, askH;
        bool reasserting;

        void SaveProfile()
        {
            if (profileKey == null) return;
            if (!user.Profiles.TryGetValue(profileKey, out var p)) user.Profiles[profileKey] = p = new Profile();
            p.Scale = user.TileScale;
            if (askW >= 100 && askH >= 100 && (DateTime.UtcNow - lastAsk).TotalSeconds < 8)
            {
                p.W = askW; p.H = askH;                       // appena richiesta da noi (cursori o ripristino): vale quella
                p.OffW = offW; p.OffH = offH; p.OffKnown = offW > 0 || offH > 0;
            }
            else if (DateTime.UtcNow > settled && MyWidget != null && ActualWidth >= 100 && ActualHeight >= 100)
            {
                // ridimensionamento a mano: si salva la misura da richiedere (ottenuta + scarto), così al ritorno non rimpicciolisce
                p.W = Math.Round(ActualWidth + offW);
                p.H = Math.Round(ActualHeight + offH);
                p.OffW = offW; p.OffH = offH; p.OffKnown = offW > 0 || offH > 0;
            }
        }

        /// <summary>
        /// Quando il widget torna visibile la Game Bar può averlo rimesso a una misura sua (es. 490 → 474): se è diversa da quella
        /// memorizzata la richiedo di nuovo. Se resta uno scarto piccolo e fisso, sono i margini della finestra: lo imparo e lo compenso.
        /// </summary>
        async void ReassertSize()
        {
            if (reasserting || profileKey == null) return;
            var w = MyWidget;
            if (w == null) return;
            reasserting = true;
            try
            {
                await Task.Delay(1200); // la Game Bar prima assesta la finestra
                Profile p;
                if (!widgetVisible || !user.Profiles.TryGetValue(profileKey, out p) || p.W < 100 || p.H < 100) return;
                double dW = p.W - offW - Math.Round(ActualWidth), dH = p.H - offH - Math.Round(ActualHeight);
                if (Math.Abs(dW) <= 6 && Math.Abs(dH) <= 6) return;
                askW = p.W; askH = p.H; lastAsk = DateTime.UtcNow;
                try { await w.TryResizeWindowAsync(new Size(p.W, p.H)); } catch { }
                await Task.Delay(700);
                dW = p.W - Math.Round(ActualWidth); dH = p.H - Math.Round(ActualHeight);
                Log("finestra: richiesta " + (int)p.W + "x" + (int)p.H + ", ottenuta " + (int)Math.Round(ActualWidth) + "x" + (int)Math.Round(ActualHeight));
                if (dW >= 0 && dW <= 24 && dH >= 0 && dH <= 24)
                {
                    offW = dW; offH = dH;
                    p.OffW = dW; p.OffH = dH;
                    if (!p.OffKnown && (dW > 2 || dH > 2))
                    {
                        // la misura salvata era quella ottenuta, non quella da chiedere: aggiungo lo scarto
                        p.OffKnown = true;
                        p.W += dW; p.H += dH;
                        askW = p.W; askH = p.H; lastAsk = DateTime.UtcNow;
                        try { await w.TryResizeWindowAsync(new Size(p.W, p.H)); } catch { }
                        Log("finestra: scarto " + (int)dW + "x" + (int)dH + ", richiesta " + (int)p.W + "x" + (int)p.H);
                    }
                    await SaveUser();
                }
            }
            catch { }
            finally { reasserting = false; }
        }
    }
}
