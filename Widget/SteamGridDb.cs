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

        static List<GridImage> Parse(JObject json, int max)
        {
            var list = new List<GridImage>();
            var data = json?["data"] as JArray;
            if (data == null) return list;
            foreach (var x in data.Take(max))
            {
                var url = (string)x["url"];
                if (string.IsNullOrEmpty(url)) continue;
                list.Add(new GridImage { Url = url, Thumb = (string)x["thumb"] ?? url });
            }
            return list;
        }

        public static async Task<List<GridImage>> GridsAsync(string key, Game g, string format, int max)
        {
            var query = "?dimensions=" + Dims(format) + "&types=static&nsfw=false&humor=false";

            // Giochi Steam: ricerca diretta per appid
            if (g.Id != null && g.Id.StartsWith("steam:"))
            {
                var bySteam = Parse(await GetAsync(key, "grids/steam/" + g.Id.Substring(6) + query), max);
                if (bySteam.Count > 0) return bySteam;
            }

            // Gli altri (o appid sconosciuto): ricerca per nome
            var search = await GetAsync(key, "search/autocomplete/" + Uri.EscapeDataString(g.Name ?? ""));
            var first = (search?["data"] as JArray)?.FirstOrDefault();
            var id = first?["id"];
            if (id == null) return new List<GridImage>();
            return Parse(await GetAsync(key, "grids/game/" + (long)id + query), max);
        }
    }
}
