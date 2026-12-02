using System;
using System.Numerics;
using Windows.UI;
using Windows.UI.Composition;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Hosting;

namespace GameShelf.Widget
{
    /// <summary>
    /// Effetti animati sopra la copertina (riflesso, zoom, respiro, nebbia, particelle).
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
                case "particles": Particles(c, layer, w, h); break;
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
