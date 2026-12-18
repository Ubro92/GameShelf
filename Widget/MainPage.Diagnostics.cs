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
        void Log(string text)
        {
            if (user != null && user.DiagOff) return;
            eventLog.Add(DateTime.Now.ToString("HH:mm:ss") + " " + text);
            if (eventLog.Count > 40) eventLog.RemoveAt(0);
        }

        // Gli appunti dentro la Game Bar possono rifiutare l'accesso e far chiudere il widget: provo prima con l'helper
        /// <summary>Copia negli appunti. Restituisce null se riuscita, altrimenti il motivo.</summary>
        async Task<string> CopyTextAsync(string text)
        {
            string why;
            try
            {
                var r = await HelperBridge.SendAsync(new { cmd = "setclip", text });
                if (r["error"] == null) { Status.Text = Loc.T("Copiato negli appunti"); return null; }
                why = (string)r["error"];
            }
            catch (Exception ex) { why = ex.Message; }
            try { var pkg = new DataPackage(); pkg.SetText(text); Clipboard.SetContent(pkg); Status.Text = Loc.T("Copiato negli appunti"); return null; }
            catch (Exception ex) { Status.Text = Loc.F("Copia non riuscita: {0}", why); return why ?? ex.Message; }
        }

        string BuildDiagText()
        {
            var names = new[] { ("steam", "Steam"), ("epic", "Epic Games"), ("gog", "GOG"), ("ubisoft", "Ubisoft Connect"), ("ea", "EA app"), ("rockstar", "Rockstar Games"), ("xbox", "Xbox / Store"), ("manual", Loc.T("Aggiunti a mano")) };
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Loc.T("GIOCHI TROVATI PER CLIENT"));
            foreach (var (key, label) in names)
                sb.AppendLine("  " + label + ": " + cache.Count(x => x.Source == key) + (On(key) || key == "manual" ? "" : Loc.T("  (sorgente disattivata)")));
            sb.AppendLine();
            sb.AppendLine(Loc.F("HELPER: {0}", HelperBridge.LastError ?? Loc.T("ok")));
            sb.AppendLine(Loc.T("ICONE CLIENT TROVATE: ") + (ViewState.ClientIcons.Count == 0 ? Loc.T("nessuna") : string.Join(", ", ViewState.ClientIcons)));
            sb.AppendLine();
            sb.AppendLine(Loc.T("DETTAGLI DELLA SCANSIONE"));
            foreach (var l in lastDiag.Count == 0 ? new List<string> { Loc.T("nessuna scansione eseguita") } : lastDiag) sb.AppendLine("  " + l);
            sb.AppendLine();
            sb.AppendLine(Loc.T("COPERTINE (ultime lente o dalla rete)"));
            List<string> ct; lock (Covers.Timings) ct = Covers.Timings.ToList();
            if (ct.Count == 0) sb.AppendLine("  " + Loc.T("nessuna"));
            foreach (var l in ct) sb.AppendLine("  " + l);
            sb.AppendLine();
            sb.AppendLine(Loc.T("PROFILI SCHERMO (in uso: ") + profileKey + ")");
            sb.Append(ProfileLines());
            sb.AppendLine();
            sb.AppendLine(Loc.T("FINESTRA"));
            sb.AppendLine(Loc.F("  misura attuale {0}x{1}, limiti dichiarati {2}x{3} - {4}x{5}", (int)ActualWidth, (int)ActualHeight, MinWinW, MinWinH, MaxWinW, MaxWinH));
            sb.AppendLine(Loc.F("  cursori: larghezza massima {0}, altezza massima {1}", winWSlider != null ? (int)winWSlider.Maximum : 0, winHSlider != null ? (int)winHSlider.Maximum : 0));
            sb.AppendLine("  " + (resizeInfo.Length == 0 ? Loc.T("nessun ridimensionamento richiesto") : resizeInfo));
            try { var d = DisplayInformation.GetForCurrentView(); sb.AppendLine(Loc.F("  schermo {0}x{1}, scala {2}%", d.ScreenWidthInRawPixels, d.ScreenHeightInRawPixels, (int)d.ResolutionScale)); } catch { }
            sb.AppendLine();
            sb.AppendLine(Loc.T("GRIGLIA"));
            sb.AppendLine(Loc.F("  icone {0}% (tessera {1}x{2} px), area {3}x{4} px, padding {5:0.#}/{6:0.#} px, margine tessere {7:0.#}/{8:0.#} px",
                Math.Round(user.TileScale * 1000) / 10.0, (int)ViewState.TileW, (int)ViewState.TileH, (int)Shelf.ActualWidth, (int)Shelf.ActualHeight,
                Shelf.Padding.Left, Shelf.Padding.Top, gridMargin.Left * 2, gridMargin.Top * 2));
            Columns();
            sb.AppendLine("  colonne misurate: " + colsInfo);
            sb.AppendLine(Loc.F("  colonne {0} ({1}; massimo possibile {2}), spazio colonne {3:0.#} px ({4}), spazio righe {5:0.#} px ({6})",
                EffCols(), user.GridColsAuto ? "auto" : "fisse " + user.GridCols, AutoColsFor(user.TileScale),
                lastGx, user.GapCAuto ? "auto" : user.GapCPct + "%", lastGy, user.GapRAuto ? "auto" : user.GapRPct + "%"));
            sb.AppendLine();
            sb.AppendLine(Loc.T("INPUT (premi tasti o muovi il controller: i numeri si aggiornano)"));
            sb.AppendLine(Loc.F("  Tasti ricevuti: {0} (dal controller: {1}), ultimo: {2}", keyEvents, padKeyEvents, lastKey));
            sb.AppendLine(Loc.F("  Colonne: {0}, selezione: {1} su {2}", colsInfo, sel, items.Count));
            sb.AppendLine(Loc.T("  Ultimi eventi:"));
            foreach (var l in eventLog) sb.AppendLine("    " + l);
            sb.AppendLine(Loc.F("  Controller collegati: {0}, finestra attiva: {1}", Gamepad.Gamepads.Count, windowActive));
            var pad = Gamepad.Gamepads.FirstOrDefault();
            if (pad != null)
            {
                var r = pad.GetCurrentReading();
                sb.AppendLine(Loc.F("  Lettura diretta: {0}  stick {1}/{2}", r.Buttons, r.LeftThumbstickX.ToString("0.0"), r.LeftThumbstickY.ToString("0.0")));
            }
            return sb.ToString();
        }

        async Task SaveDiagAsync()
        {
            try
            {
                var name = "GameShelf-diagnostica-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".txt";
                var r = await HelperBridge.SendAsync(new { cmd = "savelog", name, text = BuildDiagText() });
                var path = (string)r["path"];
                lastSaveError = string.IsNullOrEmpty(path) ? ((string)r["error"] ?? Loc.T("Salvataggio non riuscito")) : null;
                Status.Text = lastSaveError != null ? lastSaveError : Loc.F("Salvato: {0}", path);
            }
            catch (Exception ex) { lastSaveError = ex.Message; Status.Text = Loc.F("Salvataggio non riuscito: {0}", ex.Message); }
        }

        string lastSaveError;

        /// <summary>Elenco dei profili schermo salvati: lo usano sia la Diagnostica sia la finestra "Profili schermo".</summary>
        string ProfileLines(string prefix = "  ")
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in user.Profiles) sb.AppendLine(prefix + kv.Key + ": " + Math.Round(kv.Value.Scale * 100) + "%, " + kv.Value.W + "x" + kv.Value.H);
            return sb.ToString();
        }

        /// <summary>Tutti i profili memorizzati; con > è segnato quello dello schermo in uso.</summary>
        string BuildProfilesText()
        {
            var sb = new System.Text.StringBuilder();
            if (user.Profiles.Count == 0) sb.AppendLine(Loc.T("nessun profilo salvato"));
            foreach (var kv in user.Profiles)
                sb.AppendLine((kv.Key == profileKey ? "> " : "  ") + kv.Key + ": " + Math.Round(kv.Value.Scale * 100) + "%, " + kv.Value.W + "x" + kv.Value.H);
            return sb.ToString();
        }

        async void DiagToggle_Click(object s, RoutedEventArgs e)
        {
            user.DiagOff = !user.DiagOff;
            if (user.DiagOff) { eventLog.Clear(); keyEvents = 0; padKeyEvents = 0; lastKey = "-"; }
            await SaveUser();
        }
    }
}
