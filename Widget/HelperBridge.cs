using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Windows.ApplicationModel;
using Windows.ApplicationModel.AppService;
using Windows.ApplicationModel.Background;
using Windows.Foundation.Collections;

namespace GameShelf.Widget
{
    /// <summary>
    /// Il widget (UWP) fa da server dell'app service "GameShelf.Bridge";
    /// il helper full-trust si connette come client e gli inviamo i comandi.
    /// </summary>
    static class HelperBridge
    {
        static AppServiceConnection conn;
        static BackgroundTaskDeferral deferral;
        static TaskCompletionSource<bool> ready;
        static readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

        /// <summary>Ultimo errore di comunicazione con l'helper (null se l'ultima richiesta è andata bene): lo mostra la Diagnostica.</summary>
        public static string LastError;

        /// <summary>Chiamato da App.OnBackgroundActivated quando il helper si collega.</summary>
        public static void Accept(IBackgroundTaskInstance task, AppServiceTriggerDetails details)
        {
            deferral = task.GetDeferral();
            task.Canceled += (s, r) => { Drop(); };
            conn = details.AppServiceConnection;
            conn.ServiceClosed += (s, e) => Drop();
            ready?.TrySetResult(true);
        }

        static void Drop()
        {
            conn = null;
            deferral?.Complete();
            deferral = null;
        }

        static async Task EnsureAsync()
        {
            await gate.WaitAsync();
            try
            {
                if (conn != null) return;
                ready = new TaskCompletionSource<bool>();
                await FullTrustProcessLauncher.LaunchFullTrustProcessForCurrentAppAsync();
                var done = await Task.WhenAny(ready.Task, Task.Delay(8000));
                if (done != ready.Task) throw new TimeoutException("il helper non risponde");
            }
            finally { gate.Release(); }
        }

        public static async Task<JObject> SendAsync(object request)
        {
            // Il helper si chiude da solo quando è inattivo: se la prima richiesta trova la porta chiusa, lo rilancio e riprovo.
            for (int attempt = 0; ; attempt++)
            {
                if (attempt > 0) await Task.Delay(600 * attempt); // dà tempo a un helper precedente di chiudersi del tutto
                try
                {
                    await EnsureAsync();
                    var c = conn ?? throw new InvalidOperationException("helper non connesso");
                    var resp = await c.SendMessageAsync(new ValueSet { { "json", JsonConvert.SerializeObject(request) } });
                    if (resp.Status != AppServiceResponseStatus.Success)
                        throw new InvalidOperationException(resp.Status.ToString());
                    var json = JObject.Parse((string)resp.Message["json"]);
                    LastError = null;
                    return json;
                }
                catch (Exception ex) when (attempt < 3)
                {
                    LastError = ex.GetType().Name + ": " + ex.Message;
                    Drop();
                }
            }
        }
    }
}
