using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace GameShelf.Helper
{
    /// <summary>
    /// Auto-aggiornamento dal canale GitHub: elenca le ultime release (stabile e beta), scarica certificato e MSIX,
    /// poi un PowerShell con permessi di amministratore pulisce i vecchi certificati "CN=GameShelf", installa quello nuovo e il pacchetto.
    /// </summary>
    static class Updater
    {
        const string Repo = "Ubro92/GameShelf";
        const string DownloadPrefix = "https://github.com/" + Repo + "/releases/download/";

        static string phase = "idle", error;
        static long done, total;
        static string msixPath, cerPath, msixHash, cerHash;

        static string WorkDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "GameShelfUpdate");

        static HttpWebRequest Request(string url)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var rq = (HttpWebRequest)WebRequest.Create(url);
            rq.UserAgent = "GameShelf-Updater";
            rq.Accept = "application/vnd.github+json";
            rq.Timeout = 20000;
            rq.ReadWriteTimeout = 30000;
            return rq;
        }

        // ------------------------------------------------------------- elenco delle release
        public static string Check()
        {
            string json;
            using (var resp = Request("https://api.github.com/repos/" + Repo + "/releases?per_page=30").GetResponse())
            using (var rd = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                json = rd.ReadToEnd();

            JObject stable = null, beta = null;
            var all = new JArray();
            foreach (JObject r in JArray.Parse(json))
            {
                if ((bool?)r["draft"] == true) continue;
                var info = Info(r);
                if (info == null) continue;
                bool pre = (bool?)r["prerelease"] == true;
                info["pre"] = pre;
                all.Add(info);
                int build = (int)info["build"];
                if (pre) { if (beta == null || build > (int)beta["build"]) beta = info; }
                else { if (stable == null || build > (int)stable["build"]) stable = info; }
            }
            // "all" serve al widget per elencare le note di tutte le versioni intermedie dello stesso canale
            return JsonConvert.SerializeObject(new { stable, beta, all });
        }

        static JObject Info(JObject r)
        {
            var assets = r["assets"] as JArray;
            if (assets == null) return null;
            JToken msix = null, cer = null;
            int build = 0;
            foreach (var a in assets)
            {
                string name = (string)a["name"] ?? "";
                var m = Regex.Match(name, @"^GameShelf_1\.0\.(\d+)\.0_x64\.msix$");
                if (m.Success) { msix = a; build = int.Parse(m.Groups[1].Value); }
                else if (name == "GameShelf.cer") cer = a;
            }
            if (msix == null || cer == null) return null;
            return new JObject
            {
                ["tag"] = (string)r["tag_name"],
                ["url"] = (string)r["html_url"],
                ["name"] = (string)r["name"],
                ["build"] = build,
                ["body"] = (string)r["body"] ?? "",
                ["published"] = (string)r["published_at"],
                ["msix"] = (string)msix["browser_download_url"],
                ["cer"] = (string)cer["browser_download_url"],
                ["msixHash"] = Digest((string)msix["digest"]),
                ["cerHash"] = Digest((string)cer["digest"]),
                ["size"] = (long?)msix["size"] ?? 0L
            };
        }

        static string Digest(string d) => !string.IsNullOrEmpty(d) && d.StartsWith("sha256:") ? d.Substring(7).ToUpperInvariant() : "";

        // ------------------------------------------------------------- scaricamento (in background: il widget interroga lo stato)
        public static void StartDownload(string msixUrl, string cerUrl, string expectMsix, string expectCer)
        {
            if (phase == "downloading") return;
            if (msixUrl == null || cerUrl == null || !msixUrl.StartsWith(DownloadPrefix) || !cerUrl.StartsWith(DownloadPrefix))
                throw new InvalidOperationException("Indirizzo di scaricamento non valido.");

            phase = "downloading"; error = null; done = 0; total = 0;
            Program.Hold(1);
            Task.Run(() =>
            {
                try
                {
                    string dir = WorkDir;
                    if (Directory.Exists(dir)) Directory.Delete(dir, true);
                    Directory.CreateDirectory(dir);
                    cerPath = Path.Combine(dir, "GameShelf.cer");
                    msixPath = Path.Combine(dir, "GameShelf.msix");
                    cerHash = Download(cerUrl, cerPath, false);
                    msixHash = Download(msixUrl, msixPath, true);
                    if (!string.IsNullOrEmpty(expectCer) && !string.Equals(expectCer, cerHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Il certificato scaricato non corrisponde a quello pubblicato.");
                    if (!string.IsNullOrEmpty(expectMsix) && !string.Equals(expectMsix, msixHash, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("Il pacchetto scaricato non corrisponde a quello pubblicato.");
                    phase = "ready";
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    phase = "error";
                }
                finally { Program.Hold(-1); }
            });
        }

        static string Download(string url, string path, bool progress)
        {
            var rq = Request(url);
            rq.Accept = "application/octet-stream";
            rq.Timeout = 30000;
            using (var resp = rq.GetResponse())
            using (var input = resp.GetResponseStream())
            using (var output = File.Create(path))
            using (var sha = SHA256.Create())
            {
                if (progress) { total = resp.ContentLength; done = 0; }
                var buf = new byte[81920];
                int n;
                while ((n = input.Read(buf, 0, buf.Length)) > 0)
                {
                    output.Write(buf, 0, n);
                    sha.TransformBlock(buf, 0, n, null, 0);
                    if (progress) done += n;
                }
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "");
            }
        }

        public static string Status() => JsonConvert.SerializeObject(new { phase, error, done, total });

        // ------------------------------------------------------------- installazione (PowerShell elevato)
        const string Script = @"
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.Windows.Forms
function Say($t, $icon) { [void][System.Windows.Forms.MessageBox]::Show($t, 'GameShelf', [System.Windows.Forms.MessageBoxButtons]::OK, $icon) }
try {
  $w = Join-Path $env:SystemRoot 'Temp\GameShelfUpdate'
  if (Test-Path $w) { Remove-Item $w -Recurse -Force }
  New-Item -ItemType Directory -Path $w | Out-Null
  Copy-Item '@MSIX@' (Join-Path $w 'app.msix')
  Copy-Item '@CER@' (Join-Path $w 'app.cer')
  if ((Get-FileHash (Join-Path $w 'app.msix') -Algorithm SHA256).Hash -ne '@MSIXHASH@') { throw 'Il pacchetto e stato alterato dopo il download.' }
  if ((Get-FileHash (Join-Path $w 'app.cer') -Algorithm SHA256).Hash -ne '@CERHASH@') { throw 'Il certificato e stato alterato dopo il download.' }
  $cert = New-Object System.Security.Cryptography.X509Certificates.X509Certificate2((Join-Path $w 'app.cer'))
  if ($cert.Subject -ne 'CN=GameShelf') { throw 'Il certificato non e quello di GameShelf.' }
  $sig = Get-AuthenticodeSignature (Join-Path $w 'app.msix')
  if ($sig.SignerCertificate -and $sig.SignerCertificate.Thumbprint -ne $cert.Thumbprint) { throw 'La firma del pacchetto non corrisponde al certificato.' }
  foreach ($s in 'Cert:\LocalMachine\TrustedPeople', 'Cert:\LocalMachine\Root', 'Cert:\CurrentUser\TrustedPeople') {
    Get-ChildItem $s -ErrorAction SilentlyContinue | Where-Object { $_.Subject -eq 'CN=GameShelf' } | Remove-Item -Force -ErrorAction SilentlyContinue
  }
  Import-Certificate -FilePath (Join-Path $w 'app.cer') -CertStoreLocation 'Cert:\LocalMachine\TrustedPeople' | Out-Null
  Add-AppxPackage -Path (Join-Path $w 'app.msix') -ForceApplicationShutdown -ForceUpdateFromAnyVersion
  Remove-Item $w -Recurse -Force -ErrorAction SilentlyContinue
} catch {
  Say ('Aggiornamento non riuscito: ' + $_.Exception.Message) ([System.Windows.Forms.MessageBoxIcon]::Error)
}
";

        public static void Apply(string version)
        {
            if (phase != "ready" || !File.Exists(msixPath) || !File.Exists(cerPath))
                throw new InvalidOperationException("Il download non è completo.");
            if (!Regex.IsMatch(version ?? "", @"^1\.0\.\d+$")) throw new InvalidOperationException("Versione non valida.");

            string script = Script
                .Replace("@MSIX@", msixPath).Replace("@CER@", cerPath)
                .Replace("@MSIXHASH@", msixHash).Replace("@CERHASH@", cerHash)
                ;
            string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));

            var psi = new ProcessStartInfo("powershell.exe", "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -EncodedCommand " + encoded)
            {
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden
            };
            try { Process.Start(psi); }
            catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) // l'utente ha rifiutato la richiesta di Windows
            {
                throw new InvalidOperationException("Permesso di amministratore negato: aggiornamento annullato.");
            }
        }
    }
}
