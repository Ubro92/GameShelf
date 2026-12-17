using System;
using System.Collections.Generic;
using System.Linq;
using Windows.System;
using Windows.UI;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;
using Windows.UI.Xaml.Input;
using Windows.UI.Xaml.Media;

namespace GameShelf.Widget
{
    /// <summary>Scorciatoie personalizzabili: ogni azione può avere un tasto della tastiera, uno del controller e uno del mouse.</summary>
    public sealed partial class MainPage
    {
        sealed class ActionDef
        {
            public string Id, Name, Sub, KbDef, PadDef;
            public bool Section;
        }

        static ActionDef Sec(string name) => new ActionDef { Name = name, Section = true };
        static ActionDef Act(string id, string name, string sub = null, string kb = null, string pad = null) =>
            new ActionDef { Id = id, Name = name, Sub = sub, KbDef = kb, PadDef = pad };

        static readonly ActionDef[] ShortcutActions =
        {
            Sec("Principali"),
            Act("launch", "Lancia il gioco", null, "Enter", "GamepadA"),
            Act("gamemenu", "Menu del gioco", null, "Application", "GamepadX"),
            Act("mainmenu", "Menu principale", null, null, "GamepadY"),
            Act("back", "Indietro o chiudi", "nel menu torna indietro", "Escape", "GamepadB"),
            Sec("Categorie"),
            Act("catprev", "Categoria precedente", null, null, "GamepadLeftTrigger"),
            Act("catnext", "Categoria successiva", null, null, "GamepadRightTrigger"),
            Sec("Altre azioni"),
            Act("nextfx", "Effetto successivo", "del gioco selezionato"),
            Act("pgup", "Pagina su"), Act("pgdn", "Pagina giù"),
            Act("first", "Primo gioco"), Act("last", "Ultimo gioco"),
            Act("zoomin", "Ingrandisci icone"), Act("zoomout", "Riduci icone"),
            Act("refresh", "Aggiorna libreria"),
            Act("hide", "Nascondi o mostra gioco"),
            Act("always", "Animazioni sempre attive", "accende e spegne"),
            Act("format", "Formato copertine successivo"),
            Act("size", "Apri Icone e griglia"),
            Act("diag", "Apri Diagnostica")
        };

        static readonly (string Type, string Name)[] ShortcutTypes = { ("pad", "Controller"), ("kb", "Tastiera"), ("ms", "Mouse") };

        static readonly Dictionary<VirtualKey, string> PadNames = new Dictionary<VirtualKey, string>
        {
            { VirtualKey.GamepadA, "A" }, { VirtualKey.GamepadB, "B" }, { VirtualKey.GamepadX, "X" }, { VirtualKey.GamepadY, "Y" },
            { VirtualKey.GamepadLeftShoulder, "LB" }, { VirtualKey.GamepadRightShoulder, "RB" },
            { VirtualKey.GamepadLeftTrigger, "LT" }, { VirtualKey.GamepadRightTrigger, "RT" },
            { VirtualKey.GamepadMenu, "Menu" },
            { VirtualKey.GamepadView, "Select" },
            { VirtualKey.GamepadDPadUp, "Croce su" }, { VirtualKey.GamepadDPadDown, "Croce giù" },
            { VirtualKey.GamepadDPadLeft, "Croce sinistra" }, { VirtualKey.GamepadDPadRight, "Croce destra" },
            { VirtualKey.GamepadLeftThumbstickUp, "Stick sx su" }, { VirtualKey.GamepadLeftThumbstickDown, "Stick sx giù" },
            { VirtualKey.GamepadLeftThumbstickLeft, "Stick sx sinistra" }, { VirtualKey.GamepadLeftThumbstickRight, "Stick sx destra" },
            { VirtualKey.GamepadRightThumbstickUp, "Stick dx su" }, { VirtualKey.GamepadRightThumbstickDown, "Stick dx giù" },
            { VirtualKey.GamepadRightThumbstickLeft, "Stick dx sinistra" }, { VirtualKey.GamepadRightThumbstickRight, "Stick dx destra" },
            { VirtualKey.GamepadLeftThumbstickButton, "L3" }, { VirtualKey.GamepadRightThumbstickButton, "R3" }
        };

        // ------------------------------------------------------------- tabella dei tasti (in user.json: "tipo:azione" -> codice, "" = tolto)
        string ShortcutGet(string type, string id)
        {
            if (user.Shortcuts.TryGetValue(type + ":" + id, out var v)) return v.Length == 0 ? null : v;
            var d = ShortcutActions.FirstOrDefault(a => a.Id == id);
            return d == null ? null : type == "kb" ? d.KbDef : type == "pad" ? d.PadDef : null;
        }

        string ActionFor(string type, string code)
        {
            foreach (var a in ShortcutActions)
                if (!a.Section && ShortcutGet(type, a.Id) == code) return a.Id;
            return null;
        }

        /// <summary>Assegna il tasto all'azione e lo toglie a quella che lo aveva. Restituisce il nome dell'azione che lo ha perso.</summary>
        string ShortcutSet(string type, string id, string code)
        {
            string lost = null;
            foreach (var a in ShortcutActions)
            {
                if (a.Section || a.Id == id) continue;
                if (ShortcutGet(type, a.Id) == code) { user.Shortcuts[type + ":" + a.Id] = ""; lost = a.Name; }
            }
            user.Shortcuts[type + ":" + id] = code ?? "";
            return lost;
        }

        void ShortcutResetTab(string type)
        {
            foreach (var k in user.Shortcuts.Keys.Where(k => k.StartsWith(type + ":")).ToList()) user.Shortcuts.Remove(k);
        }

        // ------------------------------------------------------------- nomi leggibili
        string ShortcutName(string type, string code)
        {
            if (string.IsNullOrEmpty(code)) return null;
            if (type == "ms")
            {
                switch (code)
                {
                    case "Middle": return Loc.T("Centrale");
                    case "Back": return Loc.T("Indietro");
                    case "Forward": return Loc.T("Avanti");
                    case "WheelUp": return Loc.T("Rotella su");
                    case "WheelDown": return Loc.T("Rotella giù");
                    case "WheelLeft": return Loc.T("Rotella a sinistra");
                    case "WheelRight": return Loc.T("Rotella a destra");
                }
                return code;
            }
            if (!Enum.TryParse<VirtualKey>(code, out var k)) return code;
            if (type == "pad") return PadNames.TryGetValue(k, out var p) ? Loc.T(p) : code;
            switch (k)
            {
                case VirtualKey.Enter: return Loc.T("Invio");
                case VirtualKey.Escape: return "Esc";
                case VirtualKey.Application: return Loc.T("Menu contesto");
                case VirtualKey.Space: return Loc.T("Spazio");
                case VirtualKey.Back: return "Backspace";
                case VirtualKey.Delete: return Loc.T("Canc");
                case VirtualKey.PageUp: return Loc.T("Pag. su");
                case VirtualKey.PageDown: return Loc.T("Pag. giù");
                case VirtualKey.Insert: return "Ins";
                case VirtualKey.End: return Loc.T("Fine");
                case VirtualKey.Up: return Loc.T("Freccia su");
                case VirtualKey.Down: return Loc.T("Freccia giù");
                case VirtualKey.Left: return Loc.T("Freccia sinistra");
                case VirtualKey.Right: return Loc.T("Freccia destra");
            }
            if (code.StartsWith("Number") && code.Length == 7 && char.IsDigit(code[6])) return code.Substring(6);
            if (code.StartsWith("NumberPad") && code.Length == 10) return Loc.F("Tast. num. {0}", code.Substring(9));
            return code;
        }

        static bool IsModifierKey(VirtualKey k)
        {
            switch (k)
            {
                case VirtualKey.Shift: case VirtualKey.LeftShift: case VirtualKey.RightShift:
                case VirtualKey.Control: case VirtualKey.LeftControl: case VirtualKey.RightControl:
                case VirtualKey.Menu: case VirtualKey.LeftMenu: case VirtualKey.RightMenu:
                case VirtualKey.LeftWindows: case VirtualKey.RightWindows:
                    return true;
            }
            return false;
        }

        // ------------------------------------------------------------- esecuzione delle azioni
        string lastActId; DateTime lastActAt = DateTime.MinValue;

        /// <summary>true se è un ripetersi ravvicinato dello stesso tasto (tasto tenuto premuto, doppio evento): le azioni a scatto non devono ripartire.</summary>
        bool ActionRepeat(string id)
        {
            if (id == "pgup" || id == "pgdn" || id == "zoomin" || id == "zoomout") return false; // queste si possono tenere premute
            var now = DateTime.UtcNow;
            bool rep = id == lastActId && (now - lastActAt).TotalMilliseconds < 250;
            lastActId = id; lastActAt = now;
            return rep;
        }
        /// <summary>true se l'azione è stata eseguita.</summary>
        bool DoShortcut(string id)
        {
            switch (id)
            {
                case "launch":
                    if (sel < 0 || sel >= items.Count) return false;
                    _ = LaunchAsync(items[sel]); return true;
                case "gamemenu":
                    OpenGameMenu(); return sel >= 0;
                case "mainmenu":
                    if (!DrawerKeyRepeat()) OpenDrawer();
                    return true;
                case "back":
                    // B / Esc chiudono la Game Bar come negli altri widget (qui la Game Bar non li riceve da sola)
                    if ((DateTime.UtcNow - lastDrawerKey).TotalMilliseconds < 600) return true; // dopo la chiusura del menu un B doppio non deve chiudere la Game Bar
                    if (DateTime.UtcNow - lastClose > TimeSpan.FromSeconds(1))
                    {
                        lastClose = DateTime.UtcNow;
                        _ = HelperBridge.SendAsync(new { cmd = "closebar" });
                    }
                    return true; // B ed Esc arrivano quasi insieme: ne basta uno
                case "catprev": case "catnext": return StepCategory(id == "catnext" ? 1 : -1);
                case "nextfx": return NextEffect();
                case "pgup": case "pgdn": return PageMove(id == "pgdn" ? 1 : -1);
                case "first": if (items.Count == 0) return false; Select(0); return true;
                case "last": if (items.Count == 0) return false; Select(items.Count - 1); return true;
                case "zoomin": Zoom(0.1); return true;
                case "zoomout": Zoom(-0.1); return true;
                case "refresh": Refresh_Click(null, null); return true;
                case "hide": return ToggleHideSelected();
                case "always": Always_Click(null, null); return true;
                case "format":
                {
                    int i = Array.FindIndex(FormatList, f => f.Tag == user.Format);
                    Format_Click(TagItem(FormatList[(i + 1) % FormatList.Length].Tag), null);
                    return true;
                }
                case "size": OpenDrawer(); DrawerGo("grid", 0); return true;
                case "diag": OpenDrawer(); DrawerGo("diag", 0); return true;
            }
            return false;
        }

        // Predefinito, Nessuno e poi tutti gli effetti dell'elenco (calcolato al momento: i campi statici di file diversi non hanno un ordine garantito)
        static string[] FxCycle => new[] { "", "none" }.Concat(EffectList.Skip(1).Select(f => f.Tag)).ToArray();

        bool NextEffect()
        {
            if (sel < 0 || sel >= items.Count) return false;
            var g = items[sel].G;
            string cur = user.Effects.TryGetValue(g.Id, out var c) ? c : "";
            int i = Array.IndexOf(FxCycle, cur);
            string next = FxCycle[(i + 1) % FxCycle.Length];
            SetEffect(g, next);
            Status.Text = Loc.F("Effetto: {0}", next.Length == 0 ? Loc.T("Predefinito") : LabelOf(EffectList, next));
            return true;
        }

        bool PageMove(int dir)
        {
            if (items.Count == 0) return false;
            if (sel < 0) { Select(0); return true; }
            int cols = Columns();
            int rows = Math.Max(1, (int)(Shelf.ActualHeight / (ViewState.TileH + 10)));
            Select(sel + dir * rows * cols);
            return true;
        }

        bool ToggleHideSelected()
        {
            if (sel < 0 || sel >= items.Count) return false;
            HideToggleAsync(items[sel].G);
            return true;
        }

        async void HideToggleAsync(Game g)
        {
            if (!user.Hidden.Remove(g.Id)) user.Hidden.Add(g.Id);
            await SaveUser();
            Rebuild();
        }

        // ------------------------------------------------------------- mouse
        DateTime lastWheel = DateTime.MinValue;

        static bool CtrlDown() =>
            (Windows.UI.Core.CoreWindow.GetForCurrentThread().GetKeyState(VirtualKey.Control) & Windows.UI.Core.CoreVirtualKeyStates.Down) == Windows.UI.Core.CoreVirtualKeyStates.Down;

        void Page_MousePressed(object s, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerDeviceType != Windows.Devices.Input.PointerDeviceType.Mouse) return;
            string code = null;
            switch (e.GetCurrentPoint(this).Properties.PointerUpdateKind)
            {
                case Windows.UI.Input.PointerUpdateKind.MiddleButtonPressed: code = "Middle"; break;
                case Windows.UI.Input.PointerUpdateKind.XButton1Pressed: code = "Back"; break;
                case Windows.UI.Input.PointerUpdateKind.XButton2Pressed: code = "Forward"; break;
            }
            if (code == null) return;
            if (capType == "ms") { CaptureMouse(code); e.Handled = true; return; }
            MouseShortcut(code);
        }

        void Page_MouseWheel(object s, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerDeviceType != Windows.Devices.Input.PointerDeviceType.Mouse) return;
            var p = e.GetCurrentPoint(this).Properties;
            if (p.MouseWheelDelta == 0) return;
            string code = p.IsHorizontalMouseWheel
                ? (p.MouseWheelDelta > 0 ? "WheelRight" : "WheelLeft")
                : (p.MouseWheelDelta > 0 ? "WheelUp" : "WheelDown");
            if (capType == "ms")
            {
                if (DateTime.UtcNow < capArmed) return;
                CaptureMouse(code); e.Handled = true; return;
            }
            if (drawerOpen || modal > 0 || CtrlDown()) return; // Ctrl + rotellina resta lo zoom
            var now = DateTime.UtcNow;
            if ((now - lastWheel).TotalMilliseconds < 150) return; // una tacca alla volta
            lastWheel = now;
            MouseShortcut(code);
        }

        // Con la rotellina assegnata la libreria non scorre più (l'evento si ferma sul riquadro del gioco)
        void Container_Wheel(object s, PointerRoutedEventArgs e)
        {
            if (e.Pointer.PointerDeviceType != Windows.Devices.Input.PointerDeviceType.Mouse || CtrlDown()) return;
            var p = e.GetCurrentPoint(this).Properties;
            if (p.MouseWheelDelta == 0 || p.IsHorizontalMouseWheel) return;
            if (ActionFor("ms", p.MouseWheelDelta > 0 ? "WheelUp" : "WheelDown") != null) e.Handled = true;
        }

        void MouseShortcut(string code)
        {
            if (DateTime.UtcNow - lastCapture < TimeSpan.FromMilliseconds(450)) return;
            string id = ActionFor("ms", code);
            if (id == null) return;
            if (gmOpen)
            {
                if (DrawerKeyRepeat()) return;
                if (id == "back" && gmSub != null) CloseGameSub(); else if (id == "back" || id == "mainmenu") CloseGameMenu();
                return;
            }
            if (drawerOpen)
            {
                if (DrawerKeyRepeat()) return;
                if (id == "back") DrawerGoBack(); else if (id == "mainmenu") TryCloseDrawer();
                return;
            }
            if (modal > 0) return;
            int h = HoverIndex();
            if (h >= 0 && h != sel) Select(h); // col mouse l'azione vale per il gioco sotto il puntatore
            DoShortcut(id);
        }

        int HoverIndex()
        {
            for (int i = 0; i < items.Count; i++)
                if (Shelf.ContainerFromIndex(i) is GridViewItem c && c.Tag is TileState ts && ts.Hover) return i;
            return -1;
        }

        // ------------------------------------------------------------- cattura del tasto
        string capType, capId;
        DateTime capArmed = DateTime.MinValue, lastCapture = DateTime.MinValue;
        DispatcherTimer capTimer;
        string scTab = "pad";
        string scMsg;
        TextBlock scMsgBlock;
        readonly Dictionary<Button, string> slotRows = new Dictionary<Button, string>();

        void StartCapture(string type, string id)
        {
            capType = type; capId = id;
            capArmed = DateTime.UtcNow.AddMilliseconds(300); // il tasto che ha aperto la casella non deve essere assegnato
            capTimer?.Stop();
            capTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6) };
            capTimer.Tick += (s, e) => CancelCapture(true, Loc.T("Tempo scaduto, nessun tasto assegnato"));
            capTimer.Start();
            scMsg = null;
            RenderDrawerPage(-2);
        }

        void CancelCapture(bool render, string msg)
        {
            if (capType == null) return;
            capType = capId = null;
            capTimer?.Stop();
            if (render && drawerOpen && pageStack[pageStack.Count - 1] == "controls") { scMsg = msg; RenderDrawerPage(-2); }
        }

        void SetScMsg(string t)
        {
            scMsg = t;
            if (scMsgBlock != null) scMsgBlock.Text = t ?? "";
        }

        /// <summary>Con una casella in attesa ogni tasto viene assorbito qui. Restituisce sempre true.</summary>
        bool CaptureKey(VirtualKey key)
        {
            if (DateTime.UtcNow < capArmed) return true;
            if (capType == "ms") { if (key == VirtualKey.Escape) CancelCapture(true, null); return true; }
            bool pad = IsPadKey(key);
            if ((capType == "pad") != pad) return true; // altro tipo di tasto (anche l'Esc che accompagna il B del controller)
            if (pad ? !PadNames.ContainsKey(key) : IsModifierKey(key))
            {
                if (pad) SetScMsg(Loc.T("Questo tasto non si può assegnare"));
                return true;
            }
            CommitCapture(key.ToString());
            return true;
        }

        void CaptureMouse(string code)
        {
            if (DateTime.UtcNow < capArmed) return;
            CommitCapture(code);
        }

        async void CommitCapture(string code)
        {
            string type = capType, id = capId;
            capType = capId = null;
            capTimer?.Stop();
            lastCapture = DateTime.UtcNow;
            string lost = ShortcutSet(type, id, code);
            scMsg = lost == null ? null : Loc.F("«{0}» tolto da «{1}»", ShortcutName(type, code), Loc.T(lost));
            if (drawerOpen && pageStack[pageStack.Count - 1] == "controls") RenderDrawerPage(-2);
            await SaveUser();
        }

        async void ClearSlot(string id)
        {
            user.Shortcuts[scTab + ":" + id] = "";
            scMsg = null;
            RenderDrawerPage(-2);
            await SaveUser();
        }

        bool ClearSelectedSlot()
        {
            if (pageStack[pageStack.Count - 1] != "controls" || navIdx < 0 || navIdx >= navList.Count) return false;
            if (!(navList[navIdx] is Button b) || !slotRows.TryGetValue(b, out var id)) return false;
            ClearSlot(id);
            return true;
        }

        // ------------------------------------------------------------- la pagina nel menu
        void BuildShortcutsPage()
        {
            slotRows.Clear();
            // prima voce: il selettore salta il pulsante menu; sotto, le scorciatoie personalizzabili
            DrawerList.Children.Add(MakeRow(DTog(Loc.T("Escludi il menu dalla navigazione"), "\uE765", () => user.SelSkipMenu, () => { user.SelSkipMenu = !user.SelSkipMenu; ApplyMenuSkip(); _ = SaveUser(); })
                .WithSub(Loc.T("Il pulsante ≡ si usa solo con mouse o tocco.")), drawerRows.Count));
            DrawerList.Children.Add(MakeSection(Loc.T("Scorciatoie")));
            var tabs = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Margin = new Thickness(4, 6, 4, 4) };
            double w = Math.Max(80, Math.Min(Drawer.Width, 400) / 3 - 14);
            foreach (var (type, name) in ShortcutTypes)
            {
                var t = type;
                bool active = scTab == t;
                var subtle = new SolidColorBrush(Color.FromArgb(0x33, 0x80, 0x80, 0x80));
                var none = new SolidColorBrush(Colors.Transparent);
                var b = new Button
                {
                    Content = Loc.T(name), FontSize = 14, MinHeight = 40, Width = w, Padding = new Thickness(4, 4, 4, 4),
                    HorizontalContentAlignment = HorizontalAlignment.Center,
                    FontWeight = active ? Windows.UI.Text.FontWeights.SemiBold : Windows.UI.Text.FontWeights.Normal,
                    Background = active ? subtle : none, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6),
                    BorderBrush = new SolidColorBrush(Color.FromArgb(0x55, 0x80, 0x80, 0x80))
                };
                SoftFocus(b);
                b.Resources["ButtonBackgroundPointerOver"] = new SolidColorBrush(Color.FromArgb(0x44, 0x80, 0x80, 0x80));
                b.Resources["ButtonBackgroundPressed"] = new SolidColorBrush(Color.FromArgb(0x66, 0x80, 0x80, 0x80));
                int idx = drawerRows.Count;
                navPaint[b] = on =>
                {
                    if (on) { b.Background = Accent(); b.Foreground = new SolidColorBrush(Colors.White); }
                    else { b.Background = active ? subtle : none; b.ClearValue(Control.ForegroundProperty); }
                };
                b.GotFocus += (s, e) => NavFocused(b);
                b.Click += (s, e) => { CancelCapture(false, null); scTab = t; scMsg = null; RenderDrawerPage(idx); };
                tabs.Children.Add(b);
                drawerRows.Add(b);
            }
            DrawerList.Children.Add(tabs);

            string note = scTab == "kb" ? Loc.T("Tocca una casella e premi il tasto da usare. Le frecce, se le assegni, non muovono più la selezione nella libreria (nel menu funzionano sempre).")
                : scTab == "pad" ? Loc.T("Tocca una casella e premi il pulsante del controller. Croce e stick, se li assegni, non muovono più la selezione nella libreria (nel menu funzionano sempre). Il tasto Xbox resta alla Game Bar; Select può essere intercettato: provalo.")
                : Loc.T("Tocca una casella e premi un pulsante del mouse o muovi la rotellina. Clic sinistro e destro sono fissi (avviano il gioco e aprono il suo menu). Con la rotellina assegnata, la libreria non scorre più.");
            DrawerList.Children.Add(new TextBlock { Text = note, TextWrapping = TextWrapping.Wrap, FontSize = 13, Opacity = 0.75, Margin = new Thickness(10, 4, 10, 2) });
            DrawerList.Children.Add(new TextBlock { Text = Loc.T("Con una casella selezionata, X o Canc la svuotano (anche il clic destro)."), TextWrapping = TextWrapping.Wrap, FontSize = 13, Opacity = 0.75, Margin = new Thickness(10, 0, 10, 4) });
            scMsgBlock = new TextBlock { Text = scMsg ?? "", TextWrapping = TextWrapping.Wrap, FontSize = 13, FontWeight = Windows.UI.Text.FontWeights.SemiBold, Margin = new Thickness(10, 0, 10, 4) };
            DrawerList.Children.Add(scMsgBlock);

            foreach (var a in ShortcutActions)
            {
                if (a.Section) { DrawerList.Children.Add(MakeSection(Loc.T(a.Name))); continue; }
                string id = a.Id, type = scTab;
                var it = new DItem
                {
                    Kind = DK.Slot, Text = Loc.T(a.Name), Sub = a.Sub == null ? null : Loc.T(a.Sub), Page = id,
                    Value = () => capType == type && capId == id ? Loc.T("Premi…") : ShortcutName(type, ShortcutGet(type, id)) ?? Loc.T("Nessuno"),
                    On = () => ShortcutGet(type, id) != null,
                    Do = () => StartCapture(type, id)
                };
                var row = MakeRow(it, drawerRows.Count);
                // Clic destro o tocco prolungato svuotano la casella. Il tasto Menu del controller (e il tasto contesto della tastiera)
                // generano la stessa richiesta al rilascio, ma senza posizione: quelli vanno ignorati, altrimenti il tasto appena assegnato sparisce.
                row.ContextRequested += (s, e) =>
                {
                    e.Handled = true;
                    if ((DateTime.UtcNow - lastCapture).TotalMilliseconds < 1000) return;
                    if (e.TryGetPosition((UIElement)s, out _)) ClearSlot(id);
                };
                slotRows[row] = id;
                DrawerList.Children.Add(row);
            }

            FooterButton(Loc.T("Ripristina scheda"), () =>
            {
                CancelCapture(false, null);
                ShortcutResetTab(scTab);
                scMsg = Loc.T("Ripristinata");
                RenderDrawerPage(-2);
                _ = SaveUser();
            });
        }
    }
}
