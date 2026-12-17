using System;
using System.Collections.Generic;
using System.Linq;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace GameShelf.Widget
{
    /// <summary>Griglia della libreria (colonne e spaziatura) e pagine del menu «Aspetto».</summary>
    public sealed partial class MainPage
    {
        const double GridGap = 10;           // spazio minimo tra le tessere e dai bordi
        Thickness gridMargin = new Thickness(5);
        double lastGx = 10, lastGy = 10;     // spaziature applicate l'ultima volta (px)
        double lastPadL = -1, lastPadT = -1;

        double ShelfW => Math.Max(0, Shelf.ActualWidth);

        /// <summary>Spazio tra le colonne (px) per questa dimensione delle icone: manuale = % della larghezza della tessera, automatico = 10 px come minimo.</summary>
        double ManualGap(double tw) => user.GapCPct / 100.0 * tw;

        /// <summary>
        /// Quante colonne entrano con questa dimensione delle icone (almeno una). Se la spaziatura è manuale conta anche quella:
        /// con meno spazio tra le colonne ne entrano di più. Il calcolo coincide con quello che fa la griglia (tessera + spazio per colonna).
        /// </summary>
        int AutoColsFor(double scale)
        {
            double w = ShelfW;
            if (w <= 0) return 1;
            double tw = Math.Round(ViewState.BaseW * scale);
            // +1 px per tessera: il layout arrotonda ogni contenitore al pixel intero e, con poco margine, l'ultima colonna andava a capo
            if (user.GapCAuto) return Math.Max(1, (int)Math.Floor((w - GridGap) / (tw + GridGap + 1)));
            return Math.Max(1, (int)Math.Floor((w - 2) / (tw + ManualGap(tw) + 1)));
        }

        // ------------------------------------------------------------- dimensione automatica
        bool GapRAutoEff => user.GapLink ? user.GapCAuto : user.GapRAuto;     // con il collegamento le righe seguono le colonne
        int GapRPctEff => user.GapLink ? user.GapCPct : user.GapRPct;
        bool AutoTileAvailable => !user.GapCAuto && !GapRAutoEff && !user.GridColsAuto;
        bool AutoTileOn => user.TileAuto && AutoTileAvailable;

        /// <summary>Lo slide va da 1 a 100: 1 = dimensione minima, 100 = massima.</summary>
        static double ScaleFromSlider(int v) => MinScale + (Math.Max(1, Math.Min(100, v)) - 1) / 99.0 * (MaxScale - MinScale);
        static int SliderFromScale(double s) => Math.Max(1, Math.Min(100, (int)Math.Round(1 + (s - MinScale) / (MaxScale - MinScale) * 99)));

        /// <summary>Colonne al massimo possibili con la dimensione automatica (tessera piccola quanto consentito).</summary>
        int MaxColsAuto()
        {
            double r = user.GapCPct / 100.0, minTw = Math.Max(1, Math.Round(ViewState.BaseW * MinScale));
            return Math.Max(1, (int)Math.Floor((ShelfW - 2) / (minTw * (1 + r))));
        }

        /// <summary>
        /// Con la dimensione automatica la tessera riempie la riga: larghezza utile / (colonne x (1 + spaziatura)). La dimensione scelta a mano
        /// (user.TileScale) non cambia, così spegnendo l'automatico si torna al valore di prima.
        /// </summary>
        void SyncAutoScale()
        {
            double target = user.TileScale;
            if (AutoTileOn && ShelfW > 0)
            {
                int n = Clamp(user.GridCols, 1, MaxColsAuto());
                double tw = Math.Floor((ShelfW - 2) / (n * (1 + user.GapCPct / 100.0))) - 1; // -1: arrotondamenti delle tessere
                target = ClampScale(Math.Round(Math.Max(1, tw) / ViewState.BaseW, 3));
            }
            if (Math.Abs(ViewState.Scale - target) < 0.0004) return;
            ViewState.Scale = target;
            foreach (var vm in vms.Values) vm.RaiseSize();
            ScheduleResize();
        }

        int EffCols()
        {
            if (AutoTileOn) return Clamp(user.GridCols, 1, MaxColsAuto());
            int mc = AutoColsFor(user.TileScale);
            return user.GridColsAuto ? mc : Math.Max(1, Math.Min(user.GridCols, mc));
        }

        /// <summary>Colonne, spazi ai bordi e tra le righe, in base alle impostazioni e alla misura della finestra.</summary>
        void CenterShelf()
        {
            SyncAutoScale();
            double W = Shelf.ActualWidth, H = Shelf.ActualHeight;
            double tw = ViewState.TileW, th = ViewState.TileH;
            if (W <= 0 || H <= 0 || tw <= 0) return;

            int n = EffCols();
            double slack = Math.Max(0, W - n * tw), gx, ex;
            if (user.GapCAuto) gx = ex = slack / (n + 1);
            else
            {
                gx = n > 1 ? Math.Min(ManualGap(tw), slack / (n - 1)) : 0;
                ex = (slack - (n - 1) * gx) / 2;
            }

            // le righe usano la stessa unità delle colonne (% della larghezza della tessera): lo stesso valore dà lo stesso spazio in pixel
            double gy, ey, bottomExtra = 0;
            if (GapRAutoEff)
            {
                int rows = Math.Max(1, (int)Math.Floor(H / (th + GridGap)));
                if (rows * th > H) rows = 1;
                gy = ey = Math.Max(4, (H - rows * th) / (rows + 1));
            }
            else
            {
                gy = GapRPctEff / 100.0 * tw;
                ey = Math.Max(GridGap, gy / 2);
                bottomExtra = 12 - ey; // un po' di aria in fondo alla lista
            }

            // margine di sicurezza: n px per gli arrotondamenti delle tessere e 2 px per quelli del riquadro
            double padL = Math.Max(0, ex - gx / 2 - (n + 2) / 2.0);
            double padT = Math.Max(0, ey - gy / 2);
            double padB = Math.Max(0, ey - gy / 2 + Math.Max(0, bottomExtra));
            lastGx = gx; lastGy = gy;
            if (Math.Abs(lastPadL - padL) < 0.05 && Math.Abs(lastPadT - padT) < 0.05 && Math.Abs(gridMargin.Left - gx / 2) < 0.05 && Math.Abs(gridMargin.Top - gy / 2) < 0.05) return;
            lastPadL = padL; lastPadT = padT;
            Shelf.Padding = new Thickness(padL, padT, padL, padB);
            gridMargin = new Thickness(gx / 2, gy / 2, gx / 2, gy / 2);
            for (int i = 0; i < items.Count; i++)
                if (Shelf.ContainerFromIndex(i) is GridViewItem c) c.Margin = gridMargin;
        }

        void Shelf_SizeChanged(object s, SizeChangedEventArgs e)
        {
            CenterShelf();
            // scala automatica della barra: si aggiorna quando la finestra cambia abbastanza
            if (user.CatOn && user.CatScaleAuto && Math.Abs(CatScale() - lastCatScale) > 0.04) BuildCatBar();
        }

        void ApplyScrollbar() =>
            ScrollViewer.SetVerticalScrollBarVisibility(Shelf, user.HideScrollbar ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto);

        void TileSortChanged()
        {
            _ = SaveUser();
            Rebuild();
        }

        void BadgeSizeChanged()
        {
            foreach (var vm in vms.Values) vm.RaiseSize();
            _ = SaveUser();
        }

        void GridChanged()
        {
            if (user.TileAuto && !AutoTileAvailable) user.TileAuto = false; // senza colonne e spaziature manuali torna la dimensione scelta a mano
            CenterShelf();
            _ = SaveUser();
        }

        // ------------------------------------------------------------- dimensione delle icone: passo di 1%, che si ferma sul limite dei layout
        double Pct => Math.Round(user.TileScale * 1000) / 10.0;

        /// <summary>Valore massimo (a 0,1%) con cui restano almeno n colonne (ricerca binaria: più grande è l'icona, meno colonne).</summary>
        double MaxPctFor(int n)
        {
            int lo = (int)Math.Round(MinScale * 1000), hi = (int)Math.Round(MaxScale * 1000);
            if (AutoColsFor(lo / 1000.0) < n) return lo / 10.0;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (AutoColsFor(mid / 1000.0) >= n) lo = mid; else hi = mid - 1;
            }
            return lo / 10.0;
        }

        void StepScale(int dir)
        {
            double p = Pct, np;
            int cur = AutoColsFor(p / 100);
            bool auto = user.GridColsAuto;
            if (dir > 0)
            {
                double t = Math.Floor(p + 1e-9) + 1;
                if (auto && AutoColsFor(t / 100) < cur) { double b = MaxPctFor(cur); np = p < b - 1e-9 ? b : t; }
                else np = t;
            }
            else
            {
                double t = Math.Ceiling(p - 1e-9) - 1;
                int more = AutoColsFor(t / 100);
                if (auto && more > cur) { double b = MaxPctFor(more); np = p > b + 1e-9 ? b : t; }
                else np = t;
            }
            SetScale(np / 100.0);
        }

        static string PctText(double p) => (Math.Abs(p - Math.Round(p)) < 0.05 ? Math.Round(p).ToString() : p.ToString("0.0")) + "%";

        // ------------------------------------------------------------- pagine del menu
        /// <summary>Voce con AUTO (interruttore, acceso di partenza): spento, sotto compare lo slide.</summary>
        IEnumerable<DItem> AutoSlider(string text, string glyph, Func<bool> auto, Action<bool> setAuto, int min, Func<int> max, Func<int> get, Action<int> set, Func<int> autoVal, string unit = "%")
        {
            bool a = auto();
            yield return new DItem
            {
                Kind = DK.Toggle, Text = text, Glyph = glyph, On = auto,
                Sub = a ? Loc.T("Automatico") + " · " + autoVal() + unit : null,
                Do = () =>
                {
                    if (auto()) set(Clamp(autoVal(), min, max())); // passando a manuale si parte dal valore attuale
                    setAuto(!auto());
                }
            };
            if (!a) yield return new DItem { Kind = DK.Slider, Text = text, Min = min, Max = max(), Get = get, Set = set, Sub = unit };
        }

        void BarScaleChanged()
        {
            BuildCatBar();
            _ = SaveUser();
        }

        /// <summary>Conferma di «Ripristina»: tutte le voci di Icone e griglia tornano ai valori di partenza.</summary>
        void BuildGridResetPage()
        {
            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.T("Dimensione, formato, colonne, spaziature, icona del client, barra di scorrimento e nomi tornano ai valori iniziali."),
                TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(10, 12, 10, 8)
            });
            FooterButton(Loc.T("Annulla"), () => DrawerGoBack());
            FooterButton(Loc.T("Ripristina"), () => { ResetGridSection(); DrawerGoBack(); });
        }

        void ResetGridSection()
        {
            var d = new UserData();
            user.GridColsAuto = d.GridColsAuto; user.GridCols = d.GridCols;
            user.GapCAuto = d.GapCAuto; user.GapCPct = d.GapCPct;
            user.GapRAuto = d.GapRAuto; user.GapRPct = d.GapRPct; user.GapLink = d.GapLink; user.TileAuto = d.TileAuto;
            user.BadgeAuto = d.BadgeAuto; user.BadgePct = d.BadgePct; user.BadgeCorner = d.BadgeCorner;
            user.HideScrollbar = d.HideScrollbar; user.HideNames = d.HideNames;
            user.Format = d.Format; ViewState.Format = d.Format;
            ApplyScrollbar();
            SetScale(d.TileScale);
            vms.Clear(); // formato e posizione dell'icona si leggono alla creazione della tessera
            CenterShelf();
            Rebuild();
            ScheduleResize();
            _ = SaveUser();
        }

        static int Clamp(int v, int lo, int hi) => Math.Max(lo, Math.Min(hi, v));

        List<DItem> GridItems(string page)
        {
            var l = new List<DItem>();
            switch (page)
            {
                case "grid":
                    {
                        l.Add(DSec(Loc.T("Dimensione icone")));
                        l.Add(new DItem
                        {
                            Kind = DK.Toggle, Text = Loc.T("Dimensione icone automatica"), On = () => AutoTileOn,
                            Enabled = () => AutoTileAvailable || user.TileAuto,
                            Sub = AutoTileOn ? Loc.T("Automatico") + " · " + (int)Math.Round(ViewState.Scale * 100) + "%"
                                : AutoTileAvailable ? Loc.T("Riempie la riga con le spaziature scelte") : Loc.T("Disponibile con colonne e spaziature manuali"),
                            Do = () => { user.TileAuto = !user.TileAuto; GridChanged(); }
                        });
                        if (!AutoTileOn)
                            l.Add(new DItem { Kind = DK.Slider, Text = Loc.T("Dimensione icone"), Min = 1, Max = 100, Get = () => SliderFromScale(user.TileScale), Set = v => SetScale(ScaleFromSlider(v)) });
                        l.Add(DCycle(Loc.T("Ordina icone"), "\uE8CB", () => user.TileSort == "alpha" ? Loc.T("Alfabetico") : Loc.T("Recenti"),
                            d => { user.TileSort = user.TileSort == "alpha" ? "recent" : "alpha"; TileSortChanged(); }));
                        l.Add(new DItem
                        {
                            Kind = DK.Step, Text = Loc.T("Formato copertine"), Glyph = "\uE8B9",
                            Shapes = new[] { (13.0, 19.0), (19.0, 13.0), (16.0, 16.0) }, // verticale, orizzontale, quadrata
                            StepIndex = () => Math.Max(0, Array.FindIndex(FormatList, f => f.Tag == user.Format)),
                            Step = d =>
                            {
                                int n = FormatList.Length, cur = Math.Max(0, Array.FindIndex(FormatList, f => f.Tag == user.Format));
                                Format_Click(TagItem(FormatList[((cur + d) % n + n) % n].Tag), null);
                            }
                        });
                        l.AddRange(AutoSlider(Loc.T("Colonne"), "\uE8A9", () => user.GridColsAuto, v => { user.GridColsAuto = v; GridChanged(); }, 1, () => user.TileAuto ? MaxColsAuto() : Math.Max(1, AutoColsFor(user.TileScale)),
                            () => AutoTileOn ? Clamp(user.GridCols, 1, MaxColsAuto()) : Math.Max(1, Math.Min(user.GridCols, AutoColsFor(user.TileScale))), v => { user.GridCols = v; GridChanged(); }, () => EffCols(), ""));
                        l.AddRange(AutoSlider(Loc.T("Spaziatura colonne"), "\uE76F", () => user.GapCAuto, v => { user.GapCAuto = v; GridChanged(); }, 0, () => 50,
                            () => user.GapCPct, v => { user.GapCPct = v; GridChanged(); }, () => (int)Math.Round(lastGx / Math.Max(1, ViewState.TileW) * 100)));
                        // righe: interruttore Auto con, accanto, il tastino che le collega alle colonne
                        l.Add(new DItem
                        {
                            Kind = DK.CatRow, Text = Loc.T("Spaziatura righe"), Glyph = "\uE784",
                            Sub = user.GapLink ? Loc.T("Come le colonne") : user.GapRAuto ? Loc.T("Automatico") + " · " + (int)Math.Round(lastGy / Math.Max(1, ViewState.TileW) * 100) + "%" : null,
                            Subs = new List<DSub>
                            {
                                new DSub { Glyph = "\uE71B", Tag = "link", Lit = () => user.GapLink, Do = () => { user.GapLink = !user.GapLink; GridChanged(); RenderDrawerPage(); } },
                                new DSub
                                {
                                    Tag = "auto", Switch = () => GapRAutoEff,
                                    Do = () => { if (user.GapLink) return; user.GapRAuto = !user.GapRAuto; GridChanged(); RenderDrawerPage(); }
                                }
                            },
                            SubDef = 1
                        });
                        if (!user.GapLink && !user.GapRAuto)
                            l.Add(new DItem { Kind = DK.Slider, Text = Loc.T("Spaziatura righe"), Min = 0, Max = 50, Get = () => user.GapRPct, Set = v => { user.GapRPct = v; GridChanged(); } });
                        l.Add(DNav(Loc.T("Icona del client"), "\uE7FC", "icon", () => LabelOf(CornerList, user.BadgeCorner)));
                        l.AddRange(AutoSlider(Loc.T("Dimensione icona del client"), "\uE8E9", () => user.BadgeAuto, v => { user.BadgeAuto = v; BadgeSizeChanged(); }, 50, () => 250,
                            () => user.BadgePct, v => { user.BadgePct = v; BadgeSizeChanged(); }, () => (int)Math.Round(ViewState.BadgePx() / 22.0 * 100)));
                        l.Add(DTog(Loc.T("Nascondi la barra di scorrimento"), "\uEC8F", () => user.HideScrollbar, () => { user.HideScrollbar = !user.HideScrollbar; ApplyScrollbar(); _ = SaveUser(); }));
                        l.Add(DTog(Loc.T("Nascondi i nomi se c'è la copertina"), "\uE8D2", () => user.HideNames, () => HideNames_Click(null, null)));
                        var reset = DNav(Loc.T("Ripristina"), "\uE777", "gridreset");
                        reset.Sub = Loc.T("Valori iniziali di questa sezione");
                        l.Add(reset);
                        return l;
                    }

                case "bar":
                    l.Add(DCycle(Loc.T("Posizione della barra"), "\uE8FD", () => LabelOf(BarPosList, user.BarPos),
                        d => { user.BarPos = user.BarPos == "bottom" ? "top" : "bottom"; ApplyBarPos(); _ = SaveUser(); }));
                    if (user.CatOn)
                    {
                        l.Add(DNav(Loc.T("Stile della barra"), null, "catstyle", () => LabelOf(CatStyleList, user.CatStyle)));
                        l.Add(DTog(Loc.T("Mostra icona"), null, () => user.CatShowIcon, () => { user.CatShowIcon = !user.CatShowIcon; CatChanged(); }));
                        l.Add(DTog(Loc.T("Mostra nome categoria"), null, () => user.CatShowName, () => { user.CatShowName = !user.CatShowName; CatChanged(); }));
                        if (user.CatStyle == "min")
                        {
                            l.Add(DTog(Loc.T("Puntini di posizione"), null, () => user.CatDots, () => { user.CatDots = !user.CatDots; CatChanged(); }));
                            l.Add(DTog(Loc.T("Mostra le frecce"), null, () => user.CatArrows, () => { user.CatArrows = !user.CatArrows; CatChanged(); }));
                        }
                        l.AddRange(AutoSlider(Loc.T("Testo e icona della barra"), null, () => user.CatScaleAuto, v => { user.CatScaleAuto = v; BarScaleChanged(); }, 80, () => 250,
                            () => user.CatScalePct, v => { user.CatScalePct = v; BarScaleChanged(); }, () => (int)Math.Round(CatScale() * 100)));
                    }
                    return l;

                case "bgs":
                    l.Add(DNav(Loc.T("Sfondo del widget"), null, "bgmode", () => LabelOf(BgModeList, user.BgMode)));
                    if (user.BgMode == "custom")
                    {
                        var r = DAct(Loc.T("Colore e opacità del widget"), null, () => EditColor(false));
                        r.Sub = user.BgColor + " · " + user.BgOpacity + "%";
                        l.Add(r);
                    }
                    l.Add(DNav(Loc.T("Sfondo del menu principale"), null, "menubg", () => LabelOf(MenuBgList, user.MenuBgMode)));
                    if (user.MenuBgMode == "custom")
                    {
                        var r = DAct(Loc.T("Colore e opacità del menu"), null, () => EditColor(true));
                        r.Sub = user.MenuBgColor + " · " + user.MenuBgOpacity + "%";
                        l.Add(r);
                    }
                    return l;
            }
            return null;
        }
    }
}
