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

        // ----------------------------------------------------------- avvio gioco
        async void Shelf_ItemClick(object s, ItemClickEventArgs e) => await LaunchAsync((GameVM)e.ClickedItem);

        async Task LaunchAsync(GameVM vm)
        {
            var g = vm.G;
            Status.Text = Loc.F("Avvio di {0}…", g.Name);
            try
            {
                if (g.Kind == "xbox")
                    await XboxScanner.LaunchAsync(g.Target);
                else
                {
                    var r = await HelperBridge.SendAsync(new { cmd = "launch", kind = g.Kind, target = g.Target, args = g.Args, workDir = g.WorkDir });
                    if (r["error"] != null) throw new Exception((string)r["error"]);
                }
                user.Recent[g.Id] = DateTime.UtcNow.Ticks;
                await SaveUser();
                Status.Text = Loc.F("{0} avviato", g.Name);
            }
            catch (Exception ex)
            {
                Status.Text = Loc.F("Impossibile avviare {0}: {1}", g.Name, ex.Message);
            }
        }

        List<string> GifKeysOf(string id) => user.Gifs.Where(k => k == id || k.StartsWith(id + "|")).ToList();

        static bool KeyOf(string key, string id) => key == id || key.StartsWith(id + "|");

        async Task RemoveGifsAsync(string id)
        {
            foreach (var k in GifKeysOf(id)) { user.Gifs.Remove(k); await Store.DeleteGifAsync(k); }
            foreach (var k in user.GifPaths.Keys.Where(x => KeyOf(x, id)).ToList()) user.GifPaths.Remove(k);
            user.GifOff.Remove(id);
        }

        /// <summary>Un gioco rimosso porta via anche le sue personalizzazioni.</summary>
        async Task ForgetCustomAsync(string id)
        {
            await RemoveGifsAsync(id);
            foreach (var k in user.CoverPaths.Keys.Where(x => KeyOf(x, id)).ToList()) user.CoverPaths.Remove(k);
            user.IconMode.Remove(id); user.IconFile.Remove(id);
            user.NameShown.Remove(id); user.FxFlip.Remove(id); user.FxLevel.Remove(id); user.FxOpt.Remove(id);
            await Store.DeleteBadgeIconAsync(id);
        }

        async Task SetGifEnabledAsync(string id, bool on)
        {
            if (on) user.GifOff.Remove(id); else user.GifOff.Add(id);
            await SaveUser();
            vms.Remove(id);
            Rebuild();
        }

        /// <summary>Finestra di sistema per scegliere un file (la Game Bar si nasconde); restituisce il percorso o null.</summary>
        async Task<string> BrowsePathAsync(string kind)
        {
            try
            {
                await HideBarForDialogAsync();
                var r = await HelperBridge.SendAsync(new { cmd = "pick" + kind + "path" }); // image | gif | icon | exe
                return (string)r["data"];
            }
            catch (Exception ex) { Status.Text = ex.Message; return null; }
        }

        static bool IsUrl(string t) => Regex.IsMatch((t ?? "").Trim(), @"^[a-zA-Z][a-zA-Z0-9+.\-]+://");

        static readonly (string Tag, string Name)[] IconClients =
            { ("steam", "Steam"), ("epic", "Epic Games"), ("gog", "GOG"), ("ubisoft", "Ubisoft Connect"), ("ea", "EA app"), ("rockstar", "Rockstar Games") };

        /// <summary>Legge un'immagine dal percorso (tramite l'helper) e la salva come copertina di quel formato.</summary>
        async Task<bool> ApplyLocalCoverAsync(Game g, string format, string file, List<string> errors)
        {
            var r = await HelperBridge.SendAsync(new { cmd = "readimage", path = file });
            var b64 = (string)r["data"];
            if (string.IsNullOrEmpty(b64)) { errors.Add((string)r["error"] ?? file); return false; }
            await Covers.SetLocalAsync(g, format, user, Convert.FromBase64String(b64));
            return true;
        }

        /// <summary>Legge una GIF dal percorso (tramite l'helper) e la salva con la chiave "id" o "id|formato".</summary>
        async Task<bool> ApplyGifAsync(string key, string file, List<string> errors)
        {
            var r = await HelperBridge.SendAsync(new { cmd = "readgif", path = file });
            var b64 = (string)r["data"];
            if (string.IsNullOrEmpty(b64)) { errors.Add((string)r["error"] ?? file); return false; }
            await Store.SaveGifAsync(key, Convert.FromBase64String(b64));
            user.Gifs.Add(key);
            return true;
        }
    }
}
