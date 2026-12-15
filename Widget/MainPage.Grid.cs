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

        int EffCols()
        {
            int mc = AutoColsFor(user.TileScale);
            return user.GridColsAuto ? mc : Math.Max(1, Math.Min(user.GridCols, mc));
        }

        /// <summary>Colonne, spazi ai bordi e tra le righe, in base alle impostazioni e alla misura della finestra.</summary>
        void CenterShelf()
        {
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
            if (user.GapRAuto)
            {
                int rows = Math.Max(1, (int)Math.Floor(H / (th + GridGap)));
                if (rows * th > H) rows = 1;
                gy = ey = Math.Max(4, (H - rows * th) / (rows + 1));
            }
            else
            {
                gy = user.GapRPct / 100.0 * tw;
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
        DItem StepRow(string text, Func<string> val, Action<int> step, Func<bool> auto = null, Action toggle = null) =>
            new DItem { Kind = DK.Step, Text = text, StepText = val, Step = step, AutoOn = auto, AutoToggle = toggle };

        static int Clamp(int v, int lo, int hi) => Math.Max(lo, Math.Min(hi, v));

        List<DItem> GridItems(string page)
        {
            var l = new List<DItem>();
            switch (page)
            {
                case "look":
                    l.Add(DNav(Loc.T("Icone e griglia"), "", "grid"));
                    l.Add(DNav(Loc.T("Finestra"), "", "size"));
                    l.Add(DNav(Loc.T("Ordine delle tessere"), "", "tsort", () => user.TileSort == "alpha" ? Loc.T("Alfabetico") : Loc.T("Recenti")));
                    l.Add(DNav(Loc.T("Barra categorie"), "", "bar"));
                    l.Add(DNav(Loc.T("Sfondo"), "", "bgs"));
                    l.Add(DNav(Loc.T("Effetti per tutti i giochi"), "", "effects", () => LabelOf(EffectList, user.EffectAll == "none" ? "" : user.EffectAll)));
                    l.Add(DTog(Loc.T("Animazioni sempre attive"), "", () => user.AlwaysAnimate, () => Always_Click(null, null)));
                    l.Add(DTog(Loc.T("Selettore solo sulle tessere"), Loc.T("Le frecce non raggiungono il pulsante del menu"), () => user.SelSkipMenu, () => { user.SelSkipMenu = !user.SelSkipMenu; ApplyMenuSkip(); _ = SaveUser(); }));
                    return l;

                case "grid":
                    {
                        l.Add(StepRow(Loc.T("Dimensione icone"), () => PctText(Pct), d => StepScale(d)));
                        l.Add(DNav(Loc.T("Formato copertine"), "", "format", () => LabelOf(FormatList, user.Format)));
                        l.Add(StepRow(Loc.T("Colonne"), () => EffCols().ToString(),
                            d =>
                            {
                                int mc = AutoColsFor(user.TileScale);
                                if (user.GridColsAuto) { user.GridCols = EffCols(); user.GridColsAuto = false; }
                                user.GridCols = Clamp(user.GridCols + d, 1, mc);
                                GridChanged();
                            },
                            () => user.GridColsAuto,
                            () =>
                            {
                                if (user.GridColsAuto) user.GridCols = EffCols();
                                user.GridColsAuto = !user.GridColsAuto;
                                GridChanged();
                            }));
                        l.Add(StepRow(Loc.T("Spaziatura colonne"),
                            () => user.GapCAuto ? Math.Round(lastGx / Math.Max(1, ViewState.TileW) * 100) + "%" : user.GapCPct + "%",
                            d =>
                            {
                                if (user.GapCAuto) { user.GapCPct = Clamp((int)Math.Round(lastGx / Math.Max(1, ViewState.TileW) * 100), 0, 50); user.GapCAuto = false; }
                                user.GapCPct = Clamp(user.GapCPct + d, 0, 50);
                                GridChanged();
                            },
                            () => user.GapCAuto,
                            () =>
                            {
                                if (user.GapCAuto) user.GapCPct = Clamp((int)Math.Round(lastGx / Math.Max(1, ViewState.TileW) * 100), 0, 50);
                                user.GapCAuto = !user.GapCAuto;
                                GridChanged();
                            }));
                        l.Add(StepRow(Loc.T("Spaziatura righe"),
                            () => user.GapRAuto ? Math.Round(lastGy / Math.Max(1, ViewState.TileW) * 100) + "%" : user.GapRPct + "%",
                            d =>
                            {
                                if (user.GapRAuto) { user.GapRPct = Clamp((int)Math.Round(lastGy / Math.Max(1, ViewState.TileW) * 100), 0, 50); user.GapRAuto = false; }
                                user.GapRPct = Clamp(user.GapRPct + d, 0, 50);
                                GridChanged();
                            },
                            () => user.GapRAuto,
                            () =>
                            {
                                if (user.GapRAuto) user.GapRPct = Clamp((int)Math.Round(lastGy / Math.Max(1, ViewState.TileW) * 100), 0, 50);
                                user.GapRAuto = !user.GapRAuto;
                                GridChanged();
                            }));
                        l.Add(DNav(Loc.T("Icona del client"), "", "icon", () => LabelOf(CornerList, user.BadgeCorner)));
                        l.Add(StepRow(Loc.T("Dimensione icona del client"),
                            () => Math.Round(ViewState.BadgePx() / 22.0 * 100) + "%",
                            d =>
                            {
                                if (user.BadgeAuto) { user.BadgePct = Clamp((int)Math.Round(ViewState.BadgePx() / 22.0 * 100), 50, 250); user.BadgeAuto = false; }
                                user.BadgePct = Clamp(user.BadgePct + d, 50, 250);
                                BadgeSizeChanged();
                            },
                            () => user.BadgeAuto,
                            () =>
                            {
                                if (user.BadgeAuto) user.BadgePct = Clamp((int)Math.Round(ViewState.BadgePx() / 22.0 * 100), 50, 250);
                                user.BadgeAuto = !user.BadgeAuto;
                                BadgeSizeChanged();
                            }));
                        l.Add(DTog(Loc.T("Nascondi la barra di scorrimento"), "", () => user.HideScrollbar, () => { user.HideScrollbar = !user.HideScrollbar; ApplyScrollbar(); _ = SaveUser(); }));
                        l.Add(DTog(Loc.T("Nascondi i nomi se c'è la copertina"), "", () => user.HideNames, () => HideNames_Click(null, null)));
                        l.Add(new DItem { Kind = DK.Action, Text = Loc.T("Icone predefinite"), Do = () => { SetScale(1.0); GridChanged(); }, Stay = true });
                        return l;
                    }

                case "tsort":
                    l.Add(DOpt(Loc.T("Recenti"), () => user.TileSort != "alpha", () => { user.TileSort = "recent"; TileSortChanged(); }));
                    l.Add(DOpt(Loc.T("Alfabetico"), () => user.TileSort == "alpha", () => { user.TileSort = "alpha"; TileSortChanged(); }));
                    return l;

                case "bar":
                    l.Add(DNav(Loc.T("Posizione della barra"), null, "barpos", () => LabelOf(BarPosList, user.BarPos)));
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
                        l.Add(StepRow(Loc.T("Testo e icona della barra"),
                            () => Math.Round(CatScale() * 100) + "%",
                            d =>
                            {
                                if (user.CatScaleAuto) { user.CatScalePct = Clamp((int)Math.Round(CatScale() * 100), 80, 250); user.CatScaleAuto = false; }
                                user.CatScalePct = Clamp(user.CatScalePct + d, 80, 250);
                                CatChanged();
                            },
                            () => user.CatScaleAuto,
                            () =>
                            {
                                if (user.CatScaleAuto) user.CatScalePct = Clamp((int)Math.Round(CatScale() * 100), 80, 250);
                                user.CatScaleAuto = !user.CatScaleAuto;
                                CatChanged();
                            }));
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
