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
        async Task RescanAsync()
        {
            if (scanning) return;
            scanning = true;
            Busy.IsActive = true;
            Status.Text = Loc.T("Scansione in corso…");

            var found = new List<Game>();
            var errors = new List<string>();

            var helperSources = new[] { "steam", "epic", "gog", "ubisoft", "ea" }.Where(On).ToArray();
            if (helperSources.Length > 0)
            {
                try
                {
                    var r = await HelperBridge.SendAsync(new { cmd = "scan", sources = helperSources });
                    if (r["error"] != null) throw new Exception((string)r["error"]);
                    found.AddRange(r["games"].ToObject<List<Game>>());
                    lastDiag = r["diag"]?.ToObject<List<string>>() ?? new List<string>();
                    lastScanFailed = false;
                }
                catch (Exception ex)
                {
                    lastScanFailed = true;
                    lastDiag = new List<string> { Loc.F("helper non raggiungibile: {0}", ex.Message) };
                    errors.Add("helper: " + ex.Message);
                    found.AddRange(cache.Where(g => g.Source != "xbox")); // tieni la cache precedente
                }
            }

            if (On("xbox"))
            {
                try { found.AddRange(await XboxScanner.ScanAsync()); }
                catch (Exception ex)
                {
                    errors.Add("xbox: " + ex.Message);
                    found.AddRange(cache.Where(g => g.Source == "xbox"));
                }
            }

            // Epic: dove il nome viene solo dalla cartella chiedo il titolo ufficiale al catalogo (una volta, poi resta salvato)
            bool titlesChanged = false;
            foreach (var g in found.Where(x => x.Source == "epic" && x.GuessedName))
            {
                if (!user.Titles.TryGetValue(g.Id, out var title))
                {
                    title = await Covers.EpicTitleAsync(g);
                    if (title != null) { user.Titles[g.Id] = title; titlesChanged = true; }
                }
                if (!string.IsNullOrEmpty(title)) g.Name = title;
            }
            if (titlesChanged) await SaveUser();

            cache = found;
            await Store.SaveAsync("games.json", found);

            // Giochi disinstallati o rimossi: via anche le loro copertine e icone in cache
            if (errors.Count == 0 && !lastScanFailed)
            {
                var keep = found.Select(g => g.Id).Concat(user.Manual.Select(g => g.Id)).ToList();
                await Covers.PruneAsync(keep, src => src == "manual" || On(src));
                bool Gone(string id) => !keep.Contains(id) && (id.StartsWith("manual:") || On(id.Split(':')[0]));
                var stale = user.Gifs.Concat(user.GifPaths.Keys).Concat(user.CoverPaths.Keys).Concat(user.GifOff).Concat(user.IconMode.Keys).Concat(user.NameShown).Concat(user.FxFlip)
                    .Select(k => k.Split('|')[0]).Distinct().Where(Gone).ToList();
                foreach (var id in stale) await ForgetCustomAsync(id);
                var staleFx = user.Effects.Keys.Where(Gone).ToList();
                foreach (var id in staleFx) user.Effects.Remove(id);
                if (stale.Count > 0 || staleFx.Count > 0) await SaveUser();
            }

            scanning = false;
            Busy.IsActive = false;
            Rebuild();
            Status.Text = errors.Count > 0 ? string.Join("; ", errors) : "";

            // Al primo avvio l'helper può metterci un po': riprovo da solo
            if (lastScanFailed && ++scanRetries <= 5)
            {
                Status.Text = Loc.T("Avvio del servizio di scansione…");
                await Task.Delay(1500);
                await RescanAsync();
            }
            else if (!lastScanFailed) scanRetries = 0;
        }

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
            vms.Clear();
            Rebuild();
            Rebuild();
            Status.Text = Loc.T("Cache svuotata");
        }

        async void Refresh_Click(object s, RoutedEventArgs e)
        {
            await Covers.ClearMissesAsync();
            vms.Clear(); // riprova anche le copertine mancanti
            await RescanAsync();
        }
    }
}
