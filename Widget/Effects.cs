using System;
using System.Numerics;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Hosting;

namespace GameShelf.Widget
{
    /// <summary>
    /// Effetti animati sopra la copertina (riflesso, zoom, respiro, nebbia, brace, particelle, pioggia, fulmini, vento).
    /// Sono strati disegnati dalla scheda grafica con la composizione di Windows: la copertina non viene modificata
    /// e l'effetto esiste solo finché il gioco è selezionato.
    /// </summary>
    static class Effects
    {
        static readonly Random Rng = new Random();

        /// <summary>Avvia l'effetto. Restituisce false se la tessera non ha ancora una dimensione.</summary>
        public static bool Start(FrameworkElement root, FrameworkElement art, FrameworkElement host, string kind)
        {
            Stop(art, host);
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
                case "particles": Particles(c, layer, w, h); break;
                case "rain": Rain(c, layer, w, h); break;
                case "lightning": Lightning(c, layer, w, h); break;
                case "wind": Drift(c, root, art, w, h, 1.05f, w * 0.014f, 0, 3.6); Wind(c, layer, w, h); break;
                default: return false;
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
                for (int i = 0; i < count; i++)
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

        /// <summary>Brace: scintille sottili e allungate, arancioni, sparse su tutta la copertina, con qualche bagliore sfocato vicino e un caldo riverbero in basso.</summary>
        static void Embers(Compositor c, ContainerVisual layer, float w, float h)
        {
            // riverbero: bagliori larghi e bassi che respirano, più un velo rosso sul fondo
            var floorBrush = c.CreateLinearGradientBrush();
            floorBrush.StartPoint = new Vector2(0, 1); floorBrush.EndPoint = new Vector2(0, 0);
            floorBrush.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(55, 230, 60, 10)));
            floorBrush.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 230, 60, 10)));
            var floor = c.CreateSpriteVisual();
            floor.Brush = floorBrush;
            floor.Size = new Vector2(w, h * 0.35f);
            floor.Offset = new Vector3(0, h * 0.65f, 0);
            layer.Children.InsertAtTop(floor);

            for (int i = 0; i < 5; i++)
            {
                float gw = w * R(0.4f, 0.7f), gh = h * R(0.12f, 0.2f);
                var g = Blob(c, gw, gh, Color.FromArgb(255, 255, (byte)Rng.Next(70, 120), 15), 0.26f);
                g.Offset = new Vector3((i + 0.5f) / 5 * w - gw / 2, h - gh * 0.7f, 0);
                float lo = R(0.45f, 0.65f);
                var flick = Forever(c, R(0.8f, 1.6f), 0);
                flick.InsertKeyFrame(0f, lo);
                flick.InsertKeyFrame(0.5f, 1f);
                flick.InsertKeyFrame(1f, lo);
                g.StartAnimation("Opacity", flick);
                layer.Children.InsertAtTop(g);
            }

            // scintille: strisce verticali con la punta calda in alto, leggermente inclinate
            var spark = c.CreateLinearGradientBrush();
            spark.StartPoint = new Vector2(0, 0); spark.EndPoint = new Vector2(0, 1);
            spark.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(255, 255, 210, 110)));
            spark.ColorStops.Add(c.CreateColorGradientStop(0.5f, Color.FromArgb(235, 255, 140, 30)));
            spark.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 230, 70, 10)));

            float u = Math.Min(w, h);
            for (int i = 0; i < 46; i++)
            {
                bool near = i < 8; // le più vicine: grandi, sfocate, lente
                float ew, eh;
                SpriteVisual e;
                if (near)
                {
                    ew = u * R(0.05f, 0.1f); eh = ew * R(1.2f, 2.2f);
                    e = Blob(c, ew, eh, Color.FromArgb(255, 255, 120, 30), 0.5f);
                }
                else
                {
                    ew = R(1.3f, 2.8f); eh = R(7, 17);
                    e = c.CreateSpriteVisual();
                    e.Brush = spark;
                    e.Size = new Vector2(ew, eh);
                }
                e.CenterPoint = new Vector3(ew / 2, eh / 2, 0);
                e.RotationAngleInDegrees = R(-16, 16);

                float x = R(0, w), y = h * R(0.55f, 1.1f), rise = h * R(0.4f, 1.0f) * (near ? 0.7f : 1f);
                double secs = near ? R(4, 7) : R(2.2f, 4.5f);
                float phase = R(0, 1), dx = R(-18, 36);
                e.StartAnimation("Offset.Y", Loop(c, secs, phase, (0f, y), (1f, y - rise)));
                e.StartAnimation("Offset.X", Loop(c, secs, phase, (0f, x), (1f, x + dx)));
                e.StartAnimation("Opacity", Loop(c, secs, phase, EmberFade));
                layer.Children.InsertAtTop(e);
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
            for (int i = 0; i < 22; i++)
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
