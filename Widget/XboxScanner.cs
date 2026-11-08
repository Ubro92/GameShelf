using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Core;
using Windows.Foundation;
using Windows.Management.Deployment;
using Windows.UI.Xaml.Media;
using Windows.UI.Xaml.Media.Imaging;

namespace GameShelf.Widget
{
    /// <summary>Giochi Xbox / Microsoft Store: enumerati direttamente dal widget (capability packageQuery).</summary>
    static class XboxScanner
    {
        static readonly string[] IgnoredPrefixes = { "Microsoft.GamingApp", "Microsoft.Xbox", "Microsoft.GamingServices" };

        static bool LooksLikeGame(Package p)
        {
            var family = p.Id.FamilyName;
            if (IgnoredPrefixes.Any(x => family.StartsWith(x, StringComparison.OrdinalIgnoreCase))) return false;

            try
            {
                if (p.InstalledPath.IndexOf("XboxGames", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            }
            catch { }

            // I giochi GDK dipendono da Gaming Services
            return p.Dependencies.Any(d => d.Id.Name.Equals("Microsoft.GamingServices", StringComparison.OrdinalIgnoreCase));
        }

        public static Task<List<Game>> ScanAsync() => Task.Run(async () =>
        {
            var found = new List<Game>();
            foreach (var p in new PackageManager().FindPackagesForUser(""))
            {
                if (p.IsFramework || p.IsResourcePackage || p.IsBundle) continue;
                try
                {
                    if (!LooksLikeGame(p)) continue;
                    var entry = (await p.GetAppListEntriesAsync()).FirstOrDefault();
                    if (entry == null) continue;
                    found.Add(new Game
                    {
                        Id = "xbox:" + p.Id.FamilyName,
                        Name = entry.DisplayInfo.DisplayName,
                        Source = "xbox",
                        Kind = "xbox",
                        Target = p.Id.FamilyName
                    });
                }
                catch { }
            }
            return found;
        });

        static async Task<AppListEntry> EntryAsync(string familyName)
        {
            var pkg = new PackageManager().FindPackagesForUser("", familyName).FirstOrDefault();
            if (pkg == null) throw new InvalidOperationException("Pacchetto non trovato (disinstallato?)");
            return (await pkg.GetAppListEntriesAsync()).FirstOrDefault()
                   ?? throw new InvalidOperationException("Nessuna app avviabile nel pacchetto");
        }

        public static async Task LaunchAsync(string familyName)
        {
            var entry = await EntryAsync(familyName);
            if (!await entry.LaunchAsync()) throw new InvalidOperationException("Avvio rifiutato da Windows");
        }

        public static async Task<ImageSource> LogoAsync(string familyName)
        {
            var entry = await EntryAsync(familyName);
            using (var stream = await entry.DisplayInfo.GetLogo(new Size(128, 128)).OpenReadAsync())
            {
                var bmp = new BitmapImage();
                await bmp.SetSourceAsync(stream);
                return bmp;
            }
        }
    }
}
