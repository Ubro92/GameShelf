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
        async Task CopyTextAsync(string text)
        {
            try { await HelperBridge.SendAsync(new { cmd = "setclip", text }); Status.Text = Loc.T("Copiato negli appunti"); return; }
            catch { }
            try { var pkg = new DataPackage(); pkg.SetText(text); Clipboard.SetContent(pkg); Status.Text = Loc.T("Copiato negli appunti"); }
            catch (Exception ex) { Status.Text = Loc.F("Copia non riuscita: {0}", ex.Message); }
        }

        string BuildDiagText()
        {
            var names = new[] { ("steam", "Steam"), ("epic", "Epic Games"), ("gog", "GOG"), ("ubisoft", "Ubisoft Connect"), ("ea", "EA app"), ("xbox", "Xbox / Store"), ("manual", Loc.T("Aggiunti a mano")) };
            var sb = new System.Text.StringBuilder();
            sb.AppendLine(Loc.T("GIOCHI TROVATI PER CLIENT"));
            foreach (var (key, label) in names)
                sb.AppendLine("  " + label + ": " + cache.Count(x => x.Source == key) + (On(key) || key == "manual" ? "" : Loc.T("  (sorgente disattivata)")));
            sb.AppendLine();
            sb.AppendLine(Loc.T("ICONE CLIENT TROVATE: ") + (ViewState.ClientIcons.Count == 0 ? Loc.T("nessuna") : string.Join(", ", ViewState.ClientIcons)));
            sb.AppendLine();
            sb.AppendLine(Loc.T("DETTAGLI DELLA SCANSIONE"));
            foreach (var l in lastDiag.Count == 0 ? new List<string> { Loc.T("nessuna scansione eseguita") } : lastDiag) sb.AppendLine("  " + l);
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
                Status.Text = string.IsNullOrEmpty(path) ? Loc.T("Salvataggio non riuscito") : Loc.F("Salvato: {0}", path);
            }
            catch (Exception ex) { Status.Text = Loc.F("Salvataggio non riuscito: {0}", ex.Message); }
        }

        /// <summary>Elenco dei profili schermo salvati: lo usano sia la Diagnostica sia la finestra "Profili schermo".</summary>
        string ProfileLines(string prefix = "  ")
        {
            var sb = new System.Text.StringBuilder();
            foreach (var kv in user.Profiles) sb.AppendLine(prefix + kv.Key + ": " + Math.Round(kv.Value.Scale * 100) + "%, " + kv.Value.W + "x" + kv.Value.H);
            return sb.ToString();
        }

        async void Profiles_Click(object s, RoutedEventArgs e)
        {
            // Tutti i profili memorizzati; con > è segnato quello dello schermo in uso
            var sb = new System.Text.StringBuilder();
            if (user.Profiles.Count == 0) sb.AppendLine(Loc.T("nessun profilo salvato"));
            foreach (var kv in user.Profiles)
                sb.AppendLine((kv.Key == profileKey ? "> " : "  ") + kv.Key + ": " + Math.Round(kv.Value.Scale * 100) + "%, " + kv.Value.W + "x" + kv.Value.H);
            var (panel, _) = ReadOnlyPanel(Loc.T("Per ogni schermo e risoluzione GameShelf ricorda la dimensione delle icone e della finestra (formato: risoluzione@scala/diagonale). Con > è indicato lo schermo in uso."), sb.ToString(), 240);
            await ShowModal(new ContentDialog { Title = Loc.T("Profili schermo"), Content = panel, CloseButtonText = Loc.T("Chiudi") });
        }

        /// <summary>Finestra di sola lettura con una frase di spiegazione sopra e il testo in carattere a spaziatura fissa.</summary>
        static (StackPanel panel, TextBox box) ReadOnlyPanel(string intro, string text, double height)
        {
            // AcceptsReturn va impostato PRIMA del testo: una casella a riga singola taglia il testo alla prima riga
            var box = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.NoWrap, Height = height, Width = 460, FontFamily = new FontFamily("Consolas"), FontSize = 12 };
            box.Text = text;
            ScrollViewer.SetHorizontalScrollBarVisibility(box, ScrollBarVisibility.Auto);
            ScrollViewer.SetVerticalScrollBarVisibility(box, ScrollBarVisibility.Auto);
            var panel = new StackPanel { Spacing = 8 };
            panel.Children.Add(new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.75, Width = 460 });
            panel.Children.Add(box);
            return (panel, box);
        }

        // Con la diagnostica spenta "Apri" è disattivata e la voce accanto diventa "Attiva"
        void UpdateDiagToggle()
        {
            bool off = user != null && user.DiagOff;
            DiagToggle.Text = Loc.T(off ? "Attiva" : "Disattiva");
            DiagOpen.IsEnabled = !off;
        }

        async void DiagToggle_Click(object s, RoutedEventArgs e)
        {
            user.DiagOff = !user.DiagOff;
            if (user.DiagOff) { eventLog.Clear(); keyEvents = 0; padKeyEvents = 0; lastKey = "-"; }
            UpdateDiagToggle();
            await SaveUser();
        }

        async void Diag_Click(object s, RoutedEventArgs e)
        {
            var (panel, box) = ReadOnlyPanel(Loc.T("Mostra cosa ha trovato GameShelf per ogni client e se riceve tastiera e controller. Se manca qualcosa, premi Copia o Salva e invia il testo."), BuildDiagText(), 340);

            var live = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            live.Tick += (s2, e2) =>
            {
                // Il testo si sostituisce solo se è cambiato e la posizione di scorrimento resta dov'è
                var text = BuildDiagText();
                if (text == box.Text) return;
                var sv = FindScroller(box);
                double v = sv?.VerticalOffset ?? 0, h = sv?.HorizontalOffset ?? 0;
                box.Text = text;
                box.UpdateLayout();
                sv?.ChangeView(h, v, null, true);
            };
            live.Start();

            var dialog = new ContentDialog { Title = Loc.T("Diagnostica"), Content = panel, PrimaryButtonText = Loc.T("Copia"), SecondaryButtonText = Loc.T("Salva"), CloseButtonText = Loc.T("Chiudi") };
            var result = await ShowModal(dialog);
            live.Stop();
            if (result == ContentDialogResult.Primary) await CopyTextAsync(BuildDiagText());
            else if (result == ContentDialogResult.Secondary) await SaveDiagAsync();
        }
    }
}
