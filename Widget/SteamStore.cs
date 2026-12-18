using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace GameShelf.Widget
{
    public class SteamHit
    {
        public int Id;
        public string Name;
    }

    /// <summary>Ricerca manuale sul negozio Steam (senza chiave) e URL delle copertine sulla CDN.</summary>
    static class SteamStore
    {
        static readonly HttpClient http = CreateClient();

        static HttpClient CreateClient()
        {
            var c = new HttpClient();
            c.DefaultRequestHeaders.UserAgent.ParseAdd("GameShelf/1.0");
            return c;
        }

        public static string CoverUrl(int appid, string format)
        {
            var kind = format == "horizontal" ? "header.jpg" : "library_600x900.jpg"; // per il quadrato si ritaglia quella verticale
            return "https://cdn.cloudflare.steamstatic.com/steam/apps/" + appid + "/" + kind;
        }

        static readonly Dictionary<int, string> assetDirs = new Dictionary<int, string>();

        /// <summary>Cartella degli asset del gioco: per i titoli recenti contiene un hash e le vecchie URL della CDN non esistono.</summary>
        static async Task<string> AssetDirAsync(int appid)
        {
            lock (assetDirs) if (assetDirs.TryGetValue(appid, out var known)) return known;
            try
            {
                var json = JObject.Parse(await http.GetStringAsync("https://store.steampowered.com/api/appdetails?appids=" + appid + "&filters=basic&l=english"));
                var header = (string)json[appid.ToString()]?["data"]?["header_image"];
                if (string.IsNullOrEmpty(header)) return null;
                header = header.Split('?')[0];
                var dir = header.Substring(0, header.LastIndexOf('/') + 1);
                lock (assetDirs) assetDirs[appid] = dir;
                return dir;
            }
            catch { return null; }
        }

        const string AssetBase = "https://shared.fastly.steamstatic.com/store_item_assets/";
        static readonly Dictionary<int, List<string>> portraits = new Dictionary<int, List<string>>();

        /// <summary>
        /// Copertina verticale dei titoli recenti: ogni immagine ha una sua cartella con hash (diversa da quella dell'header),
        /// quindi l'indirizzo si chiede al negozio; in mancanza si cerca nella pagina del gioco.
        /// </summary>
        static async Task<List<string>> PortraitUrlsAsync(int appid)
        {
            lock (portraits) if (portraits.TryGetValue(appid, out var known)) return known;
            var urls = new List<string>();
            try
            {
                var input = "{\"ids\":[{\"appid\":" + appid + "}],\"context\":{\"language\":\"english\",\"country_code\":\"US\"},\"data_request\":{\"include_assets\":true}}";
                var json = JObject.Parse(await http.GetStringAsync("https://api.steampowered.com/IStoreBrowseService/GetItems/v1?input_json=" + Uri.EscapeDataString(input)));
                var assets = json["response"]?["store_items"]?[0]?["assets"];
                var format = (string)assets?["asset_url_format"];
                foreach (var key in new[] { "library_capsule", "library_capsule_2x" })
                {
                    var file = (string)assets?[key];
                    if (string.IsNullOrEmpty(file)) continue;
                    var path = string.IsNullOrEmpty(format)
                        ? "steam/apps/" + appid + "/" + file
                        : System.Text.RegularExpressions.Regex.Replace(format, @"\$\{FILENAME\}", file, System.Text.RegularExpressions.RegexOptions.IgnoreCase)
                            .Replace("${appid}", appid.ToString()).Replace("${APPID}", appid.ToString());
                    urls.Add(AssetBase + path.Split('?')[0]);
                }
            }
            catch { }

            if (urls.Count == 0)
            {
                try
                {
                    var req = new HttpRequestMessage(HttpMethod.Get, "https://store.steampowered.com/app/" + appid + "/?l=english");
                    req.Headers.Add("Cookie", "birthtime=0; lastagecheckage=1-January-1990; wants_mature_content=1");
                    using (var resp = await http.SendAsync(req))
                    {
                        var html = await resp.Content.ReadAsStringAsync();
                        var m = System.Text.RegularExpressions.Regex.Match(html, "/apps/" + appid + "/([0-9a-f]{40})/library_600x900(?:_2x)?\\.jpg");
                        if (m.Success)
                        {
                            urls.Add(AssetBase + "steam/apps/" + appid + "/" + m.Groups[1].Value + "/library_600x900.jpg");
                            urls.Add(AssetBase + "steam/apps/" + appid + "/" + m.Groups[1].Value + "/library_600x900_2x.jpg");
                        }
                    }
                }
                catch { }
            }
            if (urls.Count > 0) lock (portraits) portraits[appid] = urls;
            return urls;
        }

        /// <summary>Indirizzi possibili della copertina, dal migliore al ripiego.</summary>
        public static async Task<List<string>> CoverUrlsAsync(int appid, string format)
        {
            var list = new List<string>();
            if (format == "horizontal")
            {
                var dir = await AssetDirAsync(appid);
                if (dir != null) list.Add(dir + "header.jpg");
                list.Add(CoverUrl(appid, "horizontal"));
            }
            else
            {
                list.AddRange(await PortraitUrlsAsync(appid));
                list.Add(CoverUrl(appid, "vertical"));
                list.Add(CoverUrl(appid, "horizontal")); // ultimo ripiego (verrà ritagliata)
            }
            return list.Distinct().ToList();
        }

        /// <summary>Primo indirizzo che esiste davvero (evita le miniature nere nella ricerca manuale).</summary>
        public static async Task<string> FirstExistingAsync(IEnumerable<string> urls)
        {
            foreach (var u in urls)
            {
                try
                {
                    using (var r = await http.SendAsync(new HttpRequestMessage(HttpMethod.Head, u)))
                        if (r.IsSuccessStatusCode) return u;
                }
                catch { }
            }
            return null;
        }

        static string Norm(string n) => new string((n ?? "").ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        // Toglie marchi, edizioni e sottotitoli che cambiano da un negozio all'altro
        static readonly System.Text.RegularExpressions.Regex Noise = new System.Text.RegularExpressions.Regex(
            @"[\u2122\u00AE\u00A9]|\((.*?)\)|\b(standard|deluxe|gold|ultimate|complete|definitive|premium|digital|game of the year|goty|enhanced|anniversary|director'?s cut|edition|collection|bundle|pc)\b",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase);

        public static string Clean(string name)
        {
            var c = Noise.Replace(name ?? "", " ");
            c = System.Text.RegularExpressions.Regex.Replace(c, @"\s+", " ").Trim(' ', '-', ':', '–');
            return c.Length == 0 ? (name ?? "") : c;
        }

        /// <summary>AppID Steam del gioco con lo stesso nome (ignorando marchi, edizioni e simboli), oppure 0.</summary>
        static readonly Dictionary<string, Task<int>> matchMemo = new Dictionary<string, Task<int>>();

        /// <summary>Con memoria per la sessione: la stessa ricerca non si ripete per ogni formato della copertina.</summary>
        public static Task<int> MatchExactAsync(string name)
        {
            lock (matchMemo)
            {
                if (!matchMemo.TryGetValue(name ?? "", out var t)) matchMemo[name ?? ""] = t = MatchExactCoreAsync(name);
                return t;
            }
        }

        static async Task<int> MatchExactCoreAsync(string name)
        {
            var clean = Clean(name);
            var want = Norm(clean);
            if (want.Length == 0) return 0;
            var plain = System.Text.RegularExpressions.Regex.Replace(clean, @"[^\p{L}\p{N}]+", " ").Trim();
            var hits = new List<SteamHit>();
            foreach (var q in new[] { clean, plain, name }.Distinct())
            {
                hits.AddRange(await SearchAsync(q));
                if (hits.Any(h => Norm(Clean(h.Name)) == want)) break;
            }

            SteamHit best = null; double bestScore = 0;
            foreach (var h in hits)
            {
                var got = Norm(Clean(h.Name));
                double score = got == want ? 1.0
                    : (got.StartsWith(want) || want.StartsWith(got)) ? (double)Math.Min(got.Length, want.Length) / Math.Max(got.Length, want.Length)
                    : 0;
                if (score > bestScore) { bestScore = score; best = h; }
            }
            return bestScore >= 0.7 ? best.Id : 0;
        }

        /// <summary>Cerca per nome oppure, se il testo è solo un numero, lo usa come App ID.</summary>
        public static async Task<List<SteamHit>> SearchAsync(string term)
        {
            term = (term ?? "").Trim();
            if (term.Length == 0) return new List<SteamHit>();
            if (int.TryParse(term, out var id)) return new List<SteamHit> { new SteamHit { Id = id, Name = "App ID " + id } };

            try
            {
                var url = "https://store.steampowered.com/api/storesearch/?term=" + Uri.EscapeDataString(term) + "&l=english&cc=us";
                var json = JObject.Parse(await http.GetStringAsync(url));
                return ((json["items"] as JArray) ?? new JArray())
                    .Where(x => (string)x["type"] == "app")
                    .Take(18)
                    .Select(x => new SteamHit { Id = (int)x["id"], Name = (string)x["name"] })
                    .ToList();
            }
            catch { return new List<SteamHit>(); }
        }
    }
}
