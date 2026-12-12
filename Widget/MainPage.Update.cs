using System;
using System.Globalization;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Windows.ApplicationModel;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace GameShelf.Widget
{
    /// <summary>Controllo e installazione degli aggiornamenti dal canale GitHub (stabile e beta). Il lavoro vero lo fa l'helper.</summary>
    public sealed partial class MainPage
    {
        sealed class UpdInfo
        {
            public string Tag, Name, Body, Published, Msix, Cer, MsixHash, CerHash, Url;
            public int Build;
            public bool Beta;
        }

        UpdInfo updStable, updBeta, updSel;
        readonly System.Collections.Generic.List<UpdInfo> updAll = new System.Collections.Generic.List<UpdInfo>();
        bool updChecking, updChecked, updBusy;
        string updError, updMsg;
        TextBlock updMsgBlock;

        static int InstalledBuild => Package.Current.Id.Version.Build;
        static string VersionOf(int build) => "1.0." + build;

        static UpdInfo ParseUpd(JToken t, bool beta)
        {
            if (t == null || t.Type != JTokenType.Object) return null;
            return new UpdInfo
            {
                Tag = (string)t["tag"], Url = (string)t["url"], Name = (string)t["name"], Body = (string)t["body"] ?? "", Published = (string)t["published"],
                Msix = (string)t["msix"], Cer = (string)t["cer"], MsixHash = (string)t["msixHash"], CerHash = (string)t["cerHash"],
                Build = (int)t["build"], Beta = beta
            };
        }

        async void CheckUpdatesAsync()
        {
            if (updChecking) return;
            updChecking = true; updError = null;
            if (drawerOpen && pageStack[pageStack.Count - 1] == "update") RenderDrawerPage(-2);
            try
            {
                var r = await HelperBridge.SendAsync(new { cmd = "checkupdate" });
                if (r["error"] != null) throw new Exception((string)r["error"]);
                updStable = ParseUpd(r["stable"], false);
                updBeta = ParseUpd(r["beta"], true);
                updAll.Clear();
                if (r["all"] is JArray arr)
                    foreach (var t in arr) { var u = ParseUpd(t, (bool?)t["pre"] == true); if (u != null) updAll.Add(u); }
                updChecked = true;
            }
            catch (Exception ex)
            {
                updError = ex.Message;
                updChecked = true;
            }
            updChecking = false;
            if (drawerOpen && pageStack[pageStack.Count - 1] == "update") RenderDrawerPage(-2);
        }

        string UpdDate(UpdInfo u) =>
            DateTime.TryParse(u.Published, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal, out var d)
                ? d.ToLocalTime().ToString("d", CultureInfo.CurrentCulture) : "";

        string UpdState(UpdInfo u) =>
            u.Build == InstalledBuild ? Loc.T("installata") : u.Build > InstalledBuild ? Loc.T("più recente") : Loc.T("più vecchia di quella installata");

        void BuildUpdatePage()
        {
            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.F("Versione installata: {0}", VersionOf(InstalledBuild)),
                TextWrapping = TextWrapping.Wrap, FontSize = 14, Opacity = 0.8, Margin = new Thickness(10, 8, 10, 6)
            });

            if (!updChecked && !updChecking) CheckUpdatesAsync();

            string info = null;
            if (updChecking || !updChecked) info = Loc.T("Controllo degli aggiornamenti…");
            else if (updError != null) info = Loc.F("Controllo non riuscito: {0}", updError);
            else if (updStable == null && updBeta == null) info = Loc.T("Nessuna versione trovata.");
            if (info != null)
                DrawerList.Children.Add(new TextBlock { Text = info, TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(10, 8, 10, 8) });

            if (!updChecking && updChecked && updError == null)
            {
                DrawerList.Children.Add(MakeSection(Loc.T("Versioni disponibili")));
                void Row(string label, UpdInfo u)
                {
                    var it = new DItem
                    {
                        Kind = DK.Slot, Text = label, Sub = UpdDate(u) + " · " + UpdState(u), Page = "upd",
                        Value = () => VersionOf(u.Build), On = () => true,
                        Do = () => { updSel = u; updMsg = null; DrawerGo("updatedetail", navIdx); }
                    };
                    DrawerList.Children.Add(MakeRow(it, drawerRows.Count));
                }
                if (updStable != null) Row(Loc.T("Ultima stabile"), updStable);
                else DrawerList.Children.Add(new TextBlock { Text = Loc.T("Nessuna versione stabile pubblicata."), FontSize = 14, Opacity = 0.7, Margin = new Thickness(10, 4, 10, 4) });
                if (updBeta != null) Row(Loc.T("Ultima beta"), updBeta);
                else DrawerList.Children.Add(new TextBlock { Text = Loc.T("Nessuna beta pubblicata."), FontSize = 14, Opacity = 0.7, Margin = new Thickness(10, 4, 10, 4) });
            }

            FooterButton(Loc.T("Ricontrolla"), () => { updChecked = false; updStable = updBeta = null; RenderDrawerPage(-2); }, !updChecking);
        }

        static string CleanNotes(string body)
        {
            if (string.IsNullOrWhiteSpace(body)) return "";
            string t = body.Replace("\r", "");
            t = Regex.Replace(t, @"https?://\S+", "");
            t = Regex.Replace(t, @"^\s{0,3}#{1,6}\s*", "", RegexOptions.Multiline);
            t = Regex.Replace(t, @"^\s*[\*\-]\s+", "• ", RegexOptions.Multiline);
            t = t.Replace("**", "").Replace("`", "");
            t = Regex.Replace(t, @"[ \t]+\n", "\n");
            t = Regex.Replace(t, @"\n{3,}", "\n\n").Trim();
            return t.Length > 3000 ? t.Substring(0, 3000) + "…" : t;
        }

        /// <summary>
        /// Note della versione scelta, più quelle delle versioni intermedie dello stesso canale (stabile o beta) uscite dopo la nostra,
        /// dalla più recente alla più vecchia. Se la versione scelta non è più nuova di quella installata, solo le sue.
        /// </summary>
        string NotesFor(UpdInfo u)
        {
            var list = new System.Collections.Generic.List<UpdInfo>();
            if (u.Build > InstalledBuild)
                foreach (var x in updAll)
                    if (x.Beta == u.Beta && x.Build > InstalledBuild && x.Build <= u.Build) list.Add(x);
            if (!list.Exists(x => x.Build == u.Build)) list.Add(u);
            list.Sort((a, b) => b.Build.CompareTo(a.Build));
            if (list.Count == 1) return CleanNotes(list[0].Body);

            var sb = new System.Text.StringBuilder();
            foreach (var x in list)
            {
                if (sb.Length > 0) sb.Append("\n\n");
                string n = CleanNotes(x.Body);
                sb.Append("— ").Append(VersionOf(x.Build)).Append(" · ").Append(UpdDate(x)).Append(" —\n");
                sb.Append(n.Length == 0 ? Loc.T("Nessuna nota di rilascio per questa versione.") : n);
            }
            string all = sb.ToString();
            return all.Length > 8000 ? all.Substring(0, 8000) + "…" : all;
        }

        void BuildUpdateDetailPage()
        {
            var u = updSel;
            if (u == null) { DrawerGoBack(); return; }

            string state = u.Build == InstalledBuild ? Loc.T("Questa versione è già installata: puoi reinstallarla.")
                : u.Build > InstalledBuild ? Loc.F("Aggiornamento da {0} a {1}.", VersionOf(InstalledBuild), VersionOf(u.Build))
                : Loc.F("Versione precedente a quella installata ({0}).", VersionOf(InstalledBuild));
            DrawerList.Children.Add(new TextBlock { Text = state, TextWrapping = TextWrapping.Wrap, FontSize = 15, Margin = new Thickness(10, 8, 10, 6) });

            DrawerList.Children.Add(MakeSection(Loc.T("Novità")));
            string notes = NotesFor(u);
            DrawerList.Children.Add(new TextBlock
            {
                Text = notes.Length == 0 ? Loc.T("Nessuna nota di rilascio per questa versione.") : notes,
                TextWrapping = TextWrapping.Wrap, FontSize = 14, Opacity = 0.9, Margin = new Thickness(10, 0, 10, 8)
            });

            if (!string.IsNullOrEmpty(u.Url))
                DrawerList.Children.Add(new TextBlock
                {
                    Text = u.Url, TextWrapping = TextWrapping.Wrap, FontSize = 12, Opacity = 0.7, IsTextSelectionEnabled = true,
                    Margin = new Thickness(10, 0, 10, 8)
                });

            DrawerList.Children.Add(new TextBlock
            {
                Text = Loc.T("Certificato e app vengono installati in automatico e i vecchi certificati GameShelf vengono rimossi. Windows chiederà il permesso di amministratore e la Game Bar si chiuderà."),
                TextWrapping = TextWrapping.Wrap, FontSize = 13, Opacity = 0.7, Margin = new Thickness(10, 4, 10, 4)
            });

            updMsgBlock = new TextBlock
            {
                Text = updMsg ?? "", TextWrapping = TextWrapping.Wrap, FontSize = 14, FontWeight = Windows.UI.Text.FontWeights.SemiBold, Margin = new Thickness(10, 6, 10, 8)
            };
            DrawerList.Children.Add(updMsgBlock);

            FooterButton(Loc.T("Annulla"), () => { if (!updBusy) DrawerGoBack(); });
            if (!string.IsNullOrEmpty(u.Url))
                FooterButton(Loc.T("Release"), async () =>
                {
                    try { await HelperBridge.SendAsync(new { cmd = "launch", kind = "uri", target = u.Url, args = "", workDir = "" }); }
                    catch (Exception ex) { SetUpdMsg(Loc.F("Impossibile aprire la pagina: {0}", ex.Message)); }
                });
            FooterButton(Loc.T(u.Build == InstalledBuild ? "Reinstalla" : u.Build > InstalledBuild ? "Aggiorna" : "Installa questa versione"), () => StartInstall(u));
        }

        void SetUpdMsg(string t)
        {
            updMsg = t;
            if (updMsgBlock != null) updMsgBlock.Text = t ?? "";
        }

        async void StartInstall(UpdInfo u)
        {
            if (updBusy) return;
            updBusy = true;
            try
            {
                SetUpdMsg(Loc.T("Scarico l'aggiornamento…"));
                var r = await HelperBridge.SendAsync(new { cmd = "downloadupdate", msix = u.Msix, cer = u.Cer, msixHash = u.MsixHash, cerHash = u.CerHash });
                if (r["error"] != null) throw new Exception((string)r["error"]);
                while (true)
                {
                    await Task.Delay(700);
                    var st = await HelperBridge.SendAsync(new { cmd = "updatestatus" });
                    if (st["error"] != null && (string)st["phase"] == null) throw new Exception((string)st["error"]);
                    string ph = (string)st["phase"];
                    if (ph == "error") throw new Exception((string)st["error"]);
                    if (ph == "ready") break;
                    long done = (long?)st["done"] ?? 0, total = (long?)st["total"] ?? 0;
                    SetUpdMsg(total > 0 ? Loc.F("Scarico l'aggiornamento… {0}%", done * 100 / total) : Loc.T("Scarico l'aggiornamento…"));
                }
                SetUpdMsg(Loc.T("Conferma la richiesta di Windows per completare l'installazione…"));
                var a = await HelperBridge.SendAsync(new { cmd = "applyupdate", version = VersionOf(u.Build) });
                if (a["error"] != null) throw new Exception((string)a["error"]);
                SetUpdMsg(Loc.T("Installazione in corso. La Game Bar si chiuderà: riaprila con Win + G tra qualche secondo."));
            }
            catch (Exception ex)
            {
                SetUpdMsg(Loc.F("Aggiornamento non riuscito: {0}", ex.Message));
            }
            finally { updBusy = false; }
        }
    }
}
