using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;

namespace GameShelf.Widget
{
    public class GridImage
    {
        public string Url;
        public string Thumb;
        public int Width, Height;
        public string Game; // nome del gioco a cui appartiene (se la ricerca ne ha trovati più d'uno)
    }

    /// <summary>Client minimale per l'API v2 di steamgriddb.com (serve una chiave API gratuita).</summary>
    static class SteamGridDb
    {
        static readonly HttpClient http = CreateClient();
        const string Base = "https://www.steamgriddb.com/api/v2/";

        static HttpClient CreateClient()
        {
            var c = new HttpClient();
            c.DefaultRequestHeaders.UserAgent.ParseAdd("GameShelf/1.0");
            return c;
        }

        /// <summary>Ultimo errore leggibile (es. "chiave non valida"), per mostrarlo all'utente.</summary>
        public static string LastError;

        // Dimensioni che SteamGridDB offre per ciascun formato
        static string Dims(string format)
        {
            switch (format)
            {
                case "horizontal": return "460x215,920x430";
                case "square": return "512x512,1024x1024";
                default: return "600x900,342x482,660x930";
            }
        }

        static async Task<JObject> GetAsync(string key, string relative)
        {
            LastError = null;
            try
            {
                using (var req = new HttpRequestMessage(HttpMethod.Get, Base + relative))
                {
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
                    using (var resp = await http.SendAsync(req))
                    {
                        if (!resp.IsSuccessStatusCode)
                        {
                            LastError = (int)resp.StatusCode == 401 || (int)resp.StatusCode == 403
                                ? "chiave API non valida"
                                : "errore " + (int)resp.StatusCode;
                            return null;
                        }
                        return JObject.Parse(await resp.Content.ReadAsStringAsync());
                    }
                }
            }
            catch (Exception ex) { LastError = "rete: " + ex.Message; return null; }
        }

        /// <summary>true se la chiave viene accettata dal server.</summary>
        public static async Task<bool> ValidateAsync(string key)
        {
            var json = await GetAsync(key, "search/autocomplete/test");
            return json != null && LastError == null;
        }

        static List<GridImage> Parse(JObject json, int max, string game = null)
        {
            var list = new List<GridImage>();
            var data = json?["data"] as JArray;
            if (data == null) return list;
            foreach (var x in data.Take(max))
            {
                var url = (string)x["url"];
                if (string.IsNullOrEmpty(url)) continue;
                list.Add(new GridImage { Url = url, Thumb = (string)x["thumb"] ?? url, Game = game, Width = (int?)x["width"] ?? 0, Height = (int?)x["height"] ?? 0 });
            }
            return list;
        }

        // proporzioni accettate per formato (larghezza / altezza)
        static bool RatioOk(GridImage x, string format)
        {
            if (x.Width <= 0 || x.Height <= 0) return true; // senza misure non si scarta
            double r = (double)x.Width / x.Height;
            return format == "horizontal" ? r > 1.8 && r < 2.5 : format == "square" ? r > 0.9 && r < 1.1 : r > 0.55 && r < 0.8;
        }

        /// <summary>Quanti giochi ha trovato l'ultima ricerca (per spiegare un elenco corto).</summary>
        public static string LastInfo;

        /// <summary>Copertine del formato richiesto (statiche, con le proporzioni del formato). page: 0 = prima pagina, poi 1, 2...</summary>
        public static async Task<List<GridImage>> GridsAsync(string key, Game g, string format, int max, int page = 0)
        {
            string tail = "&types=static&nsfw=false&humor=false" + (page > 0 ? "&page=" + page : "");
            string withDims = "?dimensions=" + Dims(format) + tail, noDims = "?" + tail.TrimStart('&');
            var all = new List<GridImage>();
            int nGames = 0;

            async Task<List<GridImage>> Fetch(string path, string game)
            {
                var a = Parse(await GetAsync(key, path + withDims), max, game);
                // pochi risultati con il filtro delle dimensioni: provo senza e scelgo io per proporzioni
                if (a.Count < 8 && LastError == null)
                {
                    var b = Parse(await GetAsync(key, path + noDims), max, game).Where(x => RatioOk(x, format));
                    a.AddRange(b.Where(x => a.All(y => y.Url != x.Url)));
                }
                return a;
            }

            // Giochi Steam: ricerca diretta per appid
            if (g.Id != null && g.Id.StartsWith("steam:"))
            {
                var bySteam = await Fetch("grids/steam/" + g.Id.Substring(6), null);
                if (bySteam.Count > 0) { LastInfo = "Steam appid"; return bySteam.Take(max).ToList(); }
            }

            // Gli altri (o appid sconosciuto): ricerca per nome; i primi giochi trovati, ognuno con le sue copertine
            var search = await GetAsync(key, "search/autocomplete/" + Uri.EscapeDataString(g.Name ?? ""));
            var games = (search?["data"] as JArray)?.Take(3).ToList() ?? new List<JToken>();
            foreach (var hit in games)
            {
                var id = hit["id"];
                if (id == null) continue;
                nGames++;
                all.AddRange(await Fetch("grids/game/" + (long)id, games.Count > 1 ? (string)hit["name"] : null));
                if (all.Count >= max) break;
            }
            LastInfo = nGames + " giochi";
            return all.Take(max).ToList();
        }
    }
}
