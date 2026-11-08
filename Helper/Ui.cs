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

        /// <summary>Apre "Apri file", ridimensiona (max 900 px sul lato lungo) e restituisce un JPEG in base64.</summary>
        public static string PickImageBase64()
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
                using (var dlg = new OpenFileDialog
                {
                    Title = "Scegli la copertina",
                    Filter = "Immagini (PNG, JPG, BMP, GIF)|*.png;*.jpg;*.jpeg;*.bmp;*.gif|Tutti i file|*.*",
                    CheckFileExists = true
                })
                {
                    owner.Show(); // serve per far comparire la finestra in primo piano
                    if (dlg.ShowDialog(owner) != DialogResult.OK) return null;

                    using (var src = Image.FromFile(dlg.FileName))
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
            });
        }
    }
}
