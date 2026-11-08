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

        /// <summary>Indirizzi possibili della copertina, dal migliore al ripiego.</summary>
        public static async Task<List<string>> CoverUrlsAsync(int appid, string format)
        {
            var dir = await AssetDirAsync(appid);
            var list = new List<string>();
            if (format == "horizontal")
            {
                if (dir != null) list.Add(dir + "header.jpg");
                list.Add(CoverUrl(appid, "horizontal"));
            }
            else
            {
                // titoli recenti: nella cartella con hash il file verticale si chiama library_capsule
                if (dir != null) { list.Add(dir + "library_capsule.jpg"); list.Add(dir + "library_600x900.jpg"); }
                list.Add(CoverUrl(appid, "vertical"));
                if (dir != null) list.Add(dir + "library_600x900_2x.jpg");
                if (dir != null) list.Add(dir + "header.jpg");
                list.Add(CoverUrl(appid, "horizontal"));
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
        public static async Task<int> MatchExactAsync(string name)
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
