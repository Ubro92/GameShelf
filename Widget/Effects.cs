using System;
using System.Numerics;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Hosting;
using Windows.UI.Xaml.Media;

namespace GameShelf.Widget
{
    /// <summary>
    /// Effetti animati sopra la copertina (riflesso, zoom, respiro, nebbia, brace, flare, particelle, pioggia, fulmini, vento).
    /// Sono strati disegnati dalla scheda grafica con la composizione di Windows: la copertina non viene modificata
    /// e l'effetto esiste solo finché il gioco è selezionato.
    /// </summary>
    static class Effects
    {
        static readonly Random Rng = new Random();
        static double Level = 1; // intensità dell'effetto in corso di avvio (0,5 bassa, 1 predefinita, 1,5 alta)

        /// <summary>Avvia l'effetto. Restituisce false se la tessera non ha ancora una dimensione.</summary>
        public static bool Start(FrameworkElement root, FrameworkElement art, FrameworkElement host, string kind, double cornerLum = -1, bool flip = false, double level = 1)
        {
            Stop(art, host);
            Level = Math.Max(0.2, Math.Min(2, level));
            float w = (float)host.ActualWidth, h = (float)host.ActualHeight;
            if (w < 20 || h < 20) return false;

            var c = ElementCompositionPreview.GetElementVisual(host).Compositor;
            var layer = c.CreateContainerVisual();
            layer.Size = new Vector2(w, h);
            layer.Clip = c.CreateInsetClip();

            switch (kind)
            {
                case "shine": Shine(c, layer, w, h); break;
                case "zoom": Zoom(c, root, art, w, h, 1.10f, 14); break;
                case "breath": Zoom(c, root, art, w, h, 1.03f, 4); Vignette(c, layer, w, h); break;
                case "fog": Fog(c, layer, w, h); break;
                case "embers": Embers(c, layer, w, h); break;
                case "flare": Flare(c, layer, w, h, cornerLum < 0 ? 0.4 : cornerLum); break;
                case "particles": Particles(c, layer, w, h); break;
                case "snow": Snow(c, layer, w, h); break;
                case "cherry": Cherry(c, layer, w, h); break;
                case "rain": Rain(c, layer, w, h); break;
                case "lightning": Lightning(c, layer, w, h); break;
                case "wind": Drift(c, root, art, w, h, 1.05f, w * 0.014f * (flip ? -1 : 1), 0, 3.6); Wind(c, layer, w, h); break;
                default: return false;
            }

            if (Level < 1) layer.Opacity = (float)Level; // intensità bassa: l'effetto è più tenue; alta: più elementi e movimento più ampio

            if (flip) // "Inverti": l'effetto è specchiato in orizzontale (il Flare arriva così dall'angolo in alto a destra)
            {
                layer.CenterPoint = new Vector3(w / 2, h / 2, 0);
                layer.Scale = new Vector3(-1, 1, 1);
            }
            ElementCompositionPreview.SetElementChildVisual(host, layer);
            return true;
        }

        public static void Stop(FrameworkElement art, FrameworkElement host)
        {
            ElementCompositionPreview.GetElementChildVisual(host)?.Dispose();
            ElementCompositionPreview.SetElementChildVisual(host, null);
            var v = ElementCompositionPreview.GetElementVisual(art);
            v.StopAnimation("Scale");
            v.Scale = Vector3.One;
            ElementCompositionPreview.SetIsTranslationEnabled(art, true);
            v.StopAnimation("Translation.X");
            v.StopAnimation("Translation.Y");
            v.Properties.InsertVector3("Translation", Vector3.Zero);
        }

        // ------------------------------------------------------------------ strati

        /// <summary>Striscia di luce inclinata che attraversa la copertina, poi una pausa.</summary>
        static void Shine(Compositor c, ContainerVisual layer, float w, float h)
        {
            var brush = c.CreateLinearGradientBrush();
            brush.StartPoint = new Vector2(0, 0.5f);
            brush.EndPoint = new Vector2(1, 0.5f);
            brush.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(0, 255, 255, 255)));
            brush.ColorStops.Add(c.CreateColorGradientStop(0.5f, Color.FromArgb(80, 255, 255, 255)));
            brush.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 255, 255, 255)));

            float sw = w * 0.45f, sh = h * 1.8f;
            var band = c.CreateSpriteVisual();
            band.Brush = brush;
            band.Size = new Vector2(sw, sh);
            band.CenterPoint = new Vector3(sw / 2, sh / 2, 0);
            band.RotationAngleInDegrees = 18;
            band.Offset = new Vector3(-sw * 1.5f, -h * 0.4f, 0);

            var move = c.CreateScalarKeyFrameAnimation();
            move.InsertKeyFrame(0f, -sw * 1.5f);
            move.InsertKeyFrame(0.3f, w + sw * 0.5f, c.CreateLinearEasingFunction());
            move.InsertKeyFrame(1f, w + sw * 0.5f);   // pausa prima di ricominciare
            move.Duration = TimeSpan.FromSeconds(5);
            move.IterationBehavior = AnimationIterationBehavior.Forever;
            band.StartAnimation("Offset.X", move);
            layer.Children.InsertAtTop(band);
        }

        /// <summary>Ingrandisce e rimpicciolisce lentamente la copertina (il resto della tessera resta fermo).</summary>
        static void Zoom(Compositor c, FrameworkElement root, FrameworkElement art, float w, float h, float amount, double seconds)
        {
            amount = 1f + (amount - 1f) * (float)Level;
            ElementCompositionPreview.GetElementVisual(root).Clip = c.CreateInsetClip(); // la copertina ingrandita non deve uscire dalla tessera
            var v = ElementCompositionPreview.GetElementVisual(art);
            v.CenterPoint = new Vector3(w / 2, h / 2, 0);
            var grow = c.CreateVector3KeyFrameAnimation();
            grow.InsertKeyFrame(0f, Vector3.One);
            grow.InsertKeyFrame(0.5f, new Vector3(amount, amount, 1), c.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0), new Vector2(0.6f, 1)));
            grow.InsertKeyFrame(1f, Vector3.One, c.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0), new Vector2(0.6f, 1)));
            grow.Duration = TimeSpan.FromSeconds(seconds);
            grow.IterationBehavior = AnimationIterationBehavior.Forever;
            v.StartAnimation("Scale", grow);
        }

        /// <summary>Bordi scuri che pulsano piano, in accordo con lo zoom del "respiro".</summary>
        static void Vignette(Compositor c, ContainerVisual layer, float w, float h)
        {
            var brush = c.CreateRadialGradientBrush();
            brush.EllipseCenter = new Vector2(0.5f, 0.5f);
            brush.EllipseRadius = new Vector2(0.75f, 0.75f);
            brush.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(0, 0, 0, 0)));
            brush.ColorStops.Add(c.CreateColorGradientStop(0.6f, Color.FromArgb(0, 0, 0, 0)));
            brush.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(150, 0, 0, 0)));

            var shade = c.CreateSpriteVisual();
            shade.Brush = brush;
            shade.Size = new Vector2(w, h);
            var pulse = c.CreateScalarKeyFrameAnimation();
            pulse.InsertKeyFrame(0f, 0.25f);
            pulse.InsertKeyFrame(0.5f, 1f, c.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0), new Vector2(0.6f, 1)));
            pulse.InsertKeyFrame(1f, 0.25f, c.CreateCubicBezierEasingFunction(new Vector2(0.4f, 0), new Vector2(0.6f, 1)));
            pulse.Duration = TimeSpan.FromSeconds(4);
            pulse.IterationBehavior = AnimationIterationBehavior.Forever;
            shade.StartAnimation("Opacity", pulse);
            layer.Children.InsertAtTop(shade);
        }

        static float R(float a, float b) => a + (float)Rng.NextDouble() * (b - a);

        static ScalarKeyFrameAnimation Forever(Compositor c, double seconds, double delay = 0)
        {
            var a = c.CreateScalarKeyFrameAnimation();
            a.Duration = TimeSpan.FromSeconds(seconds);
            a.DelayTime = TimeSpan.FromSeconds(delay);
            a.IterationBehavior = AnimationIterationBehavior.Forever;
            return a;
        }

        static CubicBezierEasingFunction Soft(Compositor c) => c.CreateCubicBezierEasingFunction(new Vector2(0.37f, 0), new Vector2(0.63f, 1));

        /// <summary>
        /// Animazione ciclica con fase iniziale: ogni elemento parte già a metà del suo percorso, così all'avvio la scena è piena
        /// e il ritorno al punto di partenza avviene quando l'elemento è invisibile (nessuno scatto). I punti sono (momento 0..1, valore).
        /// </summary>
        static ScalarKeyFrameAnimation Loop(Compositor c, double seconds, float phase, params (float u, float v)[] pts)
        {
            float V(float u)
            {
                for (int i = 1; i < pts.Length; i++)
                    if (u <= pts[i].u) return pts[i - 1].v + (pts[i].v - pts[i - 1].v) * (u - pts[i - 1].u) / Math.Max(1e-5f, pts[i].u - pts[i - 1].u);
                return pts[pts.Length - 1].v;
            }
            var a = c.CreateScalarKeyFrameAnimation();
            a.Duration = TimeSpan.FromSeconds(seconds);
            a.IterationBehavior = AnimationIterationBehavior.Forever;
            a.InsertKeyFrame(0f, V(phase));
            foreach (var q in pts)
                if (q.u > phase + 1e-3f) a.InsertKeyFrame(Math.Min(1f, q.u - phase), q.v);
            if (phase > 1e-3f)
            {
                float t0 = 1 - phase;
                foreach (var q in pts)
                    if (q.u < phase - 1e-3f) a.InsertKeyFrame(Math.Min(0.999f, t0 + q.u + 0.001f), q.v);
                a.InsertKeyFrame(1f, V(phase));
            }
            return a;
        }

        static readonly (float, float)[] EmberFade = { (0f, 0f), (0.1f, 1f), (0.28f, 0.5f), (0.42f, 1f), (0.6f, 0.6f), (0.8f, 0.8f), (1f, 0f) };

        /// <summary>Banchi di nebbia chiara e ampia che scorrono su tutta la copertina, in entrambi i versi.</summary>
        static void Fog(Compositor c, ContainerVisual layer, float w, float h)
        {
            for (int i = 0; i < 6; i++)
            {
                float sw = w * R(1.1f, 1.7f), sh = h * R(0.4f, 0.7f);
                var brush = c.CreateRadialGradientBrush(); // centro pieno che resta tale fin quasi ai bordi, così la nebbia si distribuisce
                brush.EllipseCenter = new Vector2(0.5f, 0.5f);
                brush.EllipseRadius = new Vector2(0.5f, 0.5f);
                brush.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(62, 232, 238, 244)));
                brush.ColorStops.Add(c.CreateColorGradientStop(0.55f, Color.FromArgb(46, 232, 238, 244)));
                brush.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 232, 238, 244)));
                var blob = c.CreateSpriteVisual();
                blob.Brush = brush;
                blob.Size = new Vector2(sw, sh);
                blob.Offset = new Vector3(0, R(-0.2f, 0.8f) * h, 0);
                bool right = i % 3 != 0;
                blob.StartAnimation("Offset.X", Loop(c, R(8, 15), R(0, 1), (0f, right ? -sw : w), (1f, right ? w : -sw)));
                layer.Children.InsertAtTop(blob);
            }
        }

        /// <summary>Pioggia a tre profondità: gocce lontane sottili e fievoli, vicine lunghe e veloci, con un velo scuro e foschia in basso.</summary>
        static void Rain(Compositor c, ContainerVisual layer, float w, float h)
        {
            var tint = c.CreateSpriteVisual();
            tint.Brush = c.CreateColorBrush(Color.FromArgb(45, 8, 16, 32));
            tint.Size = new Vector2(w, h);
            layer.Children.InsertAtTop(tint);

            var brush = c.CreateLinearGradientBrush();
            brush.StartPoint = new Vector2(0, 0); brush.EndPoint = new Vector2(0, 1);
            brush.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(0, 205, 222, 240)));
            brush.ColorStops.Add(c.CreateColorGradientStop(0.75f, Color.FromArgb(235, 205, 222, 240)));
            brush.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 205, 222, 240)));

            //            gocce, lunghezza, spessore, opacità, durata della caduta
            foreach (var (count, lenMin, lenMax, thick, alpha, secMin, secMax) in new[]
            {
                (44, 0.05f, 0.08f, 0.9f, 0.28f, 0.75f, 1.0f),
                (30, 0.09f, 0.14f, 1.3f, 0.45f, 0.5f, 0.65f),
                (14, 0.16f, 0.24f, 1.9f, 0.65f, 0.36f, 0.46f)
            })
                for (int i = 0, total = (int)Math.Round(count * Area(w, h)); i < total; i++)
                {
                    float len = h * R(lenMin, lenMax), slope = R(0.2f, 0.28f); // inclinazione leggermente diversa per goccia
                    var d = c.CreateSpriteVisual();
                    d.Brush = brush;
                    d.Size = new Vector2(thick, len);
                    d.CenterPoint = new Vector3(thick / 2, len / 2, 0);
                    d.RotationAngleInDegrees = -(float)(Math.Atan(slope) * 180 / Math.PI);
                    d.Opacity = alpha * R(0.8f, 1.2f);

                    float x0 = R(-h * slope, w), phase = R(0, 1);
                    double secs = R(secMin, secMax);
                    d.StartAnimation("Offset.X", Loop(c, secs, phase, (0f, x0), (1f, x0 + (h + 2 * len) * slope)));
                    d.StartAnimation("Offset.Y", Loop(c, secs, phase, (0f, -len), (1f, h + len)));
                    layer.Children.InsertAtTop(d);
                }

            var mist = c.CreateLinearGradientBrush();
            mist.StartPoint = new Vector2(0, 1); mist.EndPoint = new Vector2(0, 0);
            mist.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(70, 190, 205, 225)));
            mist.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 190, 205, 225)));
            var ground = c.CreateSpriteVisual();
            ground.Brush = mist;
            ground.Size = new Vector2(w, h * 0.25f);
            ground.Offset = new Vector3(0, h * 0.75f, 0);
            layer.Children.InsertAtTop(ground);
        }

        /// <summary>Raffiche: sottili strisce chiare che attraversano la copertina da sinistra a destra.</summary>
        static void Wind(Compositor c, ContainerVisual layer, float w, float h)
        {
            var brush = c.CreateLinearGradientBrush();
            brush.StartPoint = new Vector2(0, 0.5f); brush.EndPoint = new Vector2(1, 0.5f);
            brush.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(0, 255, 255, 255)));
            brush.ColorStops.Add(c.CreateColorGradientStop(0.6f, Color.FromArgb(170, 255, 255, 255)));
            brush.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 255, 255, 255)));

            for (int i = 0; i < 16; i++)
            {
                float len = w * R(0.25f, 0.6f);
                var s = c.CreateSpriteVisual();
                s.Brush = brush;
                s.Size = new Vector2(len, R(1.2f, 2.2f));
                s.RotationAngleInDegrees = R(-2, 4);
                s.Opacity = R(0.25f, 0.6f);
                float y = R(0, h);
                var run = c.CreateVector3KeyFrameAnimation();
                run.InsertKeyFrame(0f, new Vector3(-len, y, 0));
                run.InsertKeyFrame(1f, new Vector3(w + len, y + R(-8, 8), 0), c.CreateLinearEasingFunction());
                run.Duration = TimeSpan.FromSeconds(R(0.9f, 1.9f));
                run.DelayTime = TimeSpan.FromSeconds(R(0, 2.5f));
                run.IterationBehavior = AnimationIterationBehavior.Forever;
                s.StartAnimation("Offset", run);
                layer.Children.InsertAtTop(s);
            }
        }

        /// <summary>Quanto è grande la tessera rispetto a una copertina verticale tipica: serve a tenere la stessa densità di elementi nei tre formati.</summary>
        static float Area(float w, float h) => Math.Max(0.5f, Math.Min(2.5f, w * h / 60000f)) * (float)Level;

        // ------------------------------------------------------------------ immagini usate dagli effetti (caricate una volta sola)

        static LoadedImageSurface fireSheet, smokeSheet, smokeSide;

        /// <summary>Pennello con una delle immagini in Assets, stirata a riempire lo strato.</summary>
        static CompositionSurfaceBrush Surface(Compositor c, ref LoadedImageSurface cache, string file)
        {
            if (cache == null) cache = LoadedImageSurface.StartLoadFromUri(new Uri("ms-appx:///Assets/" + file));
            var b = c.CreateSurfaceBrush(cache);
            b.Stretch = CompositionStretch.Fill;
            return b;
        }

        static Color Col(double alpha, byte r, byte g, byte b) => Color.FromArgb((byte)Math.Round(Math.Max(0, Math.Min(1, alpha)) * 255), r, g, b);

        static SpriteVisual Fill(Compositor c, ContainerVisual layer, CompositionBrush brush, float x, float y, float w, float h)
        {
            var s = c.CreateSpriteVisual();
            s.Brush = brush;
            s.Size = new Vector2(w, h);
            s.Offset = new Vector3(x, y, 0);
            layer.Children.InsertAtTop(s);
            return s;
        }

        static CompositionLinearGradientBrush VGradient(Compositor c, bool bottomUp, params (float o, Color col)[] stops)
        {
            var g = c.CreateLinearGradientBrush();
            g.StartPoint = new Vector2(0, bottomUp ? 1 : 0); g.EndPoint = new Vector2(0, bottomUp ? 0 : 1);
            foreach (var (o, col) in stops) g.ColorStops.Add(c.CreateColorGradientStop(o, col));
            return g;
        }

        static CompositionRadialGradientBrush Radial(Compositor c, float cx, float cy, float rx, float ry, params (float o, Color col)[] stops)
        {
            var g = c.CreateRadialGradientBrush();
            g.EllipseCenter = new Vector2(cx, cy); g.EllipseRadius = new Vector2(rx, ry);
            foreach (var (o, col) in stops) g.ColorStops.Add(c.CreateColorGradientStop(o, col));
            return g;
        }

        /// <summary>
        /// Brace: un vero fuoco sul fondo (sequenza di 40 fotogrammi di fiamme turbolente, in ciclo perfetto, su due strati sfasati e
        /// specchiati e semitrasparenti), con un alone rosso, fumo nero che sale, puntini dorati lenti e scintille che scoppiettano.
        /// </summary>
        static void Embers(Compositor c, ContainerVisual layer, float w, float h)
        {
            bool wide = w > h * 1.25f;
            float hb = h * (wide ? 0.29f : 0.21f);

            // bordi che si scuriscono e arrossano, alone rosso dal basso
            Fill(c, layer, Radial(c, 0.5f, 0.45f, 0.85f, 0.85f, (0.55f, Col(0, 0, 0, 0)), (1f, Col(0.55, 10, 0, 0))), 0, 0, w, h);
            Fill(c, layer, VGradient(c, true, (0f, Col(0.34, 150, 25, 0)), (0.45f, Col(0.22, 110, 15, 0)), (0.85f, Col(0, 60, 0, 0)), (1f, Col(0, 60, 0, 0))), 0, 0, w, h);

            // fumo nero: nasce dalle fiamme, denso in basso, e sale sfumandosi (sequenza di 60 fotogrammi, 10x6)
            Frames(c, layer, ref smokeSheet, "smoke_sheet.png", 256, 192, 10, 6, 60, w, h * 0.62f, 0, h * 0.38f, 0.85f, false, 8, 0);
            Frames(c, layer, ref smokeSheet, "smoke_sheet.png", 256, 192, 10, 6, 60, w, h * 0.46f, 0, h * 0.54f, 0.55f, true, 9, 30);

            // alone caldo: giallo al centro delle fiamme, poi rosso, che si dissolve piano salendo
            Fill(c, layer, Radial(c, 0.5f, 1f, 0.75f, 0.62f,
                (0f, Col(0.46, 255, 196, 70)), (0.3f, Col(0.30, 255, 130, 30)), (0.58f, Col(0.16, 225, 60, 12)), (1f, Col(0, 200, 40, 0))), 0, 0, w, h);

            // fumo ai lati: colonne che salgono molto in alto e si dissolvono verso il centro (vignetta fumosa)
            float sw = w * (wide ? 0.3f : 0.45f);
            Frames(c, layer, ref smokeSide, "smoke_side_sheet.png", 192, 256, 10, 6, 60, sw, h * 0.92f, 0, h * 0.08f, 0.65f, false, 8, 12);
            Frames(c, layer, ref smokeSide, "smoke_side_sheet.png", 192, 256, 10, 6, 60, sw, h * 0.92f, w - sw, h * 0.08f, 0.55f, true, 9, 40);

            // fuoco: due strati sfasati e specchiati, bassi e semitrasparenti (sequenza di 40 fotogrammi, 8x5)
            float fh = hb * 1.05f;
            Frames(c, layer, ref fireSheet, "fire_sheet.png", 256, 128, 8, 5, 40, w, fh * 1.2f, 0, h - fh * 1.2f + fh * 0.024f, 0.38f, true, 11, 20);
            Frames(c, layer, ref fireSheet, "fire_sheet.png", 256, 128, 8, 5, 40, w, fh, 0, h - fh + fh * 0.02f, 0.62f, false, 13, 0);

            // puntini dorati che salgono piano, ogni tanto uno più grande e fievole
            var glow = Radial(c, 0.5f, 0.5f, 0.5f, 0.5f,
                (0f, Col(1, 255, 235, 150)), (0.35f, Col(1, 255, 200, 40)), (0.65f, Col(0.35, 255, 140, 10)), (1f, Col(0, 255, 100, 0)));
            for (int i = 0, count = (int)Math.Round(34 * Area(w, h)); i < count; i++)
            {
                bool big = i % 6 == 0;
                float size = big ? R(5, 8) : R(1.8f, 3.6f);
                var e = c.CreateSpriteVisual();
                e.Brush = glow;
                e.Size = new Vector2(size, size);
                float x = R(0, w), y = h * (1 - 0.75f * (float)Math.Pow(Rng.NextDouble(), 1.1)), rise = h * R(0.1f, 0.4f), dx = R(-12, 20), peak = big ? 0.4f : 0.9f, phase = R(0, 1);
                double secs = R(5, 11);
                e.StartAnimation("Offset.Y", Loop(c, secs, phase, (0f, y), (1f, y - rise)));
                e.StartAnimation("Offset.X", Loop(c, secs, phase, (0f, x), (1f, x + dx)));
                e.StartAnimation("Opacity", Loop(c, secs, phase, (0f, 0), (0.15f, peak), (0.4f, peak * 0.5f), (0.6f, peak), (1f, 0)));
                layer.Children.InsertAtTop(e);
            }

            // scintille: lanci brevi e veloci che partono dalle fiamme, salgono ad arco e si spengono, a raffiche irregolari
            var spark = VGradient(c, false, (0f, Col(1, 255, 250, 215)), (0.35f, Col(1, 255, 200, 90)), (1f, Col(0, 255, 110, 20)));
            for (int i = 0, count = (int)Math.Round(10 * Area(w, h)); i < count; i++)
            {
                float len = R(4, 9), th = R(1.1f, 2);
                var e = c.CreateSpriteVisual();
                e.Brush = spark;
                e.Size = new Vector2(th, len);
                e.CenterPoint = new Vector3(th / 2, len / 2, 0);
                float x0 = R(w * 0.05f, w * 0.95f), y0 = h - R(0, hb * 0.55f), up = h * R(0.14f, 0.4f), dx = R(-w * 0.22f, w * 0.22f), phase = R(0, 1);
                double period = R(2.2f, 6.5f);
                e.RotationAngleInDegrees = (float)(Math.Atan2(dx, up) * 180 / Math.PI);
                e.StartAnimation("Offset.X", Loop(c, period, phase, (0f, x0), (0.06f, x0 + dx * 0.55f), (0.17f, x0 + dx), (1f, x0 + dx)));
                e.StartAnimation("Offset.Y", Loop(c, period, phase, (0f, y0), (0.06f, y0 - up), (0.17f, y0 - up * 0.62f), (1f, y0 - up * 0.62f)));
                e.StartAnimation("Opacity", Loop(c, period, phase, (0f, 0), (0.005f, 1), (0.07f, 1), (0.1f, 0.3f), (0.12f, 1), (0.17f, 0), (1f, 0)));
                layer.Children.InsertAtTop(e);
            }
        }

        /// <summary>
        /// Sequenza di fotogrammi: l'immagine è una griglia di fotogrammi; lo strato ne mostra uno alla volta spostando la griglia a scatti.
        /// Ogni fotogramma ha 4 px di bordo ripetuto e lo strato mostra solo la parte interna: così il filtro non prende nulla dal fotogramma
        /// vicino (niente righe). Dall'ultimo si torna al primo senza stacco (il rumore è costruito in ciclo).
        /// </summary>
        static void Frames(Compositor c, ContainerVisual layer, ref LoadedImageSurface cache, string file, int fw, int fhh, int cols, int rows, int n,
                           float w, float h, float x, float y, float opacity, bool flip, double fps, int start)
        {
            const int Pad = 4;
            float cw = fw + 2 * Pad, ch = fhh + 2 * Pad;

            var holder = c.CreateContainerVisual();
            holder.Size = new Vector2(w, h);
            holder.Offset = new Vector3(x, y, 0);
            holder.Clip = c.CreateInsetClip();
            holder.Opacity = opacity;
            if (flip) { holder.CenterPoint = new Vector3(w / 2, 0, 0); holder.Scale = new Vector3(-1, 1, 1); }

            var sheet = c.CreateSpriteVisual();
            sheet.Brush = Surface(c, ref cache, file);
            sheet.Size = new Vector2(cols * cw / fw * w, rows * ch / fhh * h);
            holder.Children.InsertAtTop(sheet);

            var step = c.CreateStepEasingFunction(1);
            var ax = Forever(c, n / fps);
            var ay = Forever(c, n / fps);
            for (int i = 0; i <= n; i++)
            {
                int k = (i % n + start) % n;
                ax.InsertKeyFrame(i / (float)n, -((k % cols) * cw + Pad) / fw * w, step);
                ay.InsertKeyFrame(i / (float)n, -((k / cols) * ch + Pad) / fhh * h, step);
            }
            sheet.StartAnimation("Offset.X", ax);
            sheet.StartAnimation("Offset.Y", ay);
            layer.Children.InsertAtTop(holder);
        }

        /// <summary>
        /// Flare: riflesso solare morbido e semitrasparente da un angolo in alto a sinistra: alone che pulsa, nucleo luminoso, raggi sottili
        /// molto sfumati che respirano, una striscia corta e dischi di riflesso lungo la diagonale (in ordine di colori dello spettro).
        /// Si adatta alla copertina: <paramref name="lum"/> è la luminosità (0-1) dell'angolo da cui parte la luce. Su zone scure l'effetto
        /// si attenua e si ammorbidisce; su zone chiare e dorate i raggi diventano più bianchi e più forti, per non sparire.
        /// </summary>
        static void Flare(Compositor c, ContainerVisual layer, float w, float h, double lum)
        {
            float d = (float)Math.Sqrt(w * w + h * h), sx = w * 0.04f, sy = h * 0.03f, m = Math.Min(w, h);

            var wash = c.CreateLinearGradientBrush();
            wash.StartPoint = new Vector2(0, 0); wash.EndPoint = new Vector2(1, 1);
            wash.ColorStops.Add(c.CreateColorGradientStop(0f, Col(0.2, 255, 196, 110)));
            wash.ColorStops.Add(c.CreateColorGradientStop(0.45f, Col(0.047, 255, 170, 80)));
            wash.ColorStops.Add(c.CreateColorGradientStop(1f, Col(0, 255, 150, 70)));
            Fill(c, layer, wash, 0, 0, w, h);

            CompositionRadialGradientBrush Soft3(byte r, byte g, byte b, double a) =>
                Radial(c, 0.5f, 0.5f, 0.5f, 0.5f, (0f, Col(a, r, g, b)), (0.3f, Col(a * 0.55, r, g, b)), (0.62f, Col(a * 0.18, r, g, b)), (1f, Col(0, r, g, b)));

            Vector3KeyFrameAnimation Pulse3(Vector3 a, Vector3 b, double secs)
            {
                var an = c.CreateVector3KeyFrameAnimation();
                an.Duration = TimeSpan.FromSeconds(secs);
                an.IterationBehavior = AnimationIterationBehavior.Forever;
                an.InsertKeyFrame(0f, a); an.InsertKeyFrame(0.5f, b, Soft(c)); an.InsertKeyFrame(1f, a, Soft(c));
                return an;
            }
            ScalarKeyFrameAnimation PulseOp(float a, float b, double secs)
            {
                var an = Forever(c, secs);
                an.InsertKeyFrame(0f, a); an.InsertKeyFrame(0.5f, b, Soft(c)); an.InsertKeyFrame(1f, a, Soft(c));
                return an;
            }

            // alone: due strati che pulsano sfasati
            var g1 = Fill(c, layer, Soft3(255, 214, 150, 0.78), sx - m * 0.95f, sy - m * 0.95f, m * 1.9f, m * 1.9f);
            g1.CenterPoint = new Vector3(m * 0.95f, m * 0.95f, 0);
            g1.StartAnimation("Scale", Pulse3(new Vector3(0.92f, 0.92f, 1), new Vector3(1.06f, 1.06f, 1), 6));
            g1.StartAnimation("Opacity", PulseOp(0.8f, 1f, 6));
            var g2 = Fill(c, layer, Soft3(255, 246, 224, 0.9), sx - m * 0.4f, sy - m * 0.4f, m * 0.8f, m * 0.8f);
            g2.CenterPoint = new Vector3(m * 0.4f, m * 0.4f, 0);
            g2.StartAnimation("Scale", Pulse3(new Vector3(1.05f, 1.05f, 1), new Vector3(0.9f, 0.9f, 1), 4.5));

            // fasci larghi e molto sfumati che oscillano piano attorno alla sorgente
            var rays = new (float ang, double al, double dur)[] { (-2, 0.8, 13), (10, 0.6, 17), (24, 0.5, 21), (38, 0.38, 15) };
            foreach (var (ang, al, dur) in rays)
            {
                float rw = m * R(0.28f, 0.42f), len = d * 1.25f;
                var ray = Fill(c, layer, Radial(c, 0.5f, 0f, 0.5f, 0.7f,
                    (0f, Col(0.2 * al, 255, 222, 160)), (0.45f, Col(0.09 * al, 255, 206, 134)), (1f, Col(0, 255, 190, 110))), sx - rw / 2, sy, rw, len);
                ray.CenterPoint = new Vector3(rw / 2, 0, 0);
                var rot = Forever(c, dur);
                rot.InsertKeyFrame(0f, ang - 6); rot.InsertKeyFrame(0.5f, ang + 6, Soft(c)); rot.InsertKeyFrame(1f, ang - 6, Soft(c));
                ray.StartAnimation("RotationAngleInDegrees", rot);
                ray.StartAnimation("Opacity", PulseOp(0.55f, 1f, dur * 0.6));
            }

            // striscia orizzontale sfumata (una lente, non una linea)
            float sh = Math.Max(10, m * 0.09f);
            var strip = Fill(c, layer, Radial(c, 0.18f, 0.5f, 0.5f, 0.5f, (0f, Col(0.45, 255, 226, 170)), (0.4f, Col(0.16, 255, 210, 140)), (1f, Col(0, 255, 200, 120))),
                -w * 0.15f, sy - sh / 2, w * 1.5f, sh);
            strip.StartAnimation("Opacity", PulseOp(0.6f, 1f, 7));

            // adattamento alla copertina (luminosità dell'angolo d'origine)
            double kd = lum < 0.3 ? 0.55 + lum / 0.3 * 0.45 : 1;
            double ka = lum > 0.5 ? 1 + Math.Min(0.6, (lum - 0.5) * 2.4) : kd;
            double wh = Math.Max(0, Math.Min(1, (lum - 0.35) / 0.3));
            if (lum < 0.3) layer.Opacity = (float)(0.7 + lum / 0.3 * 0.3);
            Color Rg(byte r, byte g, byte b, double a) =>
                Col(Math.Min(1, a * ka), (byte)(r + (255 - r) * wh * 0.8), (byte)(g + (255 - g) * wh * 0.8), (byte)(b + (255 - b) * wh * 0.8));

            // su copertine chiare: velo bianco attorno alla sorgente
            if (wh > 0)
                Fill(c, layer, Radial(c, 0.5f, 0.5f, 0.5f, 0.5f, (0f, Col(0.34 * wh, 255, 255, 250)), (0.55f, Col(0.12 * wh, 255, 255, 250)), (1f, Col(0, 255, 255, 250))),
                    sx - m * 0.7f, sy - m * 0.7f, m * 1.4f, m * 1.4f);

            // nucleo luminoso che pulsa
            float cs = m * 0.16f;
            var core = Fill(c, layer, Radial(c, 0.5f, 0.5f, 0.5f, 0.5f,
                (0f, Rg(255, 255, 250, 0.95)), (0.35f, Rg(255, 244, 214, 0.55)), (0.7f, Rg(255, 226, 170, 0.14)), (1f, Col(0, 255, 220, 160))),
                sx - cs / 2, sy - cs / 2, cs, cs);
            core.CenterPoint = new Vector3(cs / 2, cs / 2, 0);
            core.StartAnimation("Scale", Pulse3(new Vector3(0.94f, 0.94f, 1), new Vector3(1.08f, 1.08f, 1), 3.6));

            // raggi sottili e molto sfumati che respirano
            var thin = new (float ang, double al, float k, double dur)[]
            {
                (-84, 0.55, 0.9f, 5.2), (-70, 0.4, 1.15f, 4.1), (-56, 0.65, 0.8f, 6.3), (-40, 0.35, 1.2f, 4.7),
                (-26, 0.6, 0.95f, 5.6), (-12, 0.4, 1.1f, 3.9), (-4, 0.5, 0.7f, 6.8)
            };
            foreach (var (ang, al, k, dur) in thin)
            {
                float tw = (float)(Math.Max(5, m * 0.04) * (1 + (1 - kd) * 0.6)), tl = m * (k - 0.3f);
                var tray = Fill(c, layer, Radial(c, 0.5f, 0f, 0.5f, 1f,
                    (0f, Rg(255, 244, 214, al * 0.5)), (0.48f, Rg(255, 232, 180, al * 0.17)), (1f, Col(0, 255, 225, 170))), sx - tw / 2, sy, tw, tl);
                tray.CenterPoint = new Vector3(tw / 2, 0, 0);
                tray.RotationAngleInDegrees = ang;
                tray.StartAnimation("Opacity", PulseOp(0.45f, 1f, dur));
            }

            // striscia corta e morbida dalla sorgente
            var streak = Fill(c, layer, Radial(c, 0f, 0.5f, 1f, 0.5f,
                (0f, Rg(215, 232, 255, 0.42)), (0.45f, Rg(215, 232, 255, 0.14)), (1f, Col(0, 215, 232, 255))), sx, sy - 5, w * 0.5f, 10);
            streak.StartAnimation("Opacity", PulseOp(0.65f, 1f, 5));

            // alone esterno appena percepibile
            Fill(c, layer, Radial(c, 0.5f, 0.5f, 0.5f, 0.5f,
                (0f, Col(0, 210, 225, 255)), (0.86f, Col(0, 210, 225, 255)), (0.93f, Col(0.1, 210, 225, 255)), (1f, Col(0, 210, 225, 255))),
                sx - m * 0.95f, sy - m * 0.95f, m * 1.9f, m * 1.9f);

            // riflessi: dischi morbidi lungo la diagonale, nell'ordine dei colori della luce scomposta
            var ghosts = new (float t, float size, byte r, byte g, byte b)[] { (0.36f, 0.14f, 255, 150, 100), (0.56f, 0.22f, 245, 215, 120), (0.8f, 0.1f, 120, 225, 185), (1.02f, 0.28f, 140, 150, 255) };
            for (int i = 0; i < ghosts.Length; i++)
            {
                var (t, size, r, g, b) = ghosts[i];
                float gs = m * size * 1.8f, gx = sx + (w - sx) * t - gs / 2, gy = sy + (h - sy) * t - gs / 2;
                var e = Fill(c, layer, Radial(c, 0.5f, 0.5f, 0.5f, 0.5f,
                    (0f, Col(0.05, r, g, b)), (0.55f, Col(0.08, r, g, b)), (0.8f, Col(0.17, r, g, b)), (1f, Col(0, r, g, b))), gx, gy, gs, gs);
                float sgn = i % 2 == 0 ? 1 : -1;
                var drift = c.CreateVector3KeyFrameAnimation();
                drift.Duration = TimeSpan.FromSeconds(10 + i * 2);
                drift.IterationBehavior = AnimationIterationBehavior.Forever;
                drift.InsertKeyFrame(0f, new Vector3(gx, gy, 0));
                drift.InsertKeyFrame(0.5f, new Vector3(gx + w * 0.025f * sgn, gy + h * 0.025f * sgn, 0), Soft(c));
                drift.InsertKeyFrame(1f, new Vector3(gx, gy, 0), Soft(c));
                e.StartAnimation("Offset", drift);
                e.StartAnimation("Opacity", PulseOp(0.55f, 1f, 7 + i));
            }
        }

        /// <summary>Cielo scuro con quattro fulmini che lampeggiano a tempi diversi e ravvicinati (lampo di luce e saetta spezzata).</summary>
        static void Lightning(Compositor c, ContainerVisual layer, float w, float h)
        {
            var dim = c.CreateSpriteVisual();
            dim.Brush = c.CreateColorBrush(Color.FromArgb(70, 6, 10, 28));
            dim.Size = new Vector2(w, h);
            layer.Children.InsertAtTop(dim);

            Strike(c, layer, w, h, 2.7, 0.4);
            Strike(c, layer, w, h, 3.9, 1.9);
            Strike(c, layer, w, h, 5.1, 3.3);
            Strike(c, layer, w, h, 6.3, 5.0);
        }

        static void Strike(Compositor c, ContainerVisual layer, float w, float h, double period, double at)
        {
            var group = c.CreateContainerVisual();
            group.Size = new Vector2(w, h);
            group.Opacity = 0;

            var flash = c.CreateSpriteVisual();
            flash.Brush = c.CreateColorBrush(Color.FromArgb(85, 205, 222, 255));
            flash.Size = new Vector2(w, h);
            group.Children.InsertAtTop(flash);

            // saetta: segmenti sottili con un po' di bagliore, dall'alto verso il basso, più un ramo
            float u = Math.Min(w, h);
            var p = new Vector2(w * R(0.2f, 0.8f), 0);
            int steps = 8;
            Vector2 branchFrom = p;
            for (int i = 0; i < steps; i++)
            {
                var q = new Vector2(p.X + R(-u * 0.09f, u * 0.09f), p.Y + h * R(0.6f, 0.9f) / steps);
                Segment(c, group, p, q);
                if (i == 3) branchFrom = q;
                p = q;
            }
            var b = branchFrom;
            float dir = Rng.Next(2) == 0 ? -1 : 1;
            for (int i = 0; i < 3; i++)
            {
                var q = new Vector2(b.X + dir * R(u * 0.03f, u * 0.08f), b.Y + h * R(0.04f, 0.09f));
                Segment(c, group, b, q);
                b = q;
            }

            float f = (float)(at / period), sec = (float)(1 / period); // durate del lampo in secondi, indipendenti dal periodo
            var a = Forever(c, period);
            a.InsertKeyFrame(0f, 0);
            a.InsertKeyFrame(f, 0);
            a.InsertKeyFrame(f + 0.02f * sec, 1);
            a.InsertKeyFrame(f + 0.09f * sec, 0.15f);
            a.InsertKeyFrame(f + 0.16f * sec, 0.9f);
            a.InsertKeyFrame(f + 0.30f * sec, 0);
            a.InsertKeyFrame(1f, 0);
            group.StartAnimation("Opacity", a);
            layer.Children.InsertAtTop(group);
        }

        static void Segment(Compositor c, ContainerVisual group, Vector2 a, Vector2 b)
        {
            float len = Vector2.Distance(a, b);
            float angle = (float)(Math.Atan2(b.Y - a.Y, b.X - a.X) * 180 / Math.PI);
            foreach (var (thick, alpha) in new[] { (7f, (byte)70), (1.6f, (byte)255) })
            {
                var s = c.CreateSpriteVisual();
                s.Brush = c.CreateColorBrush(Color.FromArgb(alpha, 235, 242, 255));
                s.Size = new Vector2(len, thick);
                s.CenterPoint = new Vector3(0, thick / 2, 0);
                s.Offset = new Vector3(a.X, a.Y - thick / 2, 0);
                s.RotationAngleInDegrees = angle;
                group.Children.InsertAtTop(s);
            }
        }

        // ------------------------------------------------------------------ movimento della copertina

        /// <summary>La copertina, un po' ingrandita, oscilla piano in tondo (o su una sola direzione): è la base dell'effetto vento.</summary>
        static void Drift(Compositor c, FrameworkElement root, FrameworkElement art, float w, float h, float scale, float ax, float ay, double seconds)
        {
            scale = 1f + (scale - 1f) * (float)Level;
            ElementCompositionPreview.GetElementVisual(root).Clip = c.CreateInsetClip();
            ElementCompositionPreview.SetIsTranslationEnabled(art, true);
            var v = ElementCompositionPreview.GetElementVisual(art);
            v.CenterPoint = new Vector3(w / 2, h / 2, 0);
            v.Scale = new Vector3(scale, scale, 1);

            ScalarKeyFrameAnimation Wave(float amp, double delay)
            {
                var a = Forever(c, seconds, delay);
                a.InsertKeyFrame(0f, 0);
                a.InsertKeyFrame(0.25f, amp, Soft(c));
                a.InsertKeyFrame(0.5f, 0, Soft(c));
                a.InsertKeyFrame(0.75f, -amp, Soft(c));
                a.InsertKeyFrame(1f, 0, Soft(c));
                return a;
            }
            v.StartAnimation("Translation.X", Wave(ax, 0));
            if (ay > 0) v.StartAnimation("Translation.Y", Wave(ay, seconds / 4));
        }

        /// <summary>Puntini luminosi che salgono ondeggiando e svaniscono, già distribuiti su tutta la copertina fin dall'inizio.</summary>
        static void Particles(Compositor c, ContainerVisual layer, float w, float h)
        {
            for (int i = 0, total = (int)Math.Round(22 * Area(w, h)); i < total; i++)
            {
                float size = R(3, 7);
                var dot = Blob(c, size, size, Color.FromArgb(255, 255, 238, 196), 0.95f);
                dot.Opacity = 0;
                float x = R(0, w), dx = (Rng.NextDouble() < 0.5 ? -1 : 1) * R(10, 26), phase = R(0, 1);
                double secs = R(3.5f, 7);
                dot.StartAnimation("Offset.Y", Loop(c, secs, phase, (0f, h + 8), (1f, -10)));
                dot.StartAnimation("Offset.X", Loop(c, secs, phase, (0f, x), (1f, x + dx)));
                dot.StartAnimation("Opacity", Loop(c, secs, phase, (0f, 0), (0.15f, 1), (0.8f, 1), (1f, 0)));
                layer.Children.InsertAtTop(dot);
            }
        }

        /// <summary>Punti di una curva campionata (momento 0..1, valore), per dare a <see cref="Loop"/> un'oscillazione morbida.</summary>
        static (float u, float v)[] Sample(Func<float, float> f, int steps = 8)
        {
            var p = new (float, float)[steps + 1];
            for (int i = 0; i <= steps; i++) p[i] = (i / (float)steps, f(i / (float)steps));
            return p;
        }

        static (float u, float v)[] Sway(float mid, float amp) => Sample(u => mid + amp * (float)Math.Sin(2 * Math.PI * u));

        static LoadedImageSurface[] petalSheets = new LoadedImageSurface[3];

        /// <summary>
        /// Neve: fiocchi bianchi su tre profondità (piccoli e lenti in lontananza, grandi e più veloci davanti) che scendono
        /// ondeggiando piano, con un velo freddo su tutta la copertina e un po' di foschia sul fondo.
        /// </summary>
        static void Snow(Compositor c, ContainerVisual layer, float w, float h)
        {
            Fill(c, layer, c.CreateColorBrush(Col(0.10, 150, 175, 205)), 0, 0, w, h);
            float slow = Math.Max(0.6f, h / 300f);
            foreach (var (n, a, b, op, s1, s2, sw) in new[] { (46, 1.3f, 2.3f, 0.5f, 10f, 15f, 8f), (28, 2.4f, 3.8f, 0.78f, 7f, 10.5f, 14f), (9, 4.5f, 7f, 0.9f, 4.8f, 6.8f, 22f) })
                for (int i = 0, total = (int)Math.Round(n * Area(w, h)); i < total; i++)
                {
                    float size = R(a, b), secs = R(s1, s2) * slow, phase = R(0, 1), x = R(-sw, w);
                    var brush = Radial(c, 0.5f, 0.5f, 0.5f, 0.5f, (0f, Col(1, 255, 255, 255)), (0.42f, Col(0.85, 255, 255, 255)), (1f, Col(0, 255, 255, 255)));
                    var flake = Fill(c, layer, brush, 0, 0, size, size);
                    flake.Opacity = 0;
                    flake.StartAnimation("Offset.Y", Loop(c, secs, phase, (0f, -size), (1f, h + size)));
                    flake.StartAnimation("Offset.X", Loop(c, R(2.6f, 4.6f), R(0, 1), Sway(x, sw * R(0.6f, 1.2f))));
                    flake.StartAnimation("Opacity", Loop(c, secs, phase, (0f, 0), (0.07f, op), (0.93f, op), (1f, 0)));
                }
            Fill(c, layer, VGradient(c, true, (0f, Col(0.25, 235, 242, 250)), (1f, Col(0, 235, 242, 250))), 0, h * 0.78f, w, h * 0.22f);
        }

        /// <summary>
        /// Ciliegio: petali rosa su due profondità che cadono lentamente, portati un po' di lato, girando su sé stessi
        /// (rotazione continua e petalo che si "gira" come visto di taglio). I petali sono tre immagini in Assets.
        /// </summary>
        static void Cherry(Compositor c, ContainerVisual layer, float w, float h)
        {
            Fill(c, layer, c.CreateColorBrush(Col(0.05, 255, 170, 200)), 0, 0, w, h);
            float basis = Math.Max(6f, Math.Min(w, h) * 0.05f), slow = Math.Max(0.65f, h / 300f);
            int k = 0;
            foreach (var (n, scale, op, s1, s2) in new[] { (15, 0.8f, 0.66f, 9f, 14f), (9, 1.3f, 0.95f, 6.5f, 10f) })
                for (int i = 0, total = (int)Math.Round(n * Area(w, h)); i < total; i++, k++)
                {
                    float size = basis * scale * R(0.8f, 1.35f), secs = R(s1, s2) * slow, phase = R(0, 1), x0 = R(-w * 0.1f, w * 0.95f);
                    int tone = k % 3;
                    var holder = c.CreateContainerVisual();   // lui scende e va di lato; il petalo dentro ondeggia e gira
                    var petal = c.CreateSpriteVisual();
                    petal.Brush = Surface(c, ref petalSheets[tone], "fx_petal" + (tone + 1) + ".png");
                    petal.Size = new Vector2(size, size);
                    petal.CenterPoint = new Vector3(size / 2, size / 2, 0);
                    petal.Opacity = 0;
                    holder.Children.InsertAtTop(petal);
                    holder.StartAnimation("Offset.Y", Loop(c, secs, phase, (0f, -size * 1.4f), (1f, h + size)));
                    holder.StartAnimation("Offset.X", Loop(c, secs, phase, (0f, x0), (1f, x0 + R(0.12f, 0.3f) * w)));
                    petal.StartAnimation("Offset.X", Loop(c, R(2.2f, 4f), R(0, 1), Sway(0, R(6, 16))));
                    petal.StartAnimation("Opacity", Loop(c, secs, phase, (0f, 0), (0.07f, op), (0.93f, op), (1f, 0)));
                    petal.StartAnimation("RotationAngleInDegrees", Loop(c, secs, phase, (0f, R(0, 90)), (1f, R(200, 420) * (Rng.NextDouble() < 0.5 ? -1 : 1))));
                    petal.StartAnimation("Scale.Y", Loop(c, R(1.5f, 2.8f), R(0, 1), Sample(u => 1 - 0.62f * (1 - (float)Math.Cos(2 * Math.PI * u)) / 2)));
                    layer.Children.InsertAtTop(holder);
                }
        }

        /// <summary>Macchia morbida: colore al centro che sfuma nel trasparente ai bordi.</summary>
        static SpriteVisual Blob(Compositor c, float w, float h, Color color, float centerAlpha)
        {
            var brush = c.CreateRadialGradientBrush();
            brush.EllipseCenter = new Vector2(0.5f, 0.5f);
            brush.EllipseRadius = new Vector2(0.5f, 0.5f);
            brush.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb((byte)(centerAlpha * 255), color.R, color.G, color.B)));
            brush.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, color.R, color.G, color.B)));
            var s = c.CreateSpriteVisual();
            s.Brush = brush;
            s.Size = new Vector2(w, h);
            return s;
        }
    }
}
