using System;
using System.Numerics;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Hosting;

namespace GameShelf.Widget
{
    /// <summary>
    /// Effetti animati sopra la copertina (riflesso, zoom, respiro, nebbia, brace, particelle, pioggia, fulmini, vento, parallasse).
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
                case "parallax": Drift(c, root, art, w, h, 1.09f, w * 0.024f, h * 0.015f, 16); Haze(c, layer, w, h); break;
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

        /// <summary>Banchi di nebbia chiara che scorrono lentamente da sinistra a destra.</summary>
        static void Fog(Compositor c, ContainerVisual layer, float w, float h)
        {
            for (int i = 0; i < 4; i++)
            {
                float sw = w * (1.0f + (float)Rng.NextDouble() * 0.4f), sh = h * (0.45f + (float)Rng.NextDouble() * 0.3f);
                var blob = Blob(c, sw, sh, Color.FromArgb(255, 232, 238, 244), 0.30f);
                blob.Offset = new Vector3(-sw, (float)Rng.NextDouble() * (h - sh * 0.5f) - sh * 0.25f, 0);

                var drift = c.CreateScalarKeyFrameAnimation();
                drift.InsertKeyFrame(0f, -sw);
                drift.InsertKeyFrame(1f, w, c.CreateLinearEasingFunction());
                drift.Duration = TimeSpan.FromSeconds(16 + Rng.NextDouble() * 12);
                drift.DelayTime = TimeSpan.FromSeconds(Rng.NextDouble() * 6);
                drift.IterationBehavior = AnimationIterationBehavior.Forever;
                blob.StartAnimation("Offset.X", drift);
                layer.Children.InsertAtTop(blob);
            }
        }

        /// <summary>Ombra in basso e foschia in primo piano che si muove in senso opposto alla copertina: dà profondità al parallasse.</summary>
        static void Haze(Compositor c, ContainerVisual layer, float w, float h)
        {
            var shade = c.CreateLinearGradientBrush();
            shade.StartPoint = new Vector2(0, 0); shade.EndPoint = new Vector2(0, 1);
            shade.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(0, 0, 0, 0)));
            shade.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(150, 0, 0, 0)));
            var floor = c.CreateSpriteVisual();
            floor.Brush = shade;
            floor.Size = new Vector2(w, h * 0.5f);
            floor.Offset = new Vector3(0, h * 0.5f, 0);
            layer.Children.InsertAtTop(floor);

            var slide = Forever(c, 16);
            slide.InsertKeyFrame(0f, -w * 0.06f);
            slide.InsertKeyFrame(0.5f, w * 0.06f, Soft(c));
            slide.InsertKeyFrame(1f, -w * 0.06f, Soft(c));
            var mist = Blob(c, w * 1.4f, h * 0.5f, Color.FromArgb(255, 230, 236, 244), 0.35f);
            mist.Offset = new Vector3(-w * 0.2f, h * 0.6f, 0);
            mist.StartAnimation("Offset.X", slide);
            layer.Children.InsertAtTop(mist);
        }

        // ------------------------------------------------------------------ pioggia, vento, brace, fulmini

        /// <summary>Strisce di pioggia oblique, veloci, sopra un velo scuro.</summary>
        static void Rain(Compositor c, ContainerVisual layer, float w, float h)
        {
            var tint = c.CreateSpriteVisual();
            tint.Brush = c.CreateColorBrush(Color.FromArgb(55, 8, 16, 32));
            tint.Size = new Vector2(w, h);
            layer.Children.InsertAtTop(tint);

            var brush = c.CreateLinearGradientBrush();
            brush.StartPoint = new Vector2(0, 0); brush.EndPoint = new Vector2(0, 1);
            brush.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(0, 200, 220, 240)));
            brush.ColorStops.Add(c.CreateColorGradientStop(0.7f, Color.FromArgb(210, 200, 220, 240)));
            brush.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 200, 220, 240)));

            const float slope = 0.22f; // spostamento orizzontale per ogni unità di caduta
            for (int i = 0; i < 38; i++)
            {
                float len = h * R(0.07f, 0.16f);
                var d = c.CreateSpriteVisual();
                d.Brush = brush;
                d.Size = new Vector2(R(1.1f, 1.8f), len);
                d.CenterPoint = new Vector3(0.7f, len / 2, 0);
                d.RotationAngleInDegrees = -12.4f;
                d.Opacity = R(0.3f, 0.75f);

                float x0 = R(-h * slope, w);
                var fall = c.CreateVector3KeyFrameAnimation();
                fall.InsertKeyFrame(0f, new Vector3(x0, -len, 0));
                fall.InsertKeyFrame(1f, new Vector3(x0 + (h + 2 * len) * slope, h + len, 0), c.CreateLinearEasingFunction());
                fall.Duration = TimeSpan.FromSeconds(R(0.5f, 0.95f));
                fall.DelayTime = TimeSpan.FromSeconds(R(0, 1));
                fall.IterationBehavior = AnimationIterationBehavior.Forever;
                d.StartAnimation("Offset", fall);
                layer.Children.InsertAtTop(d);
            }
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

        /// <summary>Fiamme che guizzano dal basso (lingue di fuoco sovrapposte) con scintille che salgono.</summary>
        static void Embers(Compositor c, ContainerVisual layer, float w, float h)
        {
            var glow = c.CreateLinearGradientBrush();
            glow.StartPoint = new Vector2(0, 1); glow.EndPoint = new Vector2(0, 0);
            glow.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(100, 255, 90, 10)));
            glow.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 255, 90, 10)));
            var floor = c.CreateSpriteVisual();
            floor.Brush = glow;
            floor.Size = new Vector2(w, h * 0.35f);
            floor.Offset = new Vector3(0, h * 0.65f, 0);
            layer.Children.InsertAtTop(floor);

            // ogni lingua: centro giallo, poi arancio, poi rosso che sfuma; si allunga e si accorcia a ritmo diverso
            var flame = c.CreateRadialGradientBrush();
            flame.EllipseCenter = new Vector2(0.5f, 0.7f);
            flame.EllipseRadius = new Vector2(0.5f, 0.7f);
            flame.ColorStops.Add(c.CreateColorGradientStop(0f, Color.FromArgb(225, 255, 235, 120)));
            flame.ColorStops.Add(c.CreateColorGradientStop(0.3f, Color.FromArgb(165, 255, 150, 30)));
            flame.ColorStops.Add(c.CreateColorGradientStop(0.7f, Color.FromArgb(75, 215, 50, 10)));
            flame.ColorStops.Add(c.CreateColorGradientStop(1f, Color.FromArgb(0, 160, 20, 0)));

            float u = Math.Min(w, h); // lato corto: con copertine orizzontali le fiamme restano strette
            int n = Math.Min(32, (int)Math.Round(14 * w / u));
            for (int i = 0; i < n; i++)
            {
                float fw = u * R(0.14f, 0.24f), fh = h * R(0.22f, 0.42f);
                var f = c.CreateSpriteVisual();
                f.Brush = flame;
                f.Size = new Vector2(fw, fh);
                f.CenterPoint = new Vector3(fw / 2, fh, 0);
                f.Offset = new Vector3((i + 0.5f) / n * w - fw / 2 + R(-w * 0.04f, w * 0.04f), h - fh * 0.8f, 0);

                var lick = c.CreateVector3KeyFrameAnimation();
                lick.InsertKeyFrame(0f, new Vector3(R(0.85f, 1f), R(0.7f, 0.9f), 1));
                lick.InsertKeyFrame(0.35f, new Vector3(R(0.8f, 1.1f), R(1.0f, 1.25f), 1), Soft(c));
                lick.InsertKeyFrame(0.7f, new Vector3(R(0.9f, 1.15f), R(0.75f, 1.0f), 1), Soft(c));
                lick.InsertKeyFrame(1f, new Vector3(R(0.85f, 1f), R(0.7f, 0.9f), 1), Soft(c));
                lick.Duration = TimeSpan.FromSeconds(R(0.45f, 0.95f));
                lick.DelayTime = TimeSpan.FromSeconds(R(0, 0.6f));
                lick.IterationBehavior = AnimationIterationBehavior.Forever;
                f.StartAnimation("Scale", lick);

                var sway = Forever(c, R(0.7f, 1.4f));
                sway.InsertKeyFrame(0f, -6);
                sway.InsertKeyFrame(0.5f, 6, Soft(c));
                sway.InsertKeyFrame(1f, -6, Soft(c));
                f.StartAnimation("RotationAngleInDegrees", sway);

                var flick = Forever(c, R(0.3f, 0.6f));
                flick.InsertKeyFrame(0f, 0.75f);
                flick.InsertKeyFrame(0.5f, 1f);
                flick.InsertKeyFrame(1f, 0.75f);
                f.StartAnimation("Opacity", flick);
                layer.Children.InsertAtTop(f);
            }

            for (int i = 0; i < 18; i++)
            {
                float size = R(2.5f, 6);
                var e = Blob(c, size, size, Color.FromArgb(255, 255, (byte)Rng.Next(150, 225), 60), 1f);
                float x = R(0, w), y = h * R(0.8f, 1f);
                e.Offset = new Vector3(x, y, 0);
                e.Opacity = 0;
                double secs = R(1.8f, 3.8f), delay = R(0, 3);

                var up = Forever(c, secs, delay);
                up.InsertKeyFrame(0f, y);
                up.InsertKeyFrame(1f, y - h * R(0.5f, 1.0f), c.CreateLinearEasingFunction());
                var side = Forever(c, secs, delay);
                side.InsertKeyFrame(0f, x);
                side.InsertKeyFrame(0.5f, x + R(-15, 25), Soft(c));
                side.InsertKeyFrame(1f, x + R(-10, 45), Soft(c));
                var flick = Forever(c, secs, delay);
                flick.InsertKeyFrame(0f, 0);
                flick.InsertKeyFrame(0.1f, 1);
                flick.InsertKeyFrame(0.4f, 0.5f);
                flick.InsertKeyFrame(0.6f, 1);
                flick.InsertKeyFrame(1f, 0);
                e.StartAnimation("Offset.Y", up);
                e.StartAnimation("Offset.X", side);
                e.StartAnimation("Opacity", flick);
                layer.Children.InsertAtTop(e);
            }
        }

        /// <summary>Cielo scuro con due fulmini che lampeggiano a tempi diversi (lampo di luce e saetta spezzata).</summary>
        static void Lightning(Compositor c, ContainerVisual layer, float w, float h)
        {
            var dim = c.CreateSpriteVisual();
            dim.Brush = c.CreateColorBrush(Color.FromArgb(70, 6, 10, 28));
            dim.Size = new Vector2(w, h);
            layer.Children.InsertAtTop(dim);

            Strike(c, layer, w, h, 7.0, 2.0);
            Strike(c, layer, w, h, 11.0, 5.5);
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

            double f = at / period;
            var a = Forever(c, period);
            a.InsertKeyFrame(0f, 0);
            a.InsertKeyFrame((float)f, 0);
            a.InsertKeyFrame((float)(f + 0.004), 1);
            a.InsertKeyFrame((float)(f + 0.018), 0.15f);
            a.InsertKeyFrame((float)(f + 0.032), 0.85f);
            a.InsertKeyFrame((float)(f + 0.075), 0);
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

        /// <summary>La copertina, un po' ingrandita, oscilla piano in tondo (o su una sola direzione): è la base di vento e parallasse.</summary>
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

        /// <summary>Puntini luminosi che salgono ondeggiando e svaniscono.</summary>
        static void Particles(Compositor c, ContainerVisual layer, float w, float h)
        {
            for (int i = 0; i < 16; i++)
            {
                float size = 3 + (float)Rng.NextDouble() * 4;
                var dot = Blob(c, size, size, Color.FromArgb(255, 255, 238, 196), 0.95f);
                float x = (float)Rng.NextDouble() * w;
                dot.Offset = new Vector3(x, h + 8, 0);
                dot.Opacity = 0;

                var seconds = TimeSpan.FromSeconds(6 + Rng.NextDouble() * 6);
                var delay = TimeSpan.FromSeconds(Rng.NextDouble() * 6);

                var rise = c.CreateScalarKeyFrameAnimation();
                rise.InsertKeyFrame(0f, h + 8);
                rise.InsertKeyFrame(1f, -10, c.CreateLinearEasingFunction());
                rise.Duration = seconds; rise.DelayTime = delay; rise.IterationBehavior = AnimationIterationBehavior.Forever;

                var sway = c.CreateScalarKeyFrameAnimation();
                sway.InsertKeyFrame(0f, x);
                sway.InsertKeyFrame(1f, x + (Rng.NextDouble() < 0.5 ? -1 : 1) * (10 + (float)Rng.NextDouble() * 16), c.CreateLinearEasingFunction());
                sway.Duration = seconds; sway.DelayTime = delay; sway.IterationBehavior = AnimationIterationBehavior.Forever;

                var fade = c.CreateScalarKeyFrameAnimation();
                fade.InsertKeyFrame(0f, 0);
                fade.InsertKeyFrame(0.15f, 1);
                fade.InsertKeyFrame(0.8f, 1);
                fade.InsertKeyFrame(1f, 0);
                fade.Duration = seconds; fade.DelayTime = delay; fade.IterationBehavior = AnimationIterationBehavior.Forever;

                dot.StartAnimation("Offset.Y", rise);
                dot.StartAnimation("Offset.X", sway);
                dot.StartAnimation("Opacity", fade);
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
