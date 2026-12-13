using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Microsoft.Win32;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GameShelf.Helper
{
    /// <summary>Stesso formato di GameShelf.Widget.Game (serializzato in JSON).</summary>
    public class Game
    {
        public string Id;        // es. "steam:620"
        public string Name;
        public string Source;    // steam | epic | gog | xbox | manual
        public string Kind;      // uri | exe | xbox
        public string Target;    // URI oppure percorso exe
        public string Args;
        public string WorkDir;
        public string Cover;     // URL immagine (opzionale)
        public string IconPath;  // file da cui estrarre l'icona (opzionale)
        public bool GuessedName; // il nome viene dalla cartella, non da un titolo ufficiale
        public string CoverTall; // copertina verticale già presente sul PC (launcher Epic anteprima): percorso del file
        public string CoverWide; // copertina orizzontale già presente sul PC
    }

    static class Scanners
    {
        static bool deepScan = true;

        public static List<Game> ScanAll(string[] sources, List<string> diag, bool deep = true)
        {
            var all = new List<Game>();
            markers = null; // ogni scansione riparte da zero
            deepScan = deep;
            var swAll = Stopwatch.StartNew();
            foreach (var s in sources)
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    List<Game> found;
                    switch (s)
                    {
                        case "steam": found = Steam().ToList(); break;
                        case "epic": found = Epic(diag).ToList(); break;
                        case "gog":
                            found = Gog(diag).ToList();
                            found.AddRange(GogLibraries(diag).Where(x => found.All(y => y.Id != x.Id)));
                            found.AddRange(GogMarkers(diag).Where(x => found.All(y => y.Id != x.Id)));
                            break;
                        case "rockstar": found = Rockstar(diag).ToList(); break;
                        case "ubisoft": found = Ubisoft().ToList(); break;
                        case "ea": found = Ea(diag).ToList(); break;
                        default: continue;
                    }
                    all.AddRange(found);
                    diag.Add(s + ": " + found.Count + " giochi (" + sw.ElapsedMilliseconds + " ms)");
                }
                catch (Exception ex) { diag.Add(s + ": ERRORE " + ex.GetType().Name + " - " + ex.Message); }
            }
            foreach (var kv in IconInfo.ToList()) diag.Add("icona client " + kv.Key + ": " + kv.Value);
            diag.Add("scansione " + (deep ? "completa" : "veloce") + ": " + swAll.ElapsedMilliseconds + " ms");
            return all;
        }

        // ---------------------------------------------------------------- Steam
        static readonly HashSet<string> SteamIgnoredIds = new HashSet<string> { "228980" }; // Steamworks Common Redistributables

        static string Kv(string text, string key)
        {
            var m = Regex.Match(text, "\"" + Regex.Escape(key) + "\"\\s+\"([^\"]*)\"", RegexOptions.IgnoreCase);
            return m.Success ? m.Groups[1].Value : null;
        }

        static IEnumerable<Game> Steam()
        {
            var root = (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null)
                     ?? Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null)) as string;
            if (string.IsNullOrEmpty(root)) return Enumerable.Empty<Game>();
            root = root.Replace('/', '\\');

            var libraries = new List<string> { root };
            var vdf = Path.Combine(root, "steamapps", "libraryfolders.vdf");
            if (File.Exists(vdf))
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\""))
                    libraries.Add(m.Groups[1].Value.Replace(@"\\", @"\"));
            }

            var result = new List<Game>();
            foreach (var lib in libraries.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                var dir = Path.Combine(lib, "steamapps");
                if (!Directory.Exists(dir)) continue;
                foreach (var file in Directory.EnumerateFiles(dir, "appmanifest_*.acf"))
                {
                    var text = File.ReadAllText(file);
                    var appid = Kv(text, "appid");
                    var name = Kv(text, "name");
                    if (appid == null || name == null) continue;

                    // StateFlags & 4 = installato completamente
                    int flags;
                    if (int.TryParse(Kv(text, "StateFlags"), out flags) && (flags & 4) == 0) continue;
                    if (SteamIgnoredIds.Contains(appid)) continue;
                    if (name.StartsWith("Proton", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Steam Linux Runtime", StringComparison.OrdinalIgnoreCase) ||
                        name.StartsWith("Steamworks", StringComparison.OrdinalIgnoreCase)) continue;

                    result.Add(new Game
                    {
                        Id = "steam:" + appid,
                        Name = name,
                        Source = "steam",
                        Kind = "uri",
                        Target = "steam://rungameid/" + appid,
                        Cover = "https://cdn.cloudflare.steamstatic.com/steam/apps/" + appid + "/header.jpg"
                    });
                }
            }
            return result;
        }

        // ----------------------------------------------------------------- Epic
        static Game EpicGame(string app, string ns, string item, string name, string loc, string exe)
        {
            if (string.IsNullOrEmpty(app)) return null;
            string icon = null;
            if (!string.IsNullOrEmpty(loc))
                icon = !string.IsNullOrEmpty(exe) ? Path.Combine(loc, exe.Replace('/', '\\').TrimStart('\\')) : BiggestExe(loc);
            return new Game
            {
                Id = "epic:" + app,
                Name = string.IsNullOrWhiteSpace(name) ? (string.IsNullOrEmpty(loc) ? app : BestTitle(Path.GetFileName(loc.TrimEnd('\\')), icon)) : name,
                Source = "epic",
                Kind = "uri",
                // stessa forma che funziona a mano con GTA V (senza "silent", che salta il passaggio dal launcher); se mancano gli altri dati basta il nome dell'app
                Target = "com.epicgames.launcher://apps/" + (string.IsNullOrEmpty(ns) || string.IsNullOrEmpty(item) ? app : ns + ":" + item + ":" + app) + "?action=launch",
                IconPath = icon
            };
        }

        /// <summary>Giochi descritti dalla cartella .egstore: *.mancpn (JSON con tutti gli id) oppure, se manca, il nome app letto dal manifest binario *.manifest.</summary>
        static List<Game> EgStoreGames(string dir)
        {
            var list = new List<Game>();
            var store = Path.Combine(dir, ".egstore");
            foreach (var f in Directory.GetFiles(store, "*.mancpn"))
            {
                var j = JObject.Parse(File.ReadAllText(f));
                var g = EpicGame((string)j["AppName"], (string)j["CatalogNamespace"], (string)j["CatalogItemId"], null, dir, null);
                if (g != null) list.Add(g);
            }
            if (list.Count == 0)
                foreach (var f in Directory.GetFiles(store, "*.manifest"))
                {
                    var g = EpicGame(ManifestAppName(f), null, null, null, dir, null);
                    if (g != null && !list.Any(x => x.Id == g.Id)) list.Add(g);
                }
            return list;
        }

        /// <summary>Elenca (nomi e dimensioni) il contenuto di una cartella fino alla profondità indicata, per la diagnostica.</summary>
        static void DumpTree(string root, int depth, int max, List<string> diag, string prefix)
        {
            try
            {
                if (!Directory.Exists(root)) { diag.Add(prefix + "assente: " + root); return; }
                diag.Add(prefix + root);
                int n = 0;
                void Walk(string dir, int level)
                {
                    foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
                    {
                        if (n++ >= max) return;
                        bool isDir = Directory.Exists(entry);
                        diag.Add(prefix + "  " + new string(' ', level * 2) + Path.GetFileName(entry) + (isDir ? "\\" : " (" + new FileInfo(entry).Length + " B)"));
                        if (isDir && level < depth - 1) Walk(entry, level + 1);
                    }
                }
                Walk(root, 0);
                if (n > max) diag.Add(prefix + "  … (elenco troncato)");
            }
            catch (Exception ex) { diag.Add(prefix + "non leggibile - " + ex.Message); }
        }

        /// <summary>Nome app (AppNameString) dal manifest binario di Epic: intestazione, dati (spesso compressi con zlib), poi FString.</summary>
        static string ManifestAppName(string path)
        {
            try
            {
                var b = File.ReadAllBytes(path);
                if (b.Length > 0 && (b[0] == (byte)'{' || (b.Length > 2 && b[0] == 0xEF && b[1] == 0xBB)))
                    return (string)JObject.Parse(Encoding.UTF8.GetString(b).TrimStart('\uFEFF'))["AppNameString"]; // manifest in formato JSON
                if (b.Length < 41 || BitConverter.ToUInt32(b, 0) != 0x44BEC00C) return null;
                int header = (int)BitConverter.ToUInt32(b, 4);
                byte[] data;
                if (b[36] == 1) // StoredAs: 1 = compresso
                    using (var ms = new MemoryStream(b, header + 2, b.Length - header - 2)) // salta l'intestazione zlib di 2 byte
                    using (var z = new System.IO.Compression.DeflateStream(ms, System.IO.Compression.CompressionMode.Decompress))
                    using (var o = new MemoryStream())
                    {
                        var buf = new byte[4096];
                        int n, total = 0;
                        while (total < 4096 && (n = z.Read(buf, 0, buf.Length)) > 0) { o.Write(buf, 0, n); total += n; } // bastano i primi byte (sezione meta)
                        data = o.ToArray();
                    }
                else data = b.Skip(header).ToArray();

                int pos = 4 + 1 + 4 + 1 + 4; // DataSize, DataVersion, FeatureLevel, IsFileData, AppID
                int len = BitConverter.ToInt32(data, pos); pos += 4;
                if (len > 0 && len < 200) return Encoding.ASCII.GetString(data, pos, len - 1);
                if (len < 0 && len > -200) return Encoding.Unicode.GetString(data, pos, (-len - 1) * 2);
            }
            catch { }
            return null;
        }

        /// <summary>
        /// Epic, scansione pulita: 1) manifest .item del launcher classico (ProgramData\\Epic\\EpicGamesLauncher\\Data\\Manifests o AppDataPath del registro);
        /// 2) LauncherInstalled.dat; 3) launcher anteprima: %LocalAppData%\\com.epicgames.eglv2\\installations.jsonl.
        /// Nessuna ricerca sui dischi, nessuna euristica sui nomi o sugli eseguibili, nessuna deduplicazione.
        /// </summary>
        static IEnumerable<Game> Epic(List<string> diag)
        {
            var found = new Dictionary<string, Game>(StringComparer.OrdinalIgnoreCase);
            var programData = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);
            var local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

            var epicExes = NewEpicExes();
            diag.Add("epic: launcher nuovo: " + (epicExes.Count == 0 ? "non trovato" : string.Join(" | ", epicExes.Take(5))) + "; protocollo: " + (ProtocolExe("com.epicgames.launcher") ?? "non registrato"));

            // ---- 1) manifest .item (launcher classico)
            var manifestDirs = new List<string> { Path.Combine(programData, "Epic", "EpicGamesLauncher", "Data", "Manifests") };
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                var appData = RegStr(RegistryHive.LocalMachine, view, @"SOFTWARE\Epic Games\EpicGamesLauncher", "AppDataPath");
                if (!string.IsNullOrEmpty(appData)) manifestDirs.Add(Path.Combine(appData, "Manifests"));
            }
            int nItem = 0;
            foreach (var dir in manifestDirs.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (!Directory.Exists(dir)) { diag.Add("epic: manca " + dir); continue; }
                string[] files;
                try { files = Directory.GetFiles(dir, "*.item"); }
                catch (Exception ex) { diag.Add("epic: " + dir + " non leggibile - " + ex.Message); continue; }
                diag.Add("epic: " + files.Length + " manifest in " + dir);
                foreach (var file in files)
                {
                    try
                    {
                        var j = JObject.Parse(File.ReadAllText(file));
                        if ((bool?)j["bIsIncompleteInstall"] == true) continue;
                        var cats = j["AppCategories"]?.Select(x => ((string)x ?? "").ToLowerInvariant()).ToList();
                        if (cats != null && cats.Any(c => c == "addons" || c == "plugins" || c == "digitalextras" || c == "engines")) continue;
                        var app = (string)j["AppName"];
                        var main = (string)j["MainGameAppName"];
                        if (!string.IsNullOrEmpty(main) && !string.Equals(main, app, StringComparison.OrdinalIgnoreCase) && (cats == null || !cats.Contains("games"))) continue;
                        var g = EpicGame(app, (string)j["CatalogNamespace"], (string)j["CatalogItemId"], (string)j["DisplayName"], (string)j["InstallLocation"], (string)j["LaunchExecutable"]);
                        if (g != null && !found.ContainsKey(g.Id)) { found[g.Id] = g; nItem++; }
                    }
                    catch (Exception ex) { diag.Add("epic: " + Path.GetFileName(file) + " illeggibile - " + ex.Message); }
                }
            }

            // ---- 2) LauncherInstalled.dat
            int nDat = 0;
            try
            {
                var dat = Path.Combine(programData, "Epic", "UnrealEngineLauncher", "LauncherInstalled.dat");
                if (File.Exists(dat))
                {
                    var list = JObject.Parse(File.ReadAllText(dat))["InstallationList"] as JArray;
                    foreach (var x in list ?? new JArray())
                    {
                        var app = (string)x["AppName"];
                        if (app == null || app.StartsWith("UE_", StringComparison.OrdinalIgnoreCase)) continue;
                        var g = EpicGame(app, (string)x["NamespaceId"], (string)x["ItemId"], null, (string)x["InstallLocation"], null);
                        if (g != null && !found.ContainsKey(g.Id)) { found[g.Id] = g; nDat++; }
                    }
                }
                else diag.Add("epic: LauncherInstalled.dat assente");
            }
            catch (Exception ex) { diag.Add("epic: LauncherInstalled.dat - " + ex.Message); }

            // ---- 3) launcher anteprima: installations.jsonl (un oggetto JSON per riga; i nomi dei campi sono letti in modo tollerante)
            int nJsonl = 0;
            try
            {
                var dir = Path.Combine(local, "com.epicgames.eglv2");
                var file = Path.Combine(dir, "installations.jsonl");
                if (!File.Exists(file)) file = Path.Combine(dir, "installations.jsonl.prev");
                if (!File.Exists(file)) diag.Add("epic: installations.jsonl assente in " + dir);
                else
                {
                    var lines = File.ReadAllLines(file).Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
                    diag.Add("epic: " + lines.Count + " righe in " + file);
                    // Il file è un registro: per ogni installazione ci sono più righe (in aggiornamento, completata, ...). Conta lo stato dell'ultima riga completa.
                    var byInst = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
                    var order = new List<string>();
                    foreach (var line in lines)
                    {
                        JObject j;
                        try { j = JObject.Parse(line); } catch (Exception ex) { diag.Add("epic:   riga non valida - " + ex.Message); continue; }
                        var id = (string)j["installationId"];
                        if (string.IsNullOrEmpty(id)) continue; // riga di intestazione
                        if ((bool?)j["complete"] != true) continue; // installazione non completata (o riga di aggiornamento in corso): ignorata
                        var f = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var t in j.Properties())
                            if (t.Value is JValue v && v.Value != null) f[t.Name] = v.ToString();
                        if (!byInst.ContainsKey(id)) order.Add(id);
                        byInst[id] = f; // l'ultima riga completa vince
                    }
                    var localInfo = EpicLocal(Path.Combine(local, "com.epicgames.eglv2"), diag);
                    foreach (var id in order)
                    {
                        var f = byInst[id];
                        string Pick(params string[] keys) { foreach (var key in keys) if (f.TryGetValue(key, out var val) && !string.IsNullOrWhiteSpace(val)) return val; return null; }
                        var item = Pick("itemId", "catalogItemId");
                        var app = Pick("artifactId", "appName") ?? item;
                        var loc = Pick("dir", "installLocation");
                        if (!string.IsNullOrEmpty(loc) && !Directory.Exists(loc)) { diag.Add("epic:   cartella non presente, ignorato: " + loc); continue; } // il registro può contenere giochi poi disinstallati
                        var title = Pick("displayName", "title", "name");
                        if (title == null && item != null && localInfo.Titles.TryGetValue(item, out var cached)) title = cached; // titolo dalla cache del catalogo del launcher
                        if (title == null) diag.Add("epic:   titolo non presente nella cache del launcher: " + item + " (" + loc + ")");
                        var g = EpicGame(app, Pick("namespace", "catalogNamespace"), item, title ?? EpicFolderTitle(loc), loc, Pick("launchExecutable"));
                        if (g != null) EpicLocalCovers(localInfo, item, g);
                        if (g != null && title == null) g.GuessedName = true; // nessun titolo nei dati: lo chiede il widget al catalogo Epic (una volta, poi resta salvato)
                        if (g != null && !found.ContainsKey(g.Id)) { found[g.Id] = g; nJsonl++; }
                    }
                }
            }
            catch (Exception ex) { diag.Add("epic: installations.jsonl - " + ex.Message); }

            diag.Add("epic: da manifest " + nItem + ", da LauncherInstalled.dat +" + nDat + ", da installations.jsonl +" + nJsonl);
            foreach (var g in found.Values) diag.Add("epic: " + g.Name + " -> " + g.Kind + " " + g.Target);
            return found.Values.ToList();
        }

        class EpicLocalInfo
        {
            public Dictionary<string, string> Titles = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public Dictionary<string, List<KeyValuePair<string, string[]>>> Images = new Dictionary<string, List<KeyValuePair<string, string[]>>>(StringComparer.OrdinalIgnoreCase); // itemId -> (tipo, [url, md5])
            public Dictionary<string, string> Tall = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // nome file (senza estensione) -> percorso, cartella images
            public Dictionary<string, string> Wide = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); // idem, cartella images\heroes
        }

        static string HashHex(System.Security.Cryptography.HashAlgorithm h, string text)
            => string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(text)).Select(b => b.ToString("x2")));

        /// <summary>
        /// Dati del catalogo che il launcher anteprima tiene in %LocalAppData%\com.epicgames.eglv2: cache\prod\catalog-cache.json (itemId -> {item:{title, keyImages[]}}) e le copertine in images\ (verticali,
        /// nome = md5 dell'immagine) e images\heroes\ (orizzontali, nome = sha1 dell'indirizzo dell'immagine). Sola lettura di metadati di catalogo e immagini; in diagnostica solo conteggi.
        /// </summary>
        static EpicLocalInfo EpicLocal(string baseDir, List<string> diag)
        {
            var info = new EpicLocalInfo();
            try
            {
                var cacheDir = Path.Combine(baseDir, "cache");
                if (Directory.Exists(cacheDir))
                    foreach (var file in Directory.GetFiles(cacheDir, "catalog-cache.json", SearchOption.AllDirectories))
                    {
                        var fi = new FileInfo(file);
                        if (fi.Length > 80L * 1024 * 1024) { diag.Add("epic: " + file + " troppo grande, saltato"); continue; }
                        try
                        {
                            var root = JToken.Parse(File.ReadAllText(file));
                            string Str(JToken t) => (t as JValue)?.Value as string;
                            bool IsId(string k) => k != null && Regex.IsMatch(k, "^[0-9a-fA-F]{32}$");
                            void Walk(JToken t, int depth)
                            {
                                if (depth > 12 || t == null) return;
                                if (t is JObject o)
                                {
                                    var id = Str(o["id"]);
                                    var title = Str(o["title"]);
                                    if (IsId(id) && !string.IsNullOrWhiteSpace(title) && !info.Titles.ContainsKey(id))
                                    {
                                        info.Titles[id] = title.Trim();
                                        var list = new List<KeyValuePair<string, string[]>>();
                                        if (o["keyImages"] is JArray imgs)
                                            foreach (var im in imgs.OfType<JObject>())
                                                list.Add(new KeyValuePair<string, string[]>(Str(im["type"]) ?? "", new[] { Str(im["url"]), Str(im["md5"]) }));
                                        info.Images[id] = list;
                                    }
                                    foreach (var p in o.Properties()) Walk(p.Value, depth + 1);
                                }
                                else if (t is JArray a) foreach (var x in a) Walk(x, depth + 1);
                            }
                            Walk(root, 0);
                            diag.Add("epic: catalogo del launcher (" + fi.Length + " B): " + info.Titles.Count + " titoli");
                        }
                        catch (Exception ex) { diag.Add("epic: " + Path.GetFileName(file) + " illeggibile - " + ex.Message); }
                    }
                else diag.Add("epic: cache del launcher assente: " + cacheDir);

                var images = Path.Combine(baseDir, "images");
                if (Directory.Exists(images))
                {
                    foreach (var f in Directory.GetFiles(images)) info.Tall[Path.GetFileNameWithoutExtension(f)] = f;
                    var heroes = Path.Combine(images, "heroes");
                    if (Directory.Exists(heroes)) foreach (var f in Directory.GetFiles(heroes)) info.Wide[Path.GetFileNameWithoutExtension(f)] = f;
                }
                diag.Add("epic: copertine del launcher: " + info.Tall.Count + " verticali, " + info.Wide.Count + " orizzontali");
            }
            catch (Exception ex) { diag.Add("epic: dati locali del launcher - " + ex.Message); }
            return info;
        }

        /// <summary>Cerca i file delle copertine di un gioco: i tipi di immagine in ordine di preferenza, poi il file con il nome-hash corrispondente.</summary>
        static void EpicLocalCovers(EpicLocalInfo info, string itemId, Game g)
        {
            if (itemId == null || !info.Images.TryGetValue(itemId, out var imgs)) return;
            using (var sha1 = System.Security.Cryptography.SHA1.Create())
            {
                foreach (var type in new[] { "OfferImageTall", "DieselStoreFrontTall", "DieselGameBoxTall", "Thumbnail" })
                    foreach (var im in imgs.Where(x => x.Key == type))
                    {
                        var md5 = im.Value[1];
                        if (string.IsNullOrEmpty(md5) && im.Value[0] != null) { var m = Regex.Match(im.Value[0], @"([0-9a-fA-F]{32})\.\w+$"); if (m.Success) md5 = m.Groups[1].Value; }
                        if (!string.IsNullOrEmpty(md5) && info.Tall.TryGetValue(md5, out var path)) { g.CoverTall = path; goto wide; }
                    }
                wide:
                foreach (var type in new[] { "OfferImageWide", "DieselStoreFrontWide", "DieselGameBox", "featuredMedia", "Thumbnail" })
                    foreach (var im in imgs.Where(x => x.Key == type))
                    {
                        if (string.IsNullOrEmpty(im.Value[0])) continue;
                        if (info.Wide.TryGetValue(HashHex(sha1, im.Value[0]), out var path)) { g.CoverWide = path; return; }
                    }
            }
        }

        /// <summary>Nome del gioco dal percorso di installazione: la cartella subito dopo "Epic" / "Epic Games" (es. E:\Games\Epic\Vampyr\Vampyr -> Vampyr), altrimenti l'ultima cartella.</summary>
        static string EpicFolderTitle(string loc)
        {
            if (string.IsNullOrWhiteSpace(loc)) return null;
            var parts = loc.Replace('/', '\\').TrimEnd('\\').Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            string name = null;
            for (int i = parts.Length - 2; i >= 0; i--)
                if (Regex.IsMatch(parts[i], @"^epic( ?games)?$", RegexOptions.IgnoreCase)) { name = parts[i + 1]; break; }
            if (name == null) name = parts[parts.Length - 1];
            return Spaced(name);
        }

        static string NormPath(string p) => (p ?? "").Replace('/', '\\').TrimEnd('\\').ToLowerInvariant();

        // ------------------------------------------------------------------ Rockstar
        /// <summary>
        /// Rockstar Games Launcher: ogni gioco installato ha una chiave HKLM\SOFTWARE\WOW6432Node\Rockstar Games\titolo con InstallFolder. Si avvia l'eseguibile del gioco
        /// (il launcher parte da solo); saltate le cartelle di Steam ed Epic, che hanno già il loro client.
        /// </summary>
        static IEnumerable<Game> Rockstar(List<string> diag)
        {
            var list = new List<Game>();
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
                    using (var root = hklm.OpenSubKey(@"SOFTWARE\WOW6432Node\Rockstar Games") ?? hklm.OpenSubKey(@"SOFTWARE\Rockstar Games"))
                    {
                        if (root == null) { diag.Add("rockstar: nessuna chiave (" + view + ")"); continue; }
                        foreach (var title in root.GetSubKeyNames())
                        {
                            if (Regex.IsMatch(title, "launcher|social club|rockstar games", RegexOptions.IgnoreCase)) continue;
                            using (var k = root.OpenSubKey(title))
                            {
                                var dir = (k?.GetValue("InstallFolder") as string)?.Trim().Trim('"').TrimEnd('\\');
                                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) { diag.Add("rockstar: " + title + " - cartella non presente"); continue; }
                                if (Regex.IsMatch(dir, @"\\steamapps\\", RegexOptions.IgnoreCase) || Directory.Exists(Path.Combine(dir, ".egstore"))) { diag.Add("rockstar: " + title + " - gestito da Steam/Epic, saltato"); continue; }
                                var id = "rockstar:" + Store_Safe(title);
                                if (list.Any(x => x.Id == id)) continue;
                                // l'eseguibile "Play..." è quello che passa dal launcher; altrimenti il più grande
                                var exe = ExesIn(dir, 0, false).FirstOrDefault(f => Path.GetFileName(f).StartsWith("Play", StringComparison.OrdinalIgnoreCase)) ?? BiggestExe(dir);
                                if (exe == null) { diag.Add("rockstar: " + title + " - nessun eseguibile in " + dir); continue; }
                                list.Add(new Game { Id = id, Name = CleanTitle(title), Source = "rockstar", Kind = "exe", Target = exe, WorkDir = Path.GetDirectoryName(exe), IconPath = exe });
                            }
                        }
                    }
                }
                catch (Exception ex) { diag.Add("rockstar: " + ex.Message); }
            }
            foreach (var g in list) diag.Add("rockstar: " + g.Name + " -> " + g.Target);
            return list;
        }

        static string Store_Safe(string t) => string.Concat((t ?? "").Where(char.IsLetterOrDigit)).ToLowerInvariant();

        // ------------------------------------------------------------------ GOG
        static IEnumerable<Game> Gog(List<string> diag)
        {
            var list = new List<Game>();
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var games = hklm.OpenSubKey(@"SOFTWARE\GOG.com\Games"))
            {
                if (games == null) { diag.Add("gog: registro (" + view + ") senza chiave Games"); continue; }
                diag.Add("gog: registro (" + view + ") " + games.GetSubKeyNames().Length + " voci");
                foreach (var id in games.GetSubKeyNames())
                {
                    if (list.Any(x => x.Id == "gog:" + id)) continue;
                    using (var k = games.OpenSubKey(id))
                    {
                        var name = k?.GetValue("gameName") as string;
                        var exe = k?.GetValue("exe") as string;
                        if (string.IsNullOrEmpty(name) || string.IsNullOrEmpty(exe)) continue;
                        list.Add(new Game
                        {
                            Id = "gog:" + id,
                            Name = name,
                            Source = "gog",
                            Kind = "exe",
                            Target = exe,
                            Args = k.GetValue("launchParam") as string,
                            WorkDir = (k.GetValue("workingDir") as string) ?? (k.GetValue("path") as string),
                            IconPath = exe
                        });
                    }
                }
            }
            return list;
        }

        // ------------------------------------------------- ricerca su tutti i dischi
        // Ogni client lascia un segno riconoscibile nella cartella del gioco, qualunque sia il disco o il nome:
        //   EA / Origin -> sottocartella "__Installer"; Epic -> ".egstore"; GOG -> file "goggame-*.info".
        class MarkerHits
        {
            public List<string> Ea = new List<string>();
            public List<string> Epic = new List<string>();
            public List<string> GogInfo = new List<string>();
        }
        static MarkerHits markers;

        static readonly HashSet<string> SkipDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "Windows", "$Recycle.Bin", "System Volume Information", "ProgramData", "Users", "Recovery", "PerfLogs",
            "$WinREAgent", "Config.Msi", "node_modules", "WindowsApps", "steamapps", ".git", "Documents and Settings"
        };

        static MarkerHits Markers(List<string> diag)
        {
            if (markers != null) return markers;
            if (!deepScan) return new MarkerHits(); // scansione veloce: niente ricerca sui dischi
            var h = new MarkerHits();
            var sw = Stopwatch.StartNew();
            int visited = 0;
            const int MaxDepth = 6;

            void Walk(string dir, int depth)
            {
                if (sw.ElapsedMilliseconds > 20000 || visited > 150000) return;
                visited++;
                try
                {
                    if (Directory.Exists(Path.Combine(dir, "__Installer"))) { h.Ea.Add(dir); return; }
                    if (Directory.Exists(Path.Combine(dir, ".egstore"))) { h.Epic.Add(dir); return; }
                    var info = Directory.GetFiles(dir, "goggame-*.info");
                    if (info.Length > 0) { h.GogInfo.AddRange(info); return; }
                    if (depth >= MaxDepth) return;
                    foreach (var sub in Directory.GetDirectories(dir))
                    {
                        var name = Path.GetFileName(sub);
                        if (SkipDirs.Contains(name) || name.StartsWith("$")) continue;
                        Walk(sub, depth + 1);
                    }
                }
                catch { /* cartella non accessibile */ }
            }

            var drives = DriveInfo.GetDrives().Where(d => (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady).ToList();
            foreach (var d in drives) Walk(d.RootDirectory.FullName, 0);
            diag.Add("dischi: " + string.Join(" ", drives.Select(d => d.Name)) + " - " + visited + " cartelle esaminate in " + sw.ElapsedMilliseconds + " ms"
                     + (sw.ElapsedMilliseconds > 20000 ? " (interrotta per tempo)" : "")
                     + "; trovate EA " + h.Ea.Count + ", Epic " + h.Epic.Count + ", GOG " + h.GogInfo.Count);
            foreach (var d in h.Ea) diag.Add("  EA: " + d);
            foreach (var d in h.Epic) diag.Add("  Epic: " + d);
            foreach (var d in h.GogInfo) diag.Add("  GOG: " + Path.GetDirectoryName(d));
            return markers = h;
        }

        static IEnumerable<Game> GogMarkers(List<string> diag) => GogFromInfoFiles(Markers(diag).GogInfo, diag);

        /// <summary>
        /// Giochi GOG nelle cartelle consuete (libreria di Galaxy dal registro e posizioni comuni su ogni disco, schede SD comprese): cerca i file goggame-*.info solo nelle sottocartelle dirette, senza scorrere il disco.
        /// </summary>
        static IEnumerable<Game> GogLibraries(List<string> diag)
        {
            var roots = new List<string>();
            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            {
                var lib = RegStr(RegistryHive.LocalMachine, view, @"SOFTWARE\GOG.com\GalaxyClient\settings", "libraryPath");
                if (!string.IsNullOrEmpty(lib)) roots.Add(lib);
                var galaxy = RegStr(RegistryHive.LocalMachine, view, @"SOFTWARE\GOG.com\GalaxyClient\paths", "client");
                if (!string.IsNullOrEmpty(galaxy)) roots.Add(Path.Combine(galaxy, "Games"));
            }
            foreach (var drive in DriveInfo.GetDrives().Where(d => (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady))
                foreach (var sub in new[] { @"GOG Galaxy\Games", @"GOG Games", @"Games\GOG Galaxy\Games", @"Games\GOG Galaxy", @"Games\GOG", @"Games\GOG Games", @"Program Files (x86)\GOG Galaxy\Games", @"Program Files\GOG Galaxy\Games", @"Games" })
                    roots.Add(Path.Combine(drive.RootDirectory.FullName, sub));

            var files = new List<string>();
            foreach (var root in roots.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    if (!Directory.Exists(root)) continue;
                    files.AddRange(Directory.GetFiles(root, "goggame-*.info"));
                    foreach (var dir in Directory.GetDirectories(root)) files.AddRange(Directory.GetFiles(dir, "goggame-*.info"));
                }
                catch { }
            }
            diag.Add("gog: cartelle consuete: " + files.Count + " file goggame-*.info");
            return GogFromInfoFiles(files.Distinct(StringComparer.OrdinalIgnoreCase), diag);
        }

        static List<Game> GogFromInfoFiles(IEnumerable<string> infoFiles, List<string> diag)
        {
            var list = new List<Game>();
            foreach (var file in infoFiles)
            {
                try
                {
                    var j = JObject.Parse(File.ReadAllText(file));
                    var id = (string)j["gameId"];
                    var root = (string)j["rootGameId"];
                    if (string.IsNullOrEmpty(id) || (!string.IsNullOrEmpty(root) && root != id)) continue; // DLC
                    var dir = Path.GetDirectoryName(file);
                    var task = (j["playTasks"] as JArray)?.FirstOrDefault(t => (bool?)t["isPrimary"] == true && (string)t["path"] != null)
                               ?? (j["playTasks"] as JArray)?.FirstOrDefault(t => (string)t["path"] != null);
                    if (task == null) continue;
                    var exe = Path.Combine(dir, (string)task["path"]);
                    if (!File.Exists(exe)) continue;
                    var work = (string)task["workingDir"];
                    list.Add(new Game
                    {
                        Id = "gog:" + id,
                        Name = CleanTitle((string)j["name"]),
                        Source = "gog",
                        Kind = "exe",
                        Target = exe,
                        Args = (string)task["arguments"],
                        WorkDir = string.IsNullOrWhiteSpace(work) ? dir : Path.Combine(dir, work),
                        IconPath = exe
                    });
                }
                catch (Exception ex) { diag.Add("gog: " + Path.GetFileName(file) + " - " + ex.Message); }
            }
            return list;
        }

        // ------------------------------------------------------- titoli
        static string CleanTitle(string t) => Regex.Replace((t ?? "").Replace("\u2122", "").Replace("\u00AE", "").Replace("_", " "), @"\s+", " ").Trim();

        /// <summary>"DeadCells" -> "Dead Cells"; lascia stare i nomi già con spazi.</summary>
        static string Spaced(string name)
        {
            name = CleanTitle(name);
            if (name.Contains(" ")) return name;
            return Regex.Replace(name, @"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", " ");
        }

        static readonly Regex GenericProduct = new Regex(@"unreal|unity|launcher|microsoft|ubisoft|electronic arts|epic|\bea\b|origin|steam|^$", RegexOptions.IgnoreCase);

        /// <summary>Titolo leggibile: nome del prodotto scritto nell'eseguibile, altrimenti il nome della cartella con gli spazi.</summary>
        static string BestTitle(string folderOrName, string exe)
        {
            try
            {
                if (!string.IsNullOrEmpty(exe) && File.Exists(exe))
                {
                    var pn = CleanTitle(FileVersionInfo.GetVersionInfo(exe).ProductName);
                    var folder = CleanTitle(folderOrName);
                    bool folderLooksRaw = !folder.Contains(" ");
                    if (pn.Length > 1 && !GenericProduct.IsMatch(pn) && (folderLooksRaw || pn.Length > folder.Length)) return pn;
                }
            }
            catch { }
            return Spaced(folderOrName);
        }

        // ------------------------------------------------------- exe principale
        static readonly Regex NotGameExe = new Regex(@"unins|crash|redist|setup|install|vc_?redist|dxsetup|dotnet|launcher\.?helper|eac|battleye|uplay|ubisoftgamelauncher", RegexOptions.IgnoreCase);

        static readonly HashSet<string> SkipExeDirs = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "__Installer", "Redist", "Redistributables", "_CommonRedist", "CommonRedist", "DirectX", "Installers", "Support", "ThirdParty", "Launcher"
        };

        static readonly Regex HardNotGame = new Regex(@"unins|crash|redist|setup|dxsetup|dotnet|cleanup|installer|touchup", RegexOptions.IgnoreCase);

        static IEnumerable<string> ExesIn(string dir, int depth, bool strict = true)
        {
            string[] files = new string[0], subs = new string[0];
            try { files = Directory.GetFiles(dir, "*.exe"); } catch { }
            foreach (var f in files)
                if (!(strict ? NotGameExe : HardNotGame).IsMatch(Path.GetFileName(f))) yield return f;
            if (depth <= 0) yield break;
            try { subs = Directory.GetDirectories(dir); } catch { }
            foreach (var sub in subs)
            {
                if (SkipExeDirs.Contains(Path.GetFileName(sub))) continue;
                foreach (var f in ExesIn(sub, depth - 1, strict)) yield return f;
            }
        }

        /// <summary>L'exe più grande: prima nella cartella stessa, se non ce ne sono nelle sottocartelle (fino a 3 livelli).</summary>
        static string BiggestExe(string dir)
        {
            try
            {
                var top = ExesIn(dir, 0).OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
                if (top != null) return top;
                var deep = ExesIn(dir, 6).OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
                if (deep != null) return deep;
                return ExesIn(dir, 6, false).OrderByDescending(f => new FileInfo(f).Length).FirstOrDefault();
            }
            catch { return null; }
        }

        // ------------------------------------------------------ Ubisoft Connect
        static IEnumerable<Game> Ubisoft()
        {
            var list = new List<Game>();
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry32))
            using (var installs = hklm.OpenSubKey(@"SOFTWARE\Ubisoft\Launcher\Installs"))
            {
                if (installs == null) return list;
                foreach (var id in installs.GetSubKeyNames())
                {
                    using (var k = installs.OpenSubKey(id))
                    {
                        var dir = (k?.GetValue("InstallDir") as string)?.Replace('/', '\\').TrimEnd('\\');
                        if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                        list.Add(new Game
                        {
                            Id = "ubisoft:" + id,
                            Name = BestTitle(Path.GetFileName(dir), BiggestExe(dir)),   // il registro non ha il titolo
                            Source = "ubisoft",
                            Kind = "uri",
                            Target = "uplay://launch/" + id + "/0",
                            IconPath = BiggestExe(dir)
                        });
                    }
                }
            }
            return list;
        }

        // ------------------------------------------------------------ EA app / Origin (best effort)
        static string ResolveRegistryTokens(string text)
        {
            return Regex.Replace(text ?? "", @"\[(HKEY_[^\]]+)\]", m =>
            {
                var full = m.Groups[1].Value;
                int cut = full.LastIndexOf('\\');
                if (cut < 0) return m.Value;
                var value = Registry.GetValue(full.Substring(0, cut), full.Substring(cut + 1), null) as string;
                return value ?? m.Value;
            });
        }

        static IEnumerable<Game> Ea(List<string> diag)
        {
            var list = new List<Game>();
            var dirs = new List<string>();

            foreach (var pf in new[] { Environment.GetEnvironmentVariable("ProgramW6432"), Environment.GetEnvironmentVariable("ProgramFiles"), Environment.GetEnvironmentVariable("ProgramFiles(x86)") }.Where(x => !string.IsNullOrEmpty(x)).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (string.IsNullOrEmpty(pf)) continue;
                foreach (var root in new[] { "EA Games", "Origin Games", "Electronic Arts" })
                {
                    var r = Path.Combine(pf, root);
                    if (Directory.Exists(r)) dirs.AddRange(Directory.GetDirectories(r));
                }
            }

            foreach (var view in new[] { RegistryView.Registry32, RegistryView.Registry64 })
            using (var hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view))
            using (var ea = hklm.OpenSubKey(@"SOFTWARE\EA Games"))
            {
                if (ea != null)
                    foreach (var n in ea.GetSubKeyNames())
                        using (var k = ea.OpenSubKey(n))
                        {
                            var d = k?.GetValue("Install Dir") as string;
                            if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) dirs.Add(d);
                        }
            }

            // EA app: le cartelle libreria scelte dall'utente stanno nei file .ini di %LOCALAPPDATA%\Electronic Arts\EA Desktop
            try
            {
                var ini = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Electronic Arts", "EA Desktop");
                if (Directory.Exists(ini))
                    foreach (var f in Directory.GetFiles(ini, "*.ini"))
                        foreach (Match m in Regex.Matches(File.ReadAllText(f), @"downloadinplacedir\s*=\s*(.+)", RegexOptions.IgnoreCase))
                        {
                            var root = m.Groups[1].Value.Trim().Trim('"');
                            if (Directory.Exists(root)) dirs.AddRange(Directory.GetDirectories(root));
                        }
            }
            catch (Exception ex) { diag.Add("ea: ini illeggibile - " + ex.Message); }

            // Altre posizioni comuni su qualsiasi disco
            foreach (var drive in DriveInfo.GetDrives().Where(d => (d.DriveType == DriveType.Fixed || d.DriveType == DriveType.Removable) && d.IsReady))
                foreach (var sub in new[] { @"EA Games", @"Games\EA Games", @"Games\EA", @"Origin Games", @"Program Files\EA Games", @"XboxGames" })
                {
                    var r = Path.Combine(drive.RootDirectory.FullName, sub);
                    try { if (Directory.Exists(r) && sub != "XboxGames") dirs.AddRange(Directory.GetDirectories(r)); } catch { }
                }

            // Voci di disinstallazione: i giochi EA/Origin hanno un Cleanup in "<gioco>\__Installer"
            dirs.AddRange(Markers(diag).Ea);
            var regNames = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            int nUninst = 0;
            foreach (var hive in new[] { Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry32), Tuple.Create(RegistryHive.LocalMachine, RegistryView.Registry64), Tuple.Create(RegistryHive.CurrentUser, RegistryView.Default) })
            {
                try
                {
                    using (var b = RegistryKey.OpenBaseKey(hive.Item1, hive.Item2))
                    using (var un = b.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"))
                    {
                        if (un == null) continue;
                        foreach (var n in un.GetSubKeyNames())
                            using (var k = un.OpenSubKey(n))
                            {
                                var us = (k?.GetValue("UninstallString") as string) ?? "";
                                var il = (k?.GetValue("InstallLocation") as string) ?? "";
                                var pub = (k?.GetValue("Publisher") as string) ?? "";
                                string dir = null;
                                int i = us.IndexOf(@"\__Installer", StringComparison.OrdinalIgnoreCase);
                                if (i > 0) dir = us.Substring(0, i).Trim().Trim('"');
                                else if (pub.IndexOf("Electronic Arts", StringComparison.OrdinalIgnoreCase) >= 0 && !string.IsNullOrEmpty(il)) dir = il.Trim().Trim('"');
                                if (!string.IsNullOrEmpty(dir) && Directory.Exists(dir)) { dirs.Add(dir); nUninst++; var dn = CleanTitle(k.GetValue("DisplayName") as string); if (dn.Length > 0) regNames[dir.TrimEnd((char)92)] = dn; }
                            }
                    }
                }
                catch { }
            }

            // Cartelle sorelle di quelle già trovate che contengono __Installer (stessa libreria)
            foreach (var d in dirs.ToList())
            {
                try
                {
                    var parent = Path.GetDirectoryName(d.TrimEnd('\\'));
                    if (string.IsNullOrEmpty(parent) || !Directory.Exists(parent)) continue;
                    foreach (var sib in Directory.GetDirectories(parent))
                        if (Directory.Exists(Path.Combine(sib, "__Installer"))) dirs.Add(sib);
                }
                catch { }
            }
            diag.Add("ea: " + dirs.Distinct(StringComparer.OrdinalIgnoreCase).Count() + " cartelle candidate (" + nUninst + " dal registro)");

            var notGames = new Regex(@"^(EA Desktop|EA app|EA Core|Origin|Electronic Arts|EA Games|Installer Cache|EA Anticheat.*|Support)$", RegexOptions.IgnoreCase);
            foreach (var dir in dirs.Select(d => d.TrimEnd('\\')).Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (notGames.IsMatch(Path.GetFileName(dir) ?? "")) continue;
                try
                {
                    string title = null, exe = null;
                    var xml = Path.Combine(dir, "__Installer", "installerdata.xml");
                    if (File.Exists(xml))
                    {
                        var doc = XDocument.Load(xml);
                        title = doc.Descendants("gameTitle").Select(x => x.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                        var raw = doc.Descendants("filePath").Select(x => x.Value).FirstOrDefault(v => !string.IsNullOrWhiteSpace(v));
                        if (raw != null)
                        {
                            var resolved = Environment.ExpandEnvironmentVariables(ResolveRegistryTokens(raw));
                            if (File.Exists(resolved)) exe = resolved;
                        }
                    }
                    exe = exe ?? BiggestExe(dir);
                    if (exe == null)
                    {
                        string seen = "";
                        try { seen = string.Join(", ", Directory.GetFiles(dir, "*.exe", SearchOption.AllDirectories).Take(6).Select(f => f.Substring(dir.Length).TrimStart((char)92))); } catch { }
                        diag.Add("ea: nessun eseguibile in " + dir + (seen.Length > 0 ? " (exe presenti: " + seen + ")" : " (nessun .exe presente)"));
                        continue;
                    }
                    regNames.TryGetValue(dir, out var regName);
                    title = !string.IsNullOrWhiteSpace(regName) ? regName : !string.IsNullOrWhiteSpace(title) ? CleanTitle(title) : BestTitle(Path.GetFileName(dir), exe);

                    list.Add(new Game
                    {
                        Id = "ea:" + Path.GetFileName(dir),
                        Name = title,
                        Source = "ea",
                        Kind = "exe",
                        Target = exe,
                        WorkDir = Path.GetDirectoryName(exe),
                        IconPath = exe
                    });
                }
                catch { }
            }
            return list;
        }

        // --------------------------------------------------------------- Launch
        static string Env(string s) => string.IsNullOrWhiteSpace(s) ? s : Environment.ExpandEnvironmentVariables(s.Trim().Trim('"'));

        public static string Launch(JObject r)
        {
            var kind = (string)r["kind"];
            var target = Env((string)r["target"]);
            var args = (string)r["args"];
            var wd = Env((string)r["workDir"]);
            if (string.IsNullOrEmpty(target)) return JsonConvert.SerializeObject(new { error = "Percorso mancante" });

            var psi = new ProcessStartInfo(target) { UseShellExecute = true };
            if (kind == "exe")
            {
                if (!string.IsNullOrWhiteSpace(args)) psi.Arguments = args;
                if (!string.IsNullOrWhiteSpace(wd) && Directory.Exists(wd)) psi.WorkingDirectory = wd;
                else if (File.Exists(target)) psi.WorkingDirectory = Path.GetDirectoryName(target);
            }
            Process.Start(psi);
            return JsonConvert.SerializeObject(new { ok = true });
        }


        // ------------------------------------------------------- icone dei client installati
        static string RegStr(RegistryHive hive, RegistryView view, string key, string name)
        {
            try
            {
                using (var b = RegistryKey.OpenBaseKey(hive, view))
                using (var k = b.OpenSubKey(key))
                    return k?.GetValue(name) as string;
            }
            catch { return null; }
        }

        /// <summary>Eseguibile registrato come gestore di un protocollo (es. com.epicgames.launcher): il modo più affidabile per trovare un client.</summary>
        public static string ProtocolExe(string scheme)
        {
            try
            {
                using (var k = Registry.ClassesRoot.OpenSubKey(scheme + @"\shell\open\command"))
                {
                    var cmd = k?.GetValue(null) as string;
                    if (string.IsNullOrWhiteSpace(cmd)) return null;
                    cmd = Environment.ExpandEnvironmentVariables(cmd.Trim());
                    string exe;
                    if (cmd.StartsWith("\"")) { int e = cmd.IndexOf('"', 1); exe = e > 1 ? cmd.Substring(1, e - 1) : null; }
                    else { int e = cmd.IndexOf(".exe", StringComparison.OrdinalIgnoreCase); exe = e > 0 ? cmd.Substring(0, e + 4) : null; }
                    return exe != null && File.Exists(exe) ? exe : null;
                }
            }
            catch { return null; }
        }

        /// <summary>
        /// Eseguibili del launcher Epic anteprima (quello nuovo, diverso da Program Files (x86)\\Epic Games\\Launcher): prima un processo Epic in esecuzione fuori dalla cartella del vecchio client,
        /// poi gli .exe con "epic" o "launcher" nel nome sotto %LocalAppData%\\Epic Games e Program Files\\Epic Games (esclusa la cartella del vecchio client).
        /// </summary>
        static List<string> NewEpicExes()
        {
            var list = new List<string>();
            string oldRoot = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Epic Games", "Launcher");
            bool IsOld(string f) => f.StartsWith(oldRoot, StringComparison.OrdinalIgnoreCase);
            try
            {
                foreach (var pr in Process.GetProcesses())
                {
                    try
                    {
                        if (!pr.ProcessName.StartsWith("Epic", StringComparison.OrdinalIgnoreCase)) continue;
                        var f = pr.MainModule.FileName;
                        if (!IsOld(f) && !Regex.IsMatch(Path.GetFileName(f), "webhelper|crash|unins|helper", RegexOptions.IgnoreCase) && !list.Contains(f)) list.Add(f);
                    }
                    catch { }
                }
            }
            catch { }
            var roots = new List<string>
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Epic Games"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "Epic Games"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Epic Games")
            };
            foreach (var root in roots)
                foreach (var exe in ExesIn(root, 3, false))
                {
                    var n = Path.GetFileName(exe);
                    if (IsOld(exe) || list.Contains(exe)) continue;
                    if (Regex.IsMatch(n, "webhelper|crash|unins|helper|redist|setup|installer", RegexOptions.IgnoreCase)) continue;
                    if (Regex.IsMatch(n, "epic|launcher", RegexOptions.IgnoreCase)) list.Add(exe);
                }
            return list;
        }

        static readonly Dictionary<string, string> IconInfo = new Dictionary<string, string>(); // per la diagnostica: file da cui è stata presa l'icona di ogni client

        /// <summary>Per ogni client installato, l'icona del suo eseguibile (PNG base64). Nessuna immagine è inclusa nel programma.</summary>
        public static Dictionary<string, string> ClientIcons()
        {
            string pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
            string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles);
            var paths = new Dictionary<string, List<string>>();

            var steam = (Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string)?.Replace('/', '\\');
            paths["steam"] = new List<string> { steam == null ? null : Path.Combine(steam, "steam.exe"), Path.Combine(pf86, "Steam", "steam.exe") };

            paths["epic"] = new List<string>
            {
                Path.Combine(pf86, "Epic Games", "Launcher", "Portal", "Binaries", "Win64", "EpicGamesLauncher.exe"),
                Path.Combine(pf86, "Epic Games", "Launcher", "Portal", "Binaries", "Win32", "EpicGamesLauncher.exe")
            };

            var gog = RegStr(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\GOG.com\GalaxyClient\paths", "client");
            paths["gog"] = new List<string> { gog == null ? null : Path.Combine(gog, "GalaxyClient.exe"), Path.Combine(pf86, "GOG Galaxy", "GalaxyClient.exe") };

            var ubi = RegStr(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Ubisoft\Launcher", "InstallDir");
            paths["ubisoft"] = new List<string>
            {
                ubi == null ? null : Path.Combine(ubi, "UbisoftConnect.exe"), ubi == null ? null : Path.Combine(ubi, "upc.exe"),
                Path.Combine(pf86, "Ubisoft", "Ubisoft Game Launcher", "UbisoftConnect.exe"),
                Path.Combine(pf86, "Ubisoft", "Ubisoft Game Launcher", "upc.exe")
            };

            var rock = RegStr(RegistryHive.LocalMachine, RegistryView.Registry64, @"SOFTWARE\WOW6432Node\Rockstar Games\Launcher", "InstallFolder")
                       ?? RegStr(RegistryHive.LocalMachine, RegistryView.Registry32, @"SOFTWARE\Rockstar Games\Launcher", "InstallFolder");
            paths["rockstar"] = new List<string>();
            foreach (var dir in new[] { rock, Path.Combine(pf, "Rockstar Games", "Launcher"), Path.Combine(pf86, "Rockstar Games", "Launcher") })
            {
                if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) continue;
                paths["rockstar"].Add(Path.Combine(dir, "LauncherPatcher.exe")); // è quello a cui puntano i collegamenti creati dall'installazione
                paths["rockstar"].Add(Path.Combine(dir, "Launcher.exe"));
                // se il programma ha un altro nome: prima gli .exe con "launcher" (esclusi patcher/crash/uninstall/helper), poi il più grande
                var exes = ExesIn(dir, 0, false).Where(f => !Regex.IsMatch(Path.GetFileName(f), "crash|unins|helper|updater", RegexOptions.IgnoreCase)).ToList();
                paths["rockstar"].AddRange(exes.Where(f => Regex.IsMatch(Path.GetFileName(f), "launcher", RegexOptions.IgnoreCase)));
                paths["rockstar"].AddRange(exes.OrderByDescending(f => new FileInfo(f).Length));
            }

            paths["ea"] = new List<string>
            {
                Path.Combine(pf, "Electronic Arts", "EA Desktop", "EA Desktop", "EADesktop.exe"),
                Path.Combine(pf86, "Origin", "Origin.exe")
            };

            // Prima di tutto l'eseguibile registrato per il protocollo del client
            var schemes = new Dictionary<string, string[]>
            {
                { "steam", new[] { "steam" } }, { "epic", new[] { "com.epicgames.launcher" } }, { "gog", new[] { "goggalaxy" } },
                { "ubisoft", new[] { "uplay", "ubisoftconnect" } }, { "ea", new[] { "origin2", "link2ea", "origin", "eadesktop" } }
            };
            foreach (var kv in schemes)
                foreach (var sch in kv.Value)
                {
                    var exe = ProtocolExe(sch);
                    if (exe != null) { paths[kv.Key].Insert(0, exe); break; }
                }

            // Epic: se esiste il launcher nuovo (anteprima) ha la precedenza sul vecchio, che può essere rimasto installato
            var newEpic = NewEpicExes();
            if (newEpic.Count > 0) paths["epic"].InsertRange(0, newEpic);

            var result = new Dictionary<string, string>();
            foreach (var kv in paths)
                foreach (var path in kv.Value)
                {
                    if (string.IsNullOrEmpty(path) || !File.Exists(path)) continue;
                    try
                    {
                        var png = IconBase64(path);
                        if (png != null) { result[kv.Key] = png; IconInfo[kv.Key] = path; break; }
                        IconInfo[kv.Key] = "icona vuota: " + path;
                    }
                    catch (Exception ex) { IconInfo[kv.Key] = "errore su " + path + " - " + ex.Message; }
                }
            return result;
        }

        // ----------------------------------------------------------------- Icon
        public static string IconBase64(string path)
        {
            path = Env(path);
            if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null;
            string ext = Path.GetExtension(path).ToLowerInvariant();
            if (ext == ".png" || ext == ".jpg" || ext == ".jpeg")
            {
                // immagine scelta come icona: la porto a 64 px, così resta leggera
                using (var img = Image.FromFile(path))
                using (var bmp = new Bitmap(64, 64))
                using (var gr = Graphics.FromImage(bmp))
                using (var ms = new MemoryStream())
                {
                    gr.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    double k = Math.Min(64.0 / img.Width, 64.0 / img.Height);
                    int w = Math.Max(1, (int)(img.Width * k)), h = Math.Max(1, (int)(img.Height * k));
                    gr.DrawImage(img, (64 - w) / 2, (64 - h) / 2, w, h);
                    bmp.Save(ms, ImageFormat.Png);
                    return Convert.ToBase64String(ms.ToArray());
                }
            }
            if (ext == ".ico")
                using (var ico = new Icon(path, 64, 64))
                using (var bmp = ico.ToBitmap())
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return Convert.ToBase64String(ms.ToArray());
                }
            using (var icon = Icon.ExtractAssociatedIcon(path))
            {
                if (icon == null) return null;
                using (var bmp = icon.ToBitmap())
                using (var ms = new MemoryStream())
                {
                    bmp.Save(ms, ImageFormat.Png);
                    return Convert.ToBase64String(ms.ToArray());
                }
            }
        }
    }
}
