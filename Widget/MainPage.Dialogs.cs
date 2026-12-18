using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.System;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Automation.Peers;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Controls.Primitives;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace GameShelf.Widget
{
    /// <summary>
    /// Le finestre di dialogo (nome, conferme, colore, chiave SteamGridDB, copertina) si aprono nel menu laterale, con lo stesso stile delle altre pagine.
    /// Chi le chiede continua a costruire un ContentDialog e ad aspettare il risultato: ShowModal lo mostra qui invece che in una finestra a parte.
    /// </summary>
    public sealed partial class MainPage
    {
        TaskCompletionSource<ContentDialogResult> dlgTcs;
        ContentDialog dlgCur;
        Button dlgPrimary;

        bool DlgNoDim => dlgCur != null && (dlgCur.Tag as string) == "nodim"; // il widget resta visibile dietro (anteprima dello sfondo)

        Task<ContentDialogResult> ShowAsPanel(ContentDialog d, Action opened)
        {
            if (dlgTcs != null) DlgDone(ContentDialogResult.None);
            dlgCur = d;
            dlgTcs = new TaskCompletionSource<ContentDialogResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            var task = dlgTcs.Task;
            d.RegisterPropertyChangedCallback(ContentDialog.IsPrimaryButtonEnabledProperty, (o, p) =>
            {
                if (dlgCur == d && dlgPrimary != null) dlgPrimary.IsEnabled = d.IsPrimaryButtonEnabled;
            });
            if (!drawerOpen) OpenDrawer();
            pageStack.Clear(); pageStack.Add("dlg");
            navIndex.Clear(); navScroll.Clear();
            RenderDrawerPage(-1);
            if (opened != null) { var _ = Dispatcher.RunAsync(Windows.UI.Core.CoreDispatcherPriority.Low, () => { try { opened(); } catch (Exception ex) { Log("finestra: " + ex.Message); } }); }
            return task;
        }

        /// <summary>Chiude la pagina e dà il risultato a chi aspettava.</summary>
        void DlgDone(ContentDialogResult r)
        {
            var t = dlgTcs;
            dlgTcs = null; dlgCur = null; dlgPrimary = null; dlgContext = null;
            t?.TrySetResult(r);
            if (drawerOpen && pageStack[pageStack.Count - 1] == "dlg") CloseDrawer();
        }

        /// <summary>Il menu si chiude senza scegliere (X, B, tocco fuori): come «Annulla».</summary>
        void DlgAbandon()
        {
            var t = dlgTcs;
            dlgTcs = null; dlgCur = null; dlgPrimary = null; dlgContext = null;
            t?.TrySetResult(ContentDialogResult.None);
        }

        void BuildDlgPage()
        {
            editLines.Clear();
            var d = dlgCur;
            if (d == null) return;
            if (d.Content is FrameworkElement fe)
            {
                fe.Width = double.NaN; fe.MinWidth = 0;
                fe.HorizontalAlignment = HorizontalAlignment.Stretch;
                fe.Margin = new Thickness(10, 8, 10, 8);
                DrawerList.Children.Add(fe);
                DlgCollect(fe);
            }
            else if (d.Content != null)
                DrawerList.Children.Add(new TextBlock { Text = d.Content.ToString(), TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(10, 12, 10, 8) });

            dlgPrimary = null;
            if (!string.IsNullOrEmpty(d.CloseButtonText)) FooterButton(d.CloseButtonText, () => DlgDone(ContentDialogResult.None));
            if (!string.IsNullOrEmpty(d.SecondaryButtonText)) FooterButton(d.SecondaryButtonText, () => DlgDone(ContentDialogResult.Secondary));
            if (!string.IsNullOrEmpty(d.PrimaryButtonText)) dlgPrimary = FooterButton(d.PrimaryButtonText, () => DlgDone(ContentDialogResult.Primary), d.IsPrimaryButtonEnabled);
            var foot = DrawerButtons.Children.OfType<Control>().ToList();
            if (foot.Count > 0) editLines.Add(foot);
        }

        /// <summary>Elenco dei controlli da raggiungere con le frecce: uno per riga, o più se sono affiancati.</summary>
        void DlgCollect(UIElement e)
        {
            if (e is ButtonBase bb && bb.Content is string label)
                bb.Content = new TextBlock { Text = label, FontSize = 14, TextWrapping = TextWrapping.NoWrap }; // il testo semplice nei pulsanti del menu non si vedeva
            if (e is TextBox || e is PasswordBox || e is GridView || e is Slider || e is ButtonBase)
            {
                var c = (Control)e;
                DlgPaintable(c);
                editLines.Add(new List<Control> { c });
                return;
            }
            if (e is StackPanel sp && sp.Orientation == Orientation.Horizontal)
            {
                var line = sp.Children.OfType<ButtonBase>().Cast<Control>().ToList();
                foreach (var bb2 in sp.Children.OfType<ButtonBase>().Where(x => x.Content is string))
                    bb2.Content = new TextBlock { Text = (string)bb2.Content, FontSize = 14, TextWrapping = TextWrapping.NoWrap };
                foreach (var c in line) DlgPaintable(c);
                if (line.Count > 0) editLines.Add(line);
                return;
            }
            if (e is Panel p) foreach (var c in p.Children) DlgCollect(c);
        }

        void DlgPaintable(Control c)
        {
            var brush = c.BorderBrush; var thick = c.BorderThickness;
            navPaint[c] = on =>
            {
                if (c is Slider sl) { if (on) sl.Foreground = Accent(); else sl.ClearValue(Control.ForegroundProperty); return; }
                if (on) { c.BorderBrush = Accent(); c.BorderThickness = new Thickness(2); }
                else { c.BorderBrush = brush; c.BorderThickness = thick; }
            };
            c.GotFocus += (s, e) => NavFocused(c);
            if (c is TextBox tb)
                tb.KeyDown += (s, e) =>
                {
                    if (e.Key == VirtualKey.Enter && !tb.AcceptsReturn && dlgPrimary != null && dlgPrimary.IsEnabled) { e.Handled = true; InvokeButton(dlgPrimary); }
                };
        }

        /// <summary>Tasti nella pagina della finestra: frecce tra i controlli (e dentro l'elenco delle copertine), A attiva.</summary>
        bool DlgKey(VirtualKey key, FocusNavigationDirection? dir, Control cur)
        {
            if (dir != null)
            {
                var d = dir.Value;
                if (cur is GridView gv && gv.Items.Count > 0)
                {
                    int cols = DlgGridCols(gv), i = gv.SelectedIndex, n = i;
                    if (i < 0) n = 0;
                    else if (d == FocusNavigationDirection.Left) n = i - 1;
                    else if (d == FocusNavigationDirection.Right) n = i + 1;
                    else if (d == FocusNavigationDirection.Down) n = i + cols;
                    else n = i - cols;
                    if (n >= 0 && n < gv.Items.Count)
                    {
                        gv.SelectedIndex = n; gv.ScrollIntoView(gv.Items[n]);
                        try { (gv.ContainerFromIndex(n) as FrameworkElement)?.StartBringIntoView(); } catch { } // scorre il menu fino alla copertina
                        return true;
                    }
                    if (d == FocusNavigationDirection.Up || d == FocusNavigationDirection.Down) EditMove(d);
                    return true;
                }
                if (cur is Slider sl && (d == FocusNavigationDirection.Left || d == FocusNavigationDirection.Right))
                {
                    sl.Value = Math.Max(sl.Minimum, Math.Min(sl.Maximum, sl.Value + (d == FocusNavigationDirection.Right ? 1 : -1) * Math.Max(1, sl.StepFrequency)));
                    return true;
                }
                EditMove(d);
                return true;
            }
            if (key == VirtualKey.GamepadX && cur?.Tag is CoverChoice && dlgContext != null) { dlgContext(); return true; }
            if (key == VirtualKey.GamepadA || key == VirtualKey.Enter || key == VirtualKey.Space)
            {
                if (cur is TextBox tb)
                {
                    if (key == VirtualKey.GamepadA)
                    {
                        tb.Focus(FocusState.Programmatic);
                        try { Windows.UI.ViewManagement.InputPane.GetForCurrentView().TryShow(); } catch { }
                    }
                    else if (dlgPrimary != null && dlgPrimary.IsEnabled) InvokeButton(dlgPrimary);
                    else EditMove(FocusNavigationDirection.Down);
                }
                else if (cur is GridView gv)
                {
                    if (gv.SelectedIndex < 0 && gv.Items.Count > 0) gv.SelectedIndex = 0;
                    else InvokeButton(dlgPrimary);
                }
                else if (cur is HyperlinkButton h) { try { new HyperlinkButtonAutomationPeer(h).Invoke(); } catch { } }
                else InvokeButton(cur as Button);
                return true;
            }
            return false;
        }

        static int DlgGridCols(GridView gv)
        {
            double cw = (gv.ContainerFromIndex(0) as FrameworkElement)?.ActualWidth ?? 110;
            return Math.Max(1, (int)Math.Floor(Math.Max(1, gv.ActualWidth - 8) / Math.Max(40, cw)));
        }
    }
}
