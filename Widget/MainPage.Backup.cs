using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace GameShelf.Widget
{
    /// <summary>Esporta / Importa: giochi manuali e personalizzazioni, a scelta, in un unico file JSON.</summary>
    public sealed partial class MainPage
    {
        /// <summary>Contenuto del file. Una sezione assente semplicemente non viene importata; sezioni sconosciute si ignorano.</summary>
        class BackupDoc
        {
            public int Version = 1;
            public List<Game> Manual;
            public Dictionary<string, string> CoverPaths, GifPaths, Effects, IconMode, IconFile, Shortcuts;
            public List<string> GifOff, Hidden, NameShown, FxFlip;
            public List<CustomCat> Cats;   // categorie personalizzate (con gli id dei giochi)
            public CatCfg CatSettings;     // aspetto delle categorie, nomi, categorie dei client spente
            public LookCfg Look;           // posizione della barra e sfondi
            public GenCfg General;         // impostazioni generali di aspetto, griglia e sorgenti
            public Dictionary<string, int> FxLevel; // intensità degli effetti per gioco
            public Dictionary<string, string> FxOpt; // tono filmico, esposizione e colori per gioco
        }

        class CatCfg
        {
            public bool On, Names, Dots, Remember; public string Style, AllName, ManName; public List<string> Off;
            public bool ShowIcon = true, ShowName = true, Arrows = true, ScaleAuto = true;
            public int ScalePct = 100;
            public List<string> Order;
            public Dictionary<string, string> NameMap;
        }
        class GenCfg
        {
            public string Format, BadgeCorner, EffectAll;
            public bool HideNames, AlwaysAnimate, ShowHidden, HideScrollbar, GridColsAuto, GapCAuto, GapRAuto;
            public double TileScale;
            public int GridCols, GapCPct, GapRPct;
            public string TileSort = "recent";
            public bool BadgeAuto = true, SelSkipMenu, TileAuto, GapLink, LightScan;
            public int BadgePct = 100;
            public Dictionary<string, bool> Sources;
        }
        class LookCfg { public string BarPos, BgMode, BgColor, MenuBgMode, MenuBgColor; public int BgOpacity, MenuBgOpacity; }

        // Le voci tra cui si sceglie. Il formato delle copertine è l'ultima parte della chiave "id|formato".
        static readonly (string Tag, string Name)[] BackupParts =
        {
            ("manual", "Lista giochi manuali"),
            ("cv", "Copertine verticali"), ("ch", "Copertine orizzontali"), ("cs", "Copertine quadrate"),
            ("gif", "Animazioni GIF"), ("eff", "Effetto per gioco"), ("hid", "Giochi nascosti"),
            ("icon", "Icona del client scelta"), ("name", "Nome sempre visibile"), ("short", "Scorciatoie"),
            ("cat", "Categorie personalizzate"), ("catcfg", "Impostazioni categorie"), ("look", "Barra e sfondo"), ("gen", "Impostazioni generali")
        };

        static string FormatOfPart(string tag) => tag == "cv" ? "vertical" : tag == "ch" ? "horizontal" : "square";

        readonly HashSet<string> backupSel = new HashSet<string>();
        bool backupInit;      // la selezione di partenza è già stata preparata per la pagina aperta
        BackupDoc importDoc;  // file letto dalla pagina Importa (null finché non se ne sceglie uno)

        static int CountOf(BackupDoc d, string tag)
        {
            switch (tag)
            {
                case "manual": return d.Manual?.Count ?? 0;
                case "cv": case "ch": case "cs":
                    return d.CoverPaths?.Keys.Count(k => k.EndsWith("|" + FormatOfPart(tag))) ?? 0;
                case "gif": return d.GifPaths?.Count ?? 0;
                case "eff": return (d.Effects?.Count ?? 0) + (d.FxFlip?.Count ?? 0) + (d.FxLevel?.Count ?? 0) + (d.FxOpt?.Count ?? 0);
                case "gen": return d.General == null ? 0 : 1;
                case "hid": return d.Hidden?.Count ?? 0;
                case "icon": return d.IconMode?.Count ?? 0;
                case "name": return d.NameShown?.Count ?? 0;
                case "short": return d.Shortcuts?.Count ?? 0;
                case "cat": return d.Cats?.Count ?? 0;
                case "catcfg": return d.CatSettings == null ? 0 : 1;
                case "look": return d.Look == null ? 0 : 1;
                default: return 0;
            }
        }

        BackupDoc CurrentBackup() => new BackupDoc
        {
            Manual = user.Manual, CoverPaths = user.CoverPaths, GifPaths = user.GifPaths, GifOff = user.GifOff.ToList(),
            Effects = user.Effects, FxLevel = user.FxLevel, FxOpt = user.FxOpt, Hidden = user.Hidden.ToList(), NameShown = user.NameShown.ToList(), FxFlip = user.FxFlip.ToList(), IconMode = user.IconMode, IconFile = user.IconFile, Shortcuts = user.Shortcuts,
            Cats = user.Cats,
            General = new GenCfg
            {
                Format = user.Format, BadgeCorner = user.BadgeCorner, EffectAll = user.EffectAll, HideNames = user.HideNames, AlwaysAnimate = user.AlwaysAnimate,
                ShowHidden = user.ShowHidden, HideScrollbar = user.HideScrollbar, TileScale = user.TileScale, GridColsAuto = user.GridColsAuto, GridCols = user.GridCols,
                GapCAuto = user.GapCAuto, GapCPct = user.GapCPct, GapRAuto = user.GapRAuto, GapRPct = user.GapRPct,
                TileSort = user.TileSort, BadgeAuto = user.BadgeAuto, BadgePct = user.BadgePct, SelSkipMenu = user.SelSkipMenu, TileAuto = user.TileAuto, GapLink = user.GapLink, LightScan = user.LightScan,
                Sources = new Dictionary<string, bool>(user.Sources)
            },
            CatSettings = new CatCfg
            {
                On = user.CatOn, Names = false, Dots = user.CatDots, Remember = user.CatRemember, Style = user.CatStyle,
                ShowIcon = user.CatShowIcon, ShowName = user.CatShowName, Arrows = user.CatArrows, ScaleAuto = user.CatScaleAuto, ScalePct = user.CatScalePct, Order = user.CatOrder.ToList(), NameMap = new Dictionary<string, string>(user.CatNameMap),
                AllName = user.CatAllName, ManName = user.CatManName, Off = user.CatOff.ToList()
            },
            Look = new LookCfg
            {
                BarPos = user.BarPos, BgMode = user.BgMode, BgColor = user.BgColor, BgOpacity = user.BgOpacity,
                MenuBgMode = user.MenuBgMode, MenuBgColor = user.MenuBgColor, MenuBgOpacity = user.MenuBgOpacity
            }
        };

        // ---------------------------------------------------- pagine del menu
        void BackupRows(BackupDoc doc)
        {
            void Add(DItem it) => DrawerList.Children.Add(MakeRow(it, drawerRows.Count));
            Add(DAct(Loc.T("Seleziona tutto"), null, () => { backupSel.Clear(); foreach (var p in BackupParts) if (CountOf(doc, p.Tag) > 0) backupSel.Add(p.Tag); }, null, true));
            Add(DAct(Loc.T("Nessuno"), null, () => backupSel.Clear(), null, true));
            DrawerList.Children.Add(MakeSection(Loc.T("Contenuto")));
            foreach (var (tag, name) in BackupParts)
            {
                var t = tag; int n = CountOf(doc, t);
                var row = DTog(n > 0 ? Loc.F("{0} ({1})", Loc.T(name), n) : Loc.T(name), null, () => backupSel.Contains(t), () => { if (!backupSel.Remove(t)) backupSel.Add(t); });
                row.Sub = n > 0 ? null : Loc.T("Non presente");
                row.Enabled = () => n > 0;
                Add(row);
            }
        }

        int BackupSelected(BackupDoc doc) => BackupParts.Count(p => backupSel.Contains(p.Tag) && CountOf(doc, p.Tag) > 0);

        void BuildExportPage()
        {
            var doc = CurrentBackup();
            if (!backupInit)
            {
                backupInit = true;
                backupSel.Clear();
                foreach (var p in BackupParts) if (CountOf(doc, p.Tag) > 0) backupSel.Add(p.Tag);
            }
            BackupRows(doc);
            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.T("Si salvano i percorsi dei file, non le immagini: su un altro PC funzionano solo se i file si trovano negli stessi percorsi."),
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7, Margin = new Thickness(10, 12, 10, 8)
            });
            FooterButton(Loc.T("Annulla"), () => DrawerGoBack());
            FooterButton(Loc.F("Salva ({0})", BackupSelected(doc)), () => { var sel = new HashSet<string>(backupSel); RunAction(() => ExportBackupAsync(sel)); }, BackupSelected(doc) > 0);
        }

        void BuildImportPage()
        {
            if (importDoc == null)
            {
                DrawerList.Children.Add(new TextBlock
                {
                    Text = Loc.T("Scegli il file di backup (salvato da GameShelf, oppure un elenco di giochi in formato testo). Poi decidi cosa ripristinare."),
                    TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(10, 12, 10, 8)
                });
                FooterButton(Loc.T("Annulla"), () => DrawerGoBack());
                FooterButton(Loc.T("Sfoglia"), () => PickImportFileAsync());
                return;
            }
            BackupRows(importDoc);
            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.T("Per i giochi già presenti, le voci scelte sostituiscono quelle attuali."),
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7, Margin = new Thickness(10, 12, 10, 8)
            });
            FooterButton(Loc.T("Annulla"), () => DrawerGoBack());
            FooterButton(Loc.F("Ripristina ({0})", BackupSelected(importDoc)), () => { var sel = new HashSet<string>(backupSel); var doc = importDoc; RunAction(() => ImportBackupAsync(doc, sel)); }, BackupSelected(importDoc) > 0);
        }

        // ---------------------------------------------------- esportazione
        async void ExportBackupAsync(HashSet<string> sel)
        {
            try
            {
                var full = CurrentBackup();
                var doc = new BackupDoc();
                if (sel.Contains("manual")) doc.Manual = full.Manual;
                var formats = new HashSet<string>(new[] { "cv", "ch", "cs" }.Where(sel.Contains).Select(FormatOfPart));
                if (formats.Count > 0) doc.CoverPaths = full.CoverPaths.Where(kv => formats.Contains(kv.Key.Split('|').Last())).ToDictionary(kv => kv.Key, kv => kv.Value);
                if (sel.Contains("gif")) { doc.GifPaths = full.GifPaths; doc.GifOff = full.GifOff; }
                if (sel.Contains("eff")) { doc.Effects = full.Effects; doc.FxFlip = full.FxFlip; doc.FxLevel = full.FxLevel; doc.FxOpt = full.FxOpt; }
                if (sel.Contains("hid")) doc.Hidden = full.Hidden;
                if (sel.Contains("icon")) { doc.IconMode = full.IconMode; doc.IconFile = full.IconFile; }
                if (sel.Contains("name")) doc.NameShown = full.NameShown;
                if (sel.Contains("short")) doc.Shortcuts = full.Shortcuts;
                if (sel.Contains("cat")) doc.Cats = full.Cats;
                if (sel.Contains("catcfg")) doc.CatSettings = full.CatSettings;
                if (sel.Contains("look")) doc.Look = full.Look;
                if (sel.Contains("gen")) doc.General = full.General;

                var json = JsonConvert.SerializeObject(doc, Formatting.Indented, new JsonSerializerSettings { NullValueHandling = NullValueHandling.Ignore });
                await HideBarForDialogAsync();
                var r = await HelperBridge.SendAsync(new { cmd = "savetext", name = "GameShelf-personalizzazioni.json", text = json });
                Status.Text = string.IsNullOrEmpty((string)r["path"]) ? "" : Loc.F("Backup salvato: {0} voci", sel.Count);
            }
            catch (Exception ex) { Status.Text = Loc.F("Salvataggio del backup non riuscito: {0}", ex.Message); }
        }

        // ---------------------------------------------------- importazione
        async void PickImportFileAsync()
        {
            try
            {
                await HideBarForDialogAsync();
                var r = await HelperBridge.SendAsync(new { cmd = "opentext" });
                var text = (string)r["text"];
                if (string.IsNullOrWhiteSpace(text)) return;

                var doc = text.TrimStart().StartsWith("{") ? JsonConvert.DeserializeObject<BackupDoc>(text) : ParseManualText(text);
                if (doc == null) throw new Exception(Loc.T("file non riconosciuto"));
                importDoc = doc;
                backupSel.Clear();
                foreach (var p in BackupParts) if (CountOf(doc, p.Tag) > 0) backupSel.Add(p.Tag);
                if (drawerOpen && pageStack[pageStack.Count - 1] == "import") RenderDrawerPage(-1);
            }
            catch (Exception ex) { Status.Text = Loc.F("Ripristino del backup non riuscito: {0}", ex.Message); }
        }

        /// <summary>Elenco in formato testo ("Nome | Percorso o URL | Argomenti", una riga per gioco): contiene solo giochi manuali.</summary>
        static BackupDoc ParseManualText(string text)
        {
            var doc = new BackupDoc { Manual = new List<Game>() };
            foreach (var raw in text.Split('\n'))
            {
                var line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                var p = line.Split('|').Select(x => x.Trim().Trim('"')).ToArray();
                if (p.Length < 2 || p[1].Length == 0) continue;
                string target = p[1];
                bool isUri = IsUrl(target);
                doc.Manual.Add(new Game
                {
                    Id = "manual:" + Guid.NewGuid().ToString("N"),
                    Name = p[0].Length > 0 ? p[0] : System.IO.Path.GetFileNameWithoutExtension(target),
                    Source = "manual", Kind = isUri ? "uri" : "exe",
                    Target = target, Args = p.Length > 2 ? p[2] : "", IconPath = isUri ? null : target
                });
            }
            return doc;
        }

        Game FindGame(string id) => user.Manual.FirstOrDefault(x => x.Id == id) ?? cache.FirstOrDefault(x => x.Id == id);

        async void ImportBackupAsync(BackupDoc d, HashSet<string> sel)
        {
            try
            {
                var errors = new List<string>();
                int added = 0, updated = 0, skipped = 0;

                // Id dei giochi manuali: uno già presente (stesso programma e argomenti) mantiene il suo id, anche per le altre voci
                var idMap = new Dictionary<string, string>();
                foreach (var m in d.Manual ?? new List<Game>())
                {
                    var same = user.Manual.FirstOrDefault(x => string.Equals(x.Target, m.Target, StringComparison.OrdinalIgnoreCase) && string.Equals(x.Args ?? "", m.Args ?? "", StringComparison.OrdinalIgnoreCase));
                    string oldId = m.Id, newId = same?.Id ?? (user.Manual.Any(x => x.Id == oldId) ? "manual:" + Guid.NewGuid().ToString("N") : oldId);
                    idMap[oldId] = newId;
                    if (!sel.Contains("manual")) continue;
                    m.Id = newId;
                    user.Manual.RemoveAll(x => x.Id == newId);
                    user.Manual.Add(m);
                    vms.Remove(newId);
                    if (same == null) added++; else updated++;
                }
                string Map(string key)
                {
                    var parts = key.Split(new[] { '|' }, 2);
                    var id = idMap.TryGetValue(parts[0], out var n) ? n : parts[0];
                    return parts.Length > 1 ? id + "|" + parts[1] : id;
                }
                string IdOf(string key) => key.Split('|')[0];

                // copertine
                foreach (var tag in new[] { "cv", "ch", "cs" })
                {
                    if (!sel.Contains(tag) || d.CoverPaths == null) continue;
                    string fmt = FormatOfPart(tag);
                    foreach (var kv in d.CoverPaths.Where(k => k.Key.EndsWith("|" + fmt)))
                    {
                        var key = Map(kv.Key);
                        var game = FindGame(IdOf(key));
                        if (game == null) { skipped++; continue; } // il gioco non c'è su questo PC
                        try
                        {
                            if (IsUrl(kv.Value)) { await Covers.SetOverrideAsync(game, fmt, user, kv.Value); user.CoverPaths[key] = kv.Value; }
                            else if (await ApplyLocalCoverAsync(game, fmt, kv.Value, errors)) user.CoverPaths[key] = kv.Value;
                        }
                        catch (Exception ex) { errors.Add(ex.Message); }
                    }
                    foreach (var id in user.CoverPaths.Keys.Select(IdOf).Distinct()) vms.Remove(id);
                }

                if (sel.Contains("gif"))
                {
                    foreach (var kv in d.GifPaths ?? new Dictionary<string, string>())
                    {
                        var key = Map(kv.Key);
                        try { if (await ApplyGifAsync(key, kv.Value, errors)) { user.GifPaths[key] = kv.Value; vms.Remove(IdOf(key)); } }
                        catch (Exception ex) { errors.Add(ex.Message); }
                    }
                    foreach (var id in d.GifOff ?? new List<string>()) { user.GifOff.Add(Map(id)); vms.Remove(Map(id)); }
                }
                if (sel.Contains("eff"))
                {
                    foreach (var kv in d.Effects ?? new Dictionary<string, string>()) { user.Effects[Map(kv.Key)] = kv.Value; vms.Remove(Map(kv.Key)); }
                    foreach (var id in d.FxFlip ?? new List<string>()) { user.FxFlip.Add(Map(id)); vms.Remove(Map(id)); }
                    foreach (var kv in d.FxLevel ?? new Dictionary<string, int>()) { user.FxLevel[Map(kv.Key)] = Math.Max(20, Math.Min(200, kv.Value)); vms.Remove(Map(kv.Key)); }
                    foreach (var kv in d.FxOpt ?? new Dictionary<string, string>()) { user.FxOpt[Map(kv.Key)] = kv.Value; vms.Remove(Map(kv.Key)); }
                }
                if (sel.Contains("hid"))
                    foreach (var id in d.Hidden ?? new List<string>()) user.Hidden.Add(Map(id));
                if (sel.Contains("icon"))
                    foreach (var kv in d.IconMode ?? new Dictionary<string, string>())
                    {
                        var id = Map(kv.Key);
                        user.IconMode[id] = kv.Value;
                        if (d.IconFile != null && d.IconFile.TryGetValue(kv.Key, out var f)) user.IconFile[id] = f; else user.IconFile.Remove(id);
                        await Store.DeleteBadgeIconAsync(id);
                        vms.Remove(id);
                    }
                if (sel.Contains("name"))
                    foreach (var id in d.NameShown ?? new List<string>()) { user.NameShown.Add(Map(id)); vms.Remove(Map(id)); }
                if (sel.Contains("short") && d.Shortcuts != null)
                {
                    user.Shortcuts.Clear();
                    foreach (var kv in d.Shortcuts) user.Shortcuts[kv.Key] = kv.Value;
                }

                if (sel.Contains("cat") && d.Cats != null)
                    foreach (var c in d.Cats)
                    {
                        var games = (c.Games ?? new List<string>()).Select(Map).Distinct().ToList();
                        var same = user.Cats.FirstOrDefault(x => x.Id == c.Id) ?? user.Cats.FirstOrDefault(x => string.Equals(x.Name, c.Name, StringComparison.CurrentCultureIgnoreCase));
                        if (same != null) { same.Name = c.Name; same.Games = games; }
                        else user.Cats.Add(new CustomCat { Id = string.IsNullOrEmpty(c.Id) || user.Cats.Any(x => x.Id == c.Id) ? NewCatId() : c.Id, Name = c.Name, Games = games });
                    }
                if (sel.Contains("catcfg") && d.CatSettings != null)
                {
                    var cs = d.CatSettings;
                    user.CatOn = cs.On; user.CatNames = false; user.CatDots = cs.Dots; user.CatRemember = cs.Remember;
                    user.CatShowIcon = cs.ShowIcon && !cs.Names; user.CatShowName = cs.ShowName; user.CatArrows = cs.Arrows;
                    user.CatScaleAuto = cs.ScaleAuto; user.CatScalePct = Math.Max(80, Math.Min(250, cs.ScalePct));
                    user.CatOrder = cs.Order != null ? new List<string>(cs.Order) : new List<string>();
                    user.CatNameMap = cs.NameMap != null ? new Dictionary<string, string>(cs.NameMap) : new Dictionary<string, string>();
                    user.CatStyle = cs.Style == "min" || cs.Style == "compact" ? "min" : "pills";
                    user.CatAllName = cs.AllName ?? ""; user.CatManName = cs.ManName ?? "";
                    user.CatOff = new HashSet<string>(cs.Off ?? new List<string>());
                }
                if (sel.Contains("look") && d.Look != null)
                {
                    var lk = d.Look;
                    user.BarPos = lk.BarPos == "bottom" ? "bottom" : "top";
                    user.BgMode = lk.BgMode == "uniform" || lk.BgMode == "custom" ? lk.BgMode : "acrylic";
                    if (!string.IsNullOrEmpty(lk.BgColor)) user.BgColor = lk.BgColor;
                    user.BgOpacity = Math.Max(20, Math.Min(100, lk.BgOpacity));
                    user.MenuBgMode = lk.MenuBgMode == "widget" || lk.MenuBgMode == "custom" ? lk.MenuBgMode : "default";
                    if (!string.IsNullOrEmpty(lk.MenuBgColor)) user.MenuBgColor = lk.MenuBgColor;
                    user.MenuBgOpacity = Math.Max(20, Math.Min(100, lk.MenuBgOpacity));
                    ApplyBarPos(); ApplyBackground();
                }

                if (sel.Contains("gen") && d.General != null)
                {
                    var gn = d.General;
                    if (gn.Format == "vertical" || gn.Format == "horizontal" || gn.Format == "square") user.Format = gn.Format;
                    if (gn.BadgeCorner == "tl" || gn.BadgeCorner == "tr" || gn.BadgeCorner == "bl" || gn.BadgeCorner == "br" || gn.BadgeCorner == "none") user.BadgeCorner = gn.BadgeCorner;
                    user.EffectAll = gn.EffectAll ?? "";
                    user.HideNames = gn.HideNames; user.AlwaysAnimate = gn.AlwaysAnimate; user.ShowHidden = gn.ShowHidden; user.HideScrollbar = gn.HideScrollbar; ApplyScrollbar();
                    if (gn.TileScale > 0) user.TileScale = ClampScale(gn.TileScale);
                    user.GridColsAuto = gn.GridColsAuto; user.GridCols = Math.Max(1, Math.Min(30, gn.GridCols));
                    user.GapCAuto = gn.GapCAuto; user.GapCPct = Math.Max(0, Math.Min(50, gn.GapCPct));
                    user.GapRAuto = gn.GapRAuto; user.GapRPct = Math.Max(0, Math.Min(50, gn.GapRPct));
                    user.TileSort = gn.TileSort == "alpha" ? "alpha" : "recent";
                    user.TileAuto = gn.TileAuto; user.GapLink = gn.GapLink; user.LightScan = gn.LightScan;
                    user.BadgeAuto = gn.BadgeAuto; user.BadgePct = Math.Max(50, Math.Min(250, gn.BadgePct));
                    user.SelSkipMenu = gn.SelSkipMenu; ApplyMenuSkip();
                    if (gn.Sources != null) foreach (var kv in gn.Sources) user.Sources[kv.Key] = kv.Value;
                    ApplyView();
                    foreach (var vm in vms.Values) vm.RaiseSize();
                    CenterShelf();
                }

                await SaveUser();
                Rebuild();
                var msg = Loc.F("Ripristinato: {0} voci", sel.Count);
                if (added + updated > 0) msg += " · " + Loc.F("{0} giochi aggiunti, {1} aggiornati", added, updated);
                if (skipped > 0) msg += " · " + Loc.F("{0} giochi non presenti su questo PC", skipped);
                if (errors.Count > 0) msg += " · " + Loc.F("{0} file non letti: {1}", errors.Count, string.Join("; ", errors.Take(2)));
                Status.Text = msg;
            }
            catch (Exception ex) { Status.Text = Loc.F("Ripristino del backup non riuscito: {0}", ex.Message); }
            finally { importDoc = null; }
        }
    }
}
