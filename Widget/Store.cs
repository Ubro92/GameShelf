using System;
using System.Linq;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Windows.Storage;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace GameShelf.Widget
{
    /// <summary>Persistenza in LocalFolder: cache giochi, dati utente, icone.</summary>
    static class Store
    {
        static StorageFolder Folder => ApplicationData.Current.LocalFolder;

        public static async Task<T> LoadAsync<T>(string name) where T : new()
        {
            try
            {
                var f = await Folder.TryGetItemAsync(name) as StorageFile;
                if (f == null) return new T();
                return JsonConvert.DeserializeObject<T>(await FileIO.ReadTextAsync(f)) ?? new T();
            }
            catch { return new T(); }
        }

        public static async Task SaveAsync(string name, object data)
        {
            try
            {
                var f = await Folder.CreateFileAsync(name, CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteTextAsync(f, JsonConvert.SerializeObject(data));
            }
            catch { }
        }

        public static async Task SaveGifAsync(string id, byte[] bytes)
        {
            var dir = await Folder.CreateFolderAsync("gifs", CreationCollisionOption.OpenIfExists);
            var f = await dir.CreateFileAsync(Safe(id) + ".gif", CreationCollisionOption.ReplaceExisting);
            await FileIO.WriteBytesAsync(f, bytes);
        }

        public static async Task DeleteGifAsync(string id)
        {
            try
            {
                var dir = await Folder.CreateFolderAsync("gifs", CreationCollisionOption.OpenIfExists);
                if (await dir.TryGetItemAsync(Safe(id) + ".gif") is StorageFile f) await f.DeleteAsync();
            }
            catch { }
        }

        public static string Safe(string id) =>
            string.Concat((id ?? "").Select(c => char.IsLetterOrDigit(c) ? c : '_'));

        /// <summary>Icona estratta dall'exe tramite helper, con cache su disco.</summary>
        /// <summary>Icone dei client (Steam, Epic, GOG, Ubisoft, EA) lette dagli eseguibili installati sul PC; salvate in cache.</summary>
        public static async Task LoadClientIconsAsync(bool askHelper)
        {
            var dir = await Folder.CreateFolderAsync("clients", CreationCollisionOption.OpenIfExists);
            var sources = new[] { "steam", "epic", "gog", "ubisoft", "ea" };

            if (askHelper)
            {
                try
                {
                    var r = await HelperBridge.SendAsync(new { cmd = "clients" });
                    if (r["icons"] is Newtonsoft.Json.Linq.JObject icons)
                        foreach (var p in icons.Properties())
                        {
                            var f = await dir.CreateFileAsync(p.Name + ".png", CreationCollisionOption.ReplaceExisting);
                            await FileIO.WriteBytesAsync(f, Convert.FromBase64String((string)p.Value));
                        }
                }
                catch { }
            }

            foreach (var src in sources)
                if (await dir.TryGetItemAsync(src + ".png") is StorageFile) ViewState.ClientIcons.Add(src);
        }

        public static async Task<ImageSource> IconAsync(Game g)
        {
            var dir = await Folder.CreateFolderAsync("icons", CreationCollisionOption.OpenIfExists);
            var safe = Safe(g.Id) + ".png";

            var file = await dir.TryGetItemAsync(safe) as StorageFile;
            if (file == null)
            {
                var r = await HelperBridge.SendAsync(new { cmd = "icon", path = g.IconPath });
                var b64 = (string)r["png"];
                if (string.IsNullOrEmpty(b64)) return null;
                file = await dir.CreateFileAsync(safe, CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteBytesAsync(file, Convert.FromBase64String(b64));
            }

            using (var stream = await file.OpenReadAsync())
            {
                var bmp = new BitmapImage();
                await bmp.SetSourceAsync(stream);
                return bmp;
            }
        }
    }
}
