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

        // ---------------------------------------------------- scansione
        // force: ricerca approfondita sui dischi anche se è stata fatta da poco (Aggiorna, cambio delle sorgenti)
        async Task RescanAsync(bool force = false)
        {
            if (scanning) return;
            scanning = true;
            Busy.IsActive = true;
            Status.Text = Loc.T("Scansione in corso…");
            var swTot = System.Diagnostics.Stopwatch.StartNew();

            var found = new List<Game>();
            var errors = new List<string>();
            var diagExtra = new List<string>();

            var helperSources = new[] { "steam", "epic", "gog", "ubisoft", "ea", "rockstar" }.Where(On).ToArray();
            var deepSources = helperSources.Where(x => x == "gog" || x == "ea").ToArray(); // gli unici che usano la ricerca sui dischi
            // la ricerca sui dischi è la parte lenta e di rado trova novità: una volta al giorno, o quando lo chiede l'utente
            bool needsDeep = deepSources.Length > 0 && (force || DateTime.UtcNow.Ticks - user.LastDeepScan > TimeSpan.FromHours(24).Ticks);

            // Xbox/Store parte subito, in parallelo con il helper
            var xboxTask = On("xbox") ? XboxScanner.ScanAsync() : null;

            // ---- fase 1: scansione veloce (registro e manifest, senza ricerca sui dischi) → la mostro subito
            // I giochi aggiunti a mano sono già in libreria (non servono scansioni). I client vanno dal più veloce al più lento, a gruppi:
            // dopo il primo gruppo la libreria è già aggiornata, il secondo (Ubisoft, EA: cartelle grandi, spesso su microSD) arriva dopo.
            bool verify = force || !user.LightScan;
            if (helperSources.Length > 0)
            {
                var diagAll = new List<string>();
                var groups = new[]
                {
                    helperSources.Where(x => x == "steam" || x == "epic" || x == "gog" || x == "rockstar").ToArray(),
                    helperSources.Where(x => x == "ubisoft" || x == "ea").ToArray()
                }.Where(x => x.Length > 0).ToList();
                try
                {
                    for (int gi = 0; gi < groups.Count; gi++)
                    {
                        var grp = groups[gi];
                        var swG = System.Diagnostics.Stopwatch.StartNew();
                        var r = await HelperBridge.SendAsync(new { cmd = "scan", sources = grp, deep = false, verify });
                        if (r["error"] != null) throw new Exception((string)r["error"]);
                        found.AddRange(r["games"].ToObject<List<Game>>());
                        diagAll.AddRange(r["diag"]?.ToObject<List<string>>() ?? new List<string>());
                        diagAll.Add("gruppo " + (gi + 1) + " (" + string.Join(", ", grp) + "): " + swG.ElapsedMilliseconds + " ms");
                        if (gi < groups.Count - 1)
                        {
                            // mostro subito quello che c'è; per i client non ancora letti vale la cache precedente
                            var rest = groups.Skip(gi + 1).SelectMany(x => x).ToArray();
                            var partial = found.Concat(cache.Where(g => rest.Contains(g.Source))).ToList();
                            ApplyKnownTitles(partial);
                            bool partChanged = !SameIds(partial, cache);
                            cache = partial;
                            if (!released && partChanged) Rebuild();
                            found = found.ToList();
                        }
                    }
                    lastDiag = diagAll;
                    lastScanFailed = false;
                    // i giochi trovati in passato solo con la ricerca sui dischi restano finché la fase 2 non li conferma o li scarta
                    if (deepSources.Length > 0)
                        found.AddRange(cache.Where(g => (g.Source == "gog" || g.Source == "ea") && On(g.Source) && found.All(f => f.Id != g.Id)));
                }
                catch (Exception ex)
                {
                    lastScanFailed = true;
                    lastDiag = new List<string> { Loc.F("helper non raggiungibile: {0}", ex.Message) };
                    errors.Add("helper: " + ex.Message);
                    found.AddRange(cache.Where(g => g.Source != "xbox")); // tieni la cache precedente
                    found = found.GroupBy(g => g.Id).Select(x => x.First()).ToList();
                }
            }

            if (xboxTask != null)
            {
                try { found.AddRange(await xboxTask); }
                catch (Exception ex)
                {
                    errors.Add("xbox: " + ex.Message);
                    found.AddRange(cache.Where(g => g.Source == "xbox"));
                }
            }

            ApplyKnownTitles(found);
            bool firstChanged = !SameIds(found, cache);
            cache = found;
            diagExtra.Add("fase 1 (veloce): " + swTot.ElapsedMilliseconds + " ms");
            if (!released && (firstChanged || items.Count == 0 || Shelf.ItemsSource == null)) Rebuild();
            lastDiag = lastDiag.Concat(diagExtra).ToList();

            // ---- fase 2: ricerca approfondita sui dischi, titoli Epic, pulizia: tutto a tessere già visibili
            if (!lastScanFailed && needsDeep)
            {
                Status.Text = Loc.T("Scansione in corso…");
                try
                {
                    var swD = System.Diagnostics.Stopwatch.StartNew();
                    var r = await HelperBridge.SendAsync(new { cmd = "scan", sources = deepSources, deep = true });
                    if (r["error"] != null) throw new Exception((string)r["error"]);
                    var deepGames = r["games"].ToObject<List<Game>>();
                    lastDiag.AddRange(r["diag"]?.ToObject<List<string>>() ?? new List<string>());
                    lastDiag.Add("fase 2 (approfondita): " + swD.ElapsedMilliseconds + " ms");
                    found = found.Where(g => !deepSources.Contains(g.Source)).Concat(deepGames).ToList();
                    user.LastDeepScan = DateTime.UtcNow.Ticks;
                    await SaveUser();
                }
                catch (Exception ex) { lastDiag.Add("fase 2: errore " + ex.Message); }
            }

            else if (deepSources.Length > 0 && !lastScanFailed) lastDiag.Add("fase 2 (ricerca sui dischi) saltata: ultima ricerca " + (user.LastDeepScan == 0 ? "mai" : new DateTime(user.LastDeepScan, DateTimeKind.Utc).ToLocalTime().ToString("g")));

            // Epic: dove il nome viene solo dalla cartella chiedo il titolo ufficiale al catalogo (una volta, poi resta salvato)
            bool titlesChanged = false;
            foreach (var g in found.Where(x => x.Source == "epic" && x.GuessedName))
            {
                if (!user.Titles.TryGetValue(g.Id, out var title))
                {
                    if (titleMisses.Contains(g.Id)) continue; // già provato senza successo in questa sessione
                    title = await Covers.EpicTitleAsync(g);
                    if (title != null) { user.Titles[g.Id] = title; titlesChanged = true; }
                    else titleMisses.Add(g.Id);
                }
                if (!string.IsNullOrEmpty(title)) g.Name = title;
            }
            if (titlesChanged) await SaveUser();
            ApplyKnownTitles(found);

            bool changed = titlesChanged || !SameIds(found, cache) || found.Any(g => cache.FirstOrDefault(c => c.Id == g.Id)?.Name != g.Name);
            cache = found;
            await Store.SaveAsync("games.json", found);

            // Giochi disinstallati o rimossi: via anche le loro copertine e icone in cache
            if (errors.Count == 0 && !lastScanFailed)
            {
                var keep = found.Select(g => g.Id).Concat(user.Manual.Select(g => g.Id)).ToList();
                await Covers.PruneAsync(keep, src => src == "manual" || On(src));
                bool Gone(string id) => !keep.Contains(id) && (id.StartsWith("manual:") || On(id.Split(':')[0]));
                var stale = user.Gifs.Concat(user.GifPaths.Keys).Concat(user.CoverPaths.Keys).Concat(user.GifOff).Concat(user.IconMode.Keys).Concat(user.NameShown).Concat(user.FxFlip).Concat(user.FxLevel.Keys).Concat(user.FxOpt.Keys)
                    .Select(k => k.Split('|')[0]).Distinct().Where(Gone).ToList();
                foreach (var id in stale) await ForgetCustomAsync(id);
                var staleFx = user.Effects.Keys.Where(Gone).ToList();
                foreach (var id in staleFx) user.Effects.Remove(id);
                if (stale.Count > 0 || staleFx.Count > 0) await SaveUser();
            }

            scanning = false;
            Busy.IsActive = false;
            lastDiag.Add("totale: " + swTot.ElapsedMilliseconds + " ms");
            if (changed && widgetVisible) Rebuild();
            Status.Text = errors.Count > 0 ? string.Join("; ", errors) : "";

            // Al primo avvio l'helper può metterci un po': riprovo da solo
            if (lastScanFailed && ++scanRetries <= 5)
            {
                Status.Text = Loc.T("Avvio del servizio di scansione…");
                await Task.Delay(1500);
                await RescanAsync(force);
            }
            else if (!lastScanFailed) scanRetries = 0;
        }

        readonly HashSet<string> titleMisses = new HashSet<string>();

        // Titoli Epic già noti (salvati in passato): applicati subito, senza rete
        void ApplyKnownTitles(List<Game> list)
        {
            foreach (var g in list)
                if (g.Source == "epic" && g.GuessedName && user.Titles.TryGetValue(g.Id, out var t) && !string.IsNullOrEmpty(t)) g.Name = t;
        }

        static bool SameIds(List<Game> a, List<Game> b)
            => a.Count == b.Count && a.Select(x => x.Id).OrderBy(x => x).SequenceEqual(b.Select(x => x.Id).OrderBy(x => x));

        /// <summary>
        /// Prima di una finestra di sistema (scelta file, salvataggio) nascondo la Game Bar, così la finestra non resta dietro o sopra
        /// la Game Bar ancora aperta e il widget non resta in attesa di una finestra che l'utente non vede.
        /// </summary>
        async Task HideBarForDialogAsync()
        {
            if (!windowActive) return;
            try { await HelperBridge.SendAsync(new { cmd = "closebar" }); } catch { }
            await Task.Delay(350);
        }

        async void DoClearCache()
        {
            await Covers.ClearAllAsync();
            // le copertine scelte da file stanno solo nella cache: dopo lo svuotamento si rileggono dai percorsi salvati in Avanzate
            var restoreErrors = new List<string>();
            foreach (var kv in user.CoverPaths.ToList())
            {
                var parts = kv.Key.Split('|');
                var game = parts.Length == 2 ? FindGame(parts[0]) : null;
                if (game == null || string.IsNullOrEmpty(kv.Value) || IsUrl(kv.Value)) continue; // gli indirizzi web si riscaricano da soli
                try { await ApplyLocalCoverAsync(game, parts[1], kv.Value, restoreErrors); } catch (Exception ex) { restoreErrors.Add(ex.Message); }
            }
            vms.Clear();
            Rebuild();
            Rebuild();
            Status.Text = restoreErrors.Count > 0 ? Loc.T("Cache svuotata") + " · " + string.Join(" · ", restoreErrors.Distinct().Take(3)) : Loc.T("Cache svuotata");
        }

        async void Refresh_Click(object s, RoutedEventArgs e)
        {
            await Covers.ClearMissesAsync();
            vms.Clear(); // riprova anche le copertine mancanti
            await RescanAsync(true);
        }
    }
}
