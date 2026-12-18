using System;
using System.IO;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using System.Threading;
using System.Windows.Forms;

namespace GameShelf.Helper
{
    /// <summary>
    /// Funzioni che il widget UWP non riesce a fare quando è dentro la Game Bar:
    /// leggere gli appunti e scegliere un file immagine.
    /// </summary>
    static class Ui
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extra);

        /// <summary>Preme Win+G: con la Game Bar aperta la chiude (è la scorciatoia predefinita di Windows).</summary>
        public static void ToggleGameBar()
        {
            const byte Win = 0x5B, G = 0x47;
            const uint Up = 2;
            keybd_event(Win, 0, 0, UIntPtr.Zero);
            keybd_event(G, 0, 0, UIntPtr.Zero);
            keybd_event(G, 0, Up, UIntPtr.Zero);
            keybd_event(Win, 0, Up, UIntPtr.Zero);
        }

        // Chiude i processi della Game Bar e la riapre. Lo fa un cmd separato: se il widget (e l'helper con lui) si chiude, la sequenza continua
        public static void RestartGameBar()
        {
            var psi = new System.Diagnostics.ProcessStartInfo("cmd.exe",
                "/c ping -n 2 127.0.0.1 >nul & taskkill /f /im GameBar.exe /im GameBarFTServer.exe >nul 2>&1 & ping -n 3 127.0.0.1 >nul & start \"\" ms-gamebar:")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            System.Diagnostics.Process.Start(psi);
        }

        static T RunSta<T>(Func<T> f)
        {
            T result = default(T);
            Exception error = null;
            var t = new Thread(() =>
            {
                try { result = f(); }
                catch (Exception ex) { error = ex; }
            });
            t.SetApartmentState(ApartmentState.STA);
            t.Start();
            t.Join();
            if (error != null) throw error;
            return result;
        }

        public static void SetClipboard(string text) =>
            RunSta<object>(() => { Clipboard.SetText(text ?? ""); return null; });

        public static string ClipboardText() =>
            RunSta(() => Clipboard.ContainsText() ? Clipboard.GetText() : null);

        /// <summary>Finestra di dialogo di sistema in primo piano (il widget nella Game Bar non può aprirle da solo).</summary>
        static T WithOwner<T>(Func<Form, T> f)
        {
            return RunSta(() =>
            {
                using (var owner = new Form
                {
                    TopMost = true,
                    ShowInTaskbar = false,
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-32000, -32000),
                    Size = new Size(1, 1)
                })
                {
                    owner.Show();
                    return f(owner);
                }
            });
        }

        /// <summary>"Salva con nome": scrive un file di testo (UTF-8) e restituisce il percorso, o null se annullato.</summary>
        /// <summary>Salva un'immagine (base64) dove sceglie l'utente.</summary>
        public static string SaveImage(string fileName, string base64)
        {
            return WithOwner(owner =>
            {
                string ext = Path.GetExtension(fileName ?? "").TrimStart('.').ToLowerInvariant();
                if (ext.Length == 0) ext = "jpg";
                using (var dlg = new SaveFileDialog
                {
                    Title = "Salva immagine", FileName = fileName, DefaultExt = ext,
                    Filter = "Immagine (*." + ext + ")|*." + ext + "|Tutti i file (*.*)|*.*", OverwritePrompt = true,
                    InitialDirectory = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)
                })
                {
                    if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                    File.WriteAllBytes(dlg.FileName, Convert.FromBase64String(base64 ?? ""));
                    return dlg.FileName;
                }
            });
        }

        public static string SaveText(string fileName, string text)
        {
            return WithOwner(owner =>
            {
                using (var dlg = new SaveFileDialog
                {
                    Title = "Esporta",
                    FileName = fileName,
                    Filter = fileName != null && fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                        ? "File GameShelf (*.json)|*.json" : "File di testo (*.txt)|*.txt",
                    OverwritePrompt = true
                })
                {
                    if (dlg.ShowDialog(owner) != DialogResult.OK) return null;
                    File.WriteAllText(dlg.FileName, text ?? "", new System.Text.UTF8Encoding(true));
                    return dlg.FileName;
                }
            });
        }

        /// <summary>Salva un file di testo sul Desktop dell'utente (anche se Windows lo ha spostato altrove); senza Desktop usa Documenti. Non sovrascrive.</summary>
        public static string SaveToDesktop(string fileName, string text)
        {
            string dir = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) dir = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
            fileName = Path.GetFileName(fileName);
            string path = Path.Combine(dir, fileName);
            for (int i = 2; File.Exists(path); i++)
                path = Path.Combine(dir, Path.GetFileNameWithoutExtension(fileName) + " (" + i + ")" + Path.GetExtension(fileName));
            File.WriteAllText(path, text ?? "", new System.Text.UTF8Encoding(true));
            return path;
        }

        /// <summary>"Apri file": legge un file di testo, o null se annullato.</summary>
        public static string OpenText()
        {
            return WithOwner(owner =>
            {
                using (var dlg = new OpenFileDialog
                {
                    Title = "Importa",
                    Filter = "File GameShelf (*.json;*.txt)|*.json;*.txt|Tutti i file|*.*",
                    CheckFileExists = true
                })
                    return dlg.ShowDialog(owner) == DialogResult.OK ? File.ReadAllText(dlg.FileName, System.Text.Encoding.UTF8) : null;
            });
        }

        /// <summary>Finestra "Apri file" in primo piano: restituisce ciò che fa <paramref name="read"/> col file scelto, o null se si annulla.</summary>
        static string PickFile(string title, string filter, Func<string, string> read)
        {
            return RunSta(() =>
            {
                using (var owner = new Form
                {
                    TopMost = true,
                    ShowInTaskbar = false,
                    FormBorderStyle = FormBorderStyle.None,
                    StartPosition = FormStartPosition.Manual,
                    Location = new Point(-32000, -32000),
                    Size = new Size(1, 1)
                })
                using (var dlg = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true })
                {
                    owner.Show(); // serve per far comparire la finestra in primo piano
                    return dlg.ShowDialog(owner) == DialogResult.OK ? read(dlg.FileName) : null;
                }
            });
        }

        const string ImageFilter = "Immagini (PNG, JPG, BMP, GIF)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Tutti i file|*.*";
        const string IconFilter = "Programmi e immagini (EXE, ICO, PNG, JPG)|*.exe;*.ico;*.png;*.jpg;*.jpeg|Tutti i file|*.*";
        const string ExeFilter = "Programmi (*.exe)|*.exe|Tutti i file|*.*";

        // Le finestre di scelta restituiscono solo il percorso: il contenuto si legge dopo con ImageBase64 / GifBase64.
        public static string PickImagePath() => PickFile("Scegli la copertina", ImageFilter, file => file);
        public static string PickIconPath() => PickFile("Scegli il file da cui prendere l'icona", IconFilter, file => file);
        public static string PickExePath() => PickFile("Scegli il programma", ExeFilter, file => file);

        public static string ImageBase64(string file)
        {
            using (var src = Image.FromFile(file))
            {
                double k = Math.Min(1.0, 900.0 / Math.Max(src.Width, src.Height));
                int w = Math.Max(1, (int)(src.Width * k)), h = Math.Max(1, (int)(src.Height * k));
                using (var bmp = new Bitmap(w, h))
                {
                    using (var g = Graphics.FromImage(bmp))
                    {
                        g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                        g.DrawImage(src, 0, 0, w, h);
                    }
                    var jpeg = ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg");
                    using (var ps = new EncoderParameters(1))
                    using (var ms = new MemoryStream())
                    {
                        ps.Param[0] = new EncoderParameter(Encoder.Quality, 90L);
                        bmp.Save(ms, jpeg, ps);
                        return Convert.ToBase64String(ms.ToArray());
                    }
                }
            }
        }

        const long MaxGifBytes = 8L * 1024 * 1024;

        /// <summary>Sceglie una GIF animata e la restituisce così com'è (senza ricomprimerla) in base64.</summary>

        public static string PickGifPath() => PickFile("Scegli la GIF animata", "GIF animata (*.gif)|*.gif", file => file);

        public static string GifBase64(string file)
        {
            if (new FileInfo(file).Length > MaxGifBytes) throw new InvalidOperationException("La GIF supera gli 8 MB: scegline una più leggera.");
            return Convert.ToBase64String(File.ReadAllBytes(file));
        }
    }
}
