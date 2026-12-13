using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using Windows.Storage;

namespace GameShelf.Widget
{
    /// <summary>
    /// Copertine con cache su disco. Ordine di ricerca per ogni gioco e formato:
    /// scelta manuale dell'utente → CDN di Steam (solo giochi Steam) → SteamGridDB (se c'è la chiave).
    /// </summary>
    static class Covers
    {
        static readonly HttpClient http = new HttpClient();
        static readonly SemaphoreSlim gate = new SemaphoreSlim(3, 3); // niente raffiche verso le API
        static readonly TimeSpan MissTtl = TimeSpan.FromDays(3);

        static async Task<StorageFolder> FolderAsync() =>
            await ApplicationData.Current.LocalFolder.CreateFolderAsync("covers", CreationCollisionOption.OpenIfExists);

        static string FileName(Game g, string format) => Store.Safe(g.Id) + "_" + format + ".img";

        static async Task<byte[]> DownloadAsync(string url)
        {
            try
            {
                var bytes = await http.GetByteArrayAsync(url);
                return bytes.Length > 1000 ? bytes : null;
            }
            catch { return null; }
        }

        static async Task<StorageFile> SaveAsync(StorageFolder folder, string name, byte[] bytes)
        {
            var f = await folder.CreateFileAsync(name, CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteBytesAsync(f, bytes);
            return f;
        }

        // Epic: dal link di avvio ricavo namespace e ID dell'oggetto; il catalogo Epic restituisce titolo e immagini ufficiali
        static async Task<Newtonsoft.Json.Linq.JObject> EpicOfferAsync(Game g, bool requireItemMatch)
        {
            try
            {
                var m = System.Text.RegularExpressions.Regex.Match(g.Target ?? "", @"apps/([^:%]+)(?:%3A|:)([^:%]+)(?:%3A|:)");
                if (!m.Success) return null;
                string ns = m.Groups[1].Value, item = m.Groups[2].Value;

                var body = Newtonsoft.Json.JsonConvert.SerializeObject(new
                {
                    query = "query($ns:String!){Catalog{catalogOffers(namespace:$ns,params:{count:40}){elements{title id keyImages{type url} items{id}}}}}",
                    variables = new { ns }
                });
                using (var resp = await http.PostAsync("https://graphql.epicgames.com/graphql",
                           new StringContent(body, System.Text.Encoding.UTF8, "application/json")))
                {
                    if (!resp.IsSuccessStatusCode) return null;
                    var json = Newtonsoft.Json.Linq.JObject.Parse(await resp.Content.ReadAsStringAsync());
                    var elements = json["data"]?["Catalog"]?["catalogOffers"]?["elements"] as Newtonsoft.Json.Linq.JArray;
                    if (elements == null || elements.Count == 0) return null;
                    var exact = elements.FirstOrDefault(e => (e["items"] as Newtonsoft.Json.Linq.JArray)?.Any(i => (string)i["id"] == item) == true);
                    if (exact != null) return (Newtonsoft.Json.Linq.JObject)exact;
                    return requireItemMatch ? null : (Newtonsoft.Json.Linq.JObject)elements[0];
                }
            }
            catch { return null; }
        }

        /// <summary>Titolo ufficiale di un gioco Epic (solo se l'offerta corrisponde esattamente all'ID del gioco).</summary>
        public static async Task<string> EpicTitleAsync(Game g)
        {
            var offer = await EpicOfferAsync(g, true);
            var t = (string)offer?["title"];
            return string.IsNullOrWhiteSpace(t) ? null : t.Trim();
        }

        static async Task<string> EpicCoverAsync(Game g, string format)
        {
            var offer = await EpicOfferAsync(g, false);
            if (offer == null) return null;
            string find(params string[] types)
            {
                foreach (var t in types)
                {
                    var url = (offer["keyImages"] as Newtonsoft.Json.Linq.JArray)?.FirstOrDefault(k => (string)k["type"] == t)?["url"];
                    if (url != null) return (string)url;
                }
                return null;
            }
            return format == "horizontal"
                ? find("OfferImageWide", "DieselStoreFrontWide", "featuredMedia", "Thumbnail")
                : find("OfferImageTall", "DieselStoreFrontTall", "Thumbnail");
        }

        static async Task<string> GogCoverAsync(string productId, string format)
        {
            try
            {
                var json = Newtonsoft.Json.Linq.JObject.Parse(await http.GetStringAsync("https://api.gog.com/v2/games/" + productId + "?locale=en-US"));
                var links = json["_links"];
                string pick(params string[] names)
                {
                    foreach (var n in names)
                    {
                        var href = (string)links?[n]?["href"];
                        if (!string.IsNullOrEmpty(href) && !href.Contains("{")) return href;
                    }
                    return null;
                }
                return format == "horizontal" ? pick("galaxyBackgroundImage", "logo", "boxArtImage") : pick("boxArtImage", "galaxyBackgroundImage");
            }
            catch { return null; }
        }

        public static async Task<StorageFile> GetAsync(Game g, string format, UserData user)
        {
            var folder = await FolderAsync();
            var name = FileName(g, format);

            if (await folder.TryGetItemAsync(name) is StorageFile cached) return cached;

            var miss = await folder.TryGetItemAsync(name + ".m4") as StorageFile;
            if (miss != null && DateTimeOffset.Now - (await miss.GetBasicPropertiesAsync()).DateModified < MissTtl)
                return null;

            await gate.WaitAsync();
            try
            {
                var urls = new List<string>();
                if (user.CoverOverride.TryGetValue(g.Id + "|" + format, out var chosen)) urls.Add(chosen);

                // Epic: copertina dal catalogo, tramite namespace e ID
                if (g.Id.StartsWith("epic:"))
                {
                    var epicUrl = await EpicCoverAsync(g, format);
                    if (epicUrl != null) urls.Add(epicUrl);
                }

                // GOG: copertina dall'ID del gioco (nessun nome da indovinare)
                if (g.Id.StartsWith("gog:"))
                {
                    var gogUrl = await GogCoverAsync(g.Id.Substring(4), format);
                    if (gogUrl != null) urls.Add(gogUrl);
                }

                // Steam: CDN diretta. Per gli altri client provo a riconoscere lo stesso gioco nel negozio Steam (solo nome identico).
                int appid = 0;
                if (g.Id.StartsWith("steam:")) int.TryParse(g.Id.Substring(6), out appid);
                else appid = await SteamStore.MatchExactAsync(g.Name);

                // (il quadrato non ha una copertina Steam propria: si ritaglia quella verticale, poi la capsule orizzontale)
                if (appid > 0) urls.AddRange(await SteamStore.CoverUrlsAsync(appid, format));

                foreach (var url in urls)
                {
                    var bytes = await DownloadAsync(url);
                    if (bytes != null) return await SaveAsync(folder, name, bytes);
                }

                if (!string.IsNullOrWhiteSpace(user.SgdbKey))
                {
                    var found = await SteamGridDb.GridsAsync(user.SgdbKey, g, format, 3);
                    foreach (var img in found)
                    {
                        var bytes = await DownloadAsync(img.Url);
                        if (bytes != null) return await SaveAsync(folder, name, bytes);
                    }
                }

                await folder.CreateFileAsync(name + ".m4", CreationCollisionOption.ReplaceExisting);
                return null;
            }
            catch { return null; }
            finally { gate.Release(); }
        }

        /// <summary>Imposta (url) o rimuove (null) la copertina scelta a mano per un gioco e formato.</summary>
        public static async Task SetOverrideAsync(Game g, string format, UserData user, string url)
        {
            var key = g.Id + "|" + format;
            if (url == null) user.CoverOverride.Remove(key); else user.CoverOverride[key] = url;

            var folder = await FolderAsync();
            var name = FileName(g, format);
            foreach (var n in new[] { name, name + ".m4" })
                if (await folder.TryGetItemAsync(n) is StorageFile f) await f.DeleteAsync();
        }

        /// <summary>Usa un'immagine presa dal PC (già ridimensionata dal helper) come copertina.</summary>
        public static async Task SetLocalAsync(Game g, string format, UserData user, byte[] bytes)
        {
            await SetOverrideAsync(g, format, user, null); // toglie scelte online e cache precedenti
            var folder = await FolderAsync();
            await SaveAsync(folder, FileName(g, format), bytes);
        }

        static async Task<StorageFolder> IconsFolderAsync() =>
            await ApplicationData.Current.LocalFolder.CreateFolderAsync("icons", CreationCollisionOption.OpenIfExists);

        /// <summary>Cancella tutte le copertine e le icone salvate (verranno riscaricate quando servono).</summary>
        public static async Task ClearAllAsync()
        {
            try
            {
                foreach (var folder in new[] { await FolderAsync(), await IconsFolderAsync() })
                    foreach (var f in await folder.GetFilesAsync()) await f.DeleteAsync();
            }
            catch { }
        }

        /// <summary>Cancella copertine e icone dei giochi che non esistono più (solo per le sorgenti attive).</summary>
        public static async Task PruneAsync(IEnumerable<string> keepIds, Func<string, bool> sourceOn)
        {
            try
            {
                var keep = new HashSet<string>(keepIds.Select(Store.Safe));
                bool stale(string safeId) => !keep.Contains(safeId) && sourceOn(safeId.Split('_')[0]);

                foreach (var f in await (await FolderAsync()).GetFilesAsync())
                {
                    var m = System.Text.RegularExpressions.Regex.Match(f.Name, @"^(.+)_(vertical|horizontal|square)\.img(\.m4)?$");
                    if (m.Success && stale(m.Groups[1].Value)) await f.DeleteAsync();
                }
                foreach (var f in await (await IconsFolderAsync()).GetFilesAsync())
                {
                    var id = System.IO.Path.GetFileNameWithoutExtension(f.Name);
                    if (stale(id)) await f.DeleteAsync();
                }
            }
            catch { }
        }

        /// <summary>Elimina le copertine verticali e quadrate in cache (scaricate con indirizzi vecchi, spesso ritagliate).</summary>
        public static async Task PurgePortraitsAsync()
        {
            try
            {
                var folder = await FolderAsync();
                foreach (var f in (await folder.GetFilesAsync()).Where(x => x.Name.EndsWith("_vertical.img") || x.Name.EndsWith("_square.img") || x.Name.EndsWith(".m4")))
                    await f.DeleteAsync();
            }
            catch { }
        }

        /// <summary>Dimentica i "non trovata" (dopo aver inserito la chiave o aggiornato la libreria).</summary>
        public static async Task ClearMissesAsync()
        {
            try
            {
                var folder = await FolderAsync();
                foreach (var f in (await folder.GetFilesAsync()).Where(x => x.Name.EndsWith(".m4")))
                    await f.DeleteAsync();
            }
            catch { }
        }
    }
}
