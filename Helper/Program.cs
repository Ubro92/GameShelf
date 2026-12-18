using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Windows.ApplicationModel.AppService;
using Windows.Foundation.Collections;

namespace GameShelf.Helper
{
    /// <summary>
    /// Processo full-trust del pacchetto. Si collega all'app service del widget
    /// (che fa da server) e risponde ai comandi: scan, launch, icon.
    /// Termina da solo quando il widget chiude la connessione.
    /// </summary>
    static class Program
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        static extern int GetCurrentPackageFamilyName(ref int length, StringBuilder name);

        static string FamilyName()
        {
            int len = 0;
            GetCurrentPackageFamilyName(ref len, null);
            var sb = new StringBuilder(len);
            if (GetCurrentPackageFamilyName(ref len, sb) != 0)
                throw new InvalidOperationException("Il helper va eseguito dal pacchetto, non direttamente.");
            return sb.ToString();
        }

        // Il helper si chiude da solo quando non serve (risparmia RAM): il widget lo rilancia alla richiesta successiva.
        const int IdleSeconds = 60; // il helper resta attivo un minuto: aprire di nuovo il widget non lo fa ripartire ogni volta
        static int busy;
        static long lastActivityTicks = DateTime.UtcNow.Ticks;

        /// <summary>Tiene vivo l'helper durante un'operazione lunga eseguita in background (es. il download di un aggiornamento).</summary>
        internal static void Hold(int delta)
        {
            Interlocked.Add(ref busy, delta);
            Interlocked.Exchange(ref lastActivityTicks, DateTime.UtcNow.Ticks);
        }

        static void Main()
        {
            var closed = new ManualResetEvent(false);
            var conn = new AppServiceConnection
            {
                AppServiceName = "GameShelf.Bridge",
                PackageFamilyName = FamilyName()
            };
            conn.RequestReceived += OnRequest;
            conn.ServiceClosed += (s, e) => closed.Set();

            var status = conn.OpenAsync().AsTask().GetAwaiter().GetResult();
            if (status != AppServiceConnectionStatus.Success) return;

            while (!closed.WaitOne(5000))
            {
                var idle = TimeSpan.FromTicks(DateTime.UtcNow.Ticks - Interlocked.Read(ref lastActivityTicks));
                if (Interlocked.CompareExchange(ref busy, 0, 0) == 0 && idle.TotalSeconds > IdleSeconds) break;
            }
            conn.Dispose();
        }

        static async void OnRequest(AppServiceConnection sender, AppServiceRequestReceivedEventArgs args)
        {
            var deferral = args.GetDeferral();
            Interlocked.Increment(ref busy);
            string reply;
            try
            {
                var req = JObject.Parse((string)args.Request.Message["json"]);
                switch ((string)req["cmd"])
                {
                    case "scan":
                        var sources = req["sources"]?.Select(x => (string)x).ToArray() ?? new string[0];
                        var diag = new System.Collections.Generic.List<string>();
                        var games = Scanners.ScanAll(sources, diag, req["deep"] == null || (bool)req["deep"], req["verify"] == null || (bool)req["verify"]);
                        reply = JsonConvert.SerializeObject(new { games, diag });
                        break;
                    case "launch":
                        reply = Scanners.Launch(req);
                        break;
                    case "setclip":
                        Ui.SetClipboard((string)req["text"]);
                        reply = JsonConvert.SerializeObject(new { ok = true });
                        break;
                    case "clipboard":
                        reply = JsonConvert.SerializeObject(new { text = Ui.ClipboardText() });
                        break;
                    case "savetext":
                        reply = JsonConvert.SerializeObject(new { path = Ui.SaveText((string)req["name"], (string)req["text"]) });
                        break;
                    case "saveimage":
                        reply = JsonConvert.SerializeObject(new { path = Ui.SaveImage((string)req["name"], (string)req["data"]) });
                        break;
                    case "savelog":
                        reply = JsonConvert.SerializeObject(new { path = Ui.SaveToDesktop((string)req["name"], (string)req["text"]) });
                        break;
                    case "opentext":
                        reply = JsonConvert.SerializeObject(new { text = Ui.OpenText() });
                        break;
                    case "pickimagepath":
                        reply = JsonConvert.SerializeObject(new { data = Ui.PickImagePath() });
                        break;
                    case "pickiconpath":
                        reply = JsonConvert.SerializeObject(new { data = Ui.PickIconPath() });
                        break;
                    case "pickexepath":
                        reply = JsonConvert.SerializeObject(new { data = Ui.PickExePath() });
                        break;
                    case "pickgifpath":
                        reply = JsonConvert.SerializeObject(new { data = Ui.PickGifPath() });
                        break;
                    case "readimage":
                    {
                        string p = ((string)req["path"] ?? "").Trim().Trim('"');
                        if (!System.IO.File.Exists(p)) reply = JsonConvert.SerializeObject(new { error = "File non trovato: " + p });
                        else reply = JsonConvert.SerializeObject(new { data = Ui.ImageBase64(p) });
                        break;
                    }
                    case "readgif":
                    {
                        string p = ((string)req["path"] ?? "").Trim().Trim('"');
                        if (!System.IO.File.Exists(p)) reply = JsonConvert.SerializeObject(new { error = "File non trovato: " + p });
                        else if (!p.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) reply = JsonConvert.SerializeObject(new { error = "Non è una GIF: " + p });
                        else reply = JsonConvert.SerializeObject(new { data = Ui.GifBase64(p) });
                        break;
                    }
                    case "closebar":
                        Ui.ToggleGameBar();
                        reply = JsonConvert.SerializeObject(new { ok = true });
                        break;
                    case "restartbar":
                        Ui.RestartGameBar();
                        reply = JsonConvert.SerializeObject(new { ok = true });
                        break;
                    case "checkupdate":
                        reply = Updater.Check();
                        break;
                    case "downloadupdate":
                        Updater.StartDownload((string)req["msix"], (string)req["cer"], (string)req["msixHash"], (string)req["cerHash"]);
                        reply = JsonConvert.SerializeObject(new { ok = true });
                        break;
                    case "updatestatus":
                        reply = Updater.Status();
                        break;
                    case "applyupdate":
                        Updater.Apply((string)req["version"]);
                        reply = JsonConvert.SerializeObject(new { ok = true });
                        break;
                    case "clients":
                        reply = JsonConvert.SerializeObject(new { icons = Scanners.ClientIcons() });
                        break;
                    case "icon":
                        reply = JsonConvert.SerializeObject(new { png = Scanners.IconBase64((string)req["path"]) });
                        break;
                    default:
                        reply = JsonConvert.SerializeObject(new { error = "Comando sconosciuto" });
                        break;
                }
            }
            catch (Exception ex)
            {
                reply = JsonConvert.SerializeObject(new { error = ex.Message });
            }

            try { await args.Request.SendResponseAsync(new ValueSet { { "json", reply } }); }
            finally
            {
                Interlocked.Exchange(ref lastActivityTicks, DateTime.UtcNow.Ticks);
                Interlocked.Decrement(ref busy);
                deferral.Complete();
            }
        }
    }
}
