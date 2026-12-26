using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using Microsoft.Graphics.Canvas;
using Microsoft.Graphics.Canvas.Effects;
using Windows.UI;
using Windows.UI.Composition;

namespace GameShelf.Widget
{
    /// <summary>
    /// Opzioni extra di un effetto per gioco: tono filmico (con esposizione) e colori di fiamme e fumo della Brace.
    /// Si salvano come testo compatto ("t=1;e=86;f=blue;s=#aabbcc"); i valori predefiniti non si scrivono.
    /// </summary>
    sealed class FxOptions
    {
        public bool Tone;
        public int Exp = 86;            // esposizione in % (86 = neutra per il tono filmico)
        public string Fire = "fire";    // fire | blue | ice | green | violet | #RRGGBB
        public string Smoke = "soot";   // soot | flame (come le fiamme) | #RRGGBB

        public static FxOptions Parse(string s)
        {
            var o = new FxOptions();
            if (string.IsNullOrEmpty(s)) return o;
            foreach (var part in s.Split(';'))
            {
                int i = part.IndexOf('=');
                if (i < 1) continue;
                string k = part.Substring(0, i), v = part.Substring(i + 1);
                if (k == "t") o.Tone = v == "1";
                else if (k == "e") { int e; if (int.TryParse(v, out e)) o.Exp = Math.Max(30, Math.Min(200, e)); }
                else if (k == "f" && v.Length > 0) o.Fire = v;
                else if (k == "s" && v.Length > 0) o.Smoke = v;
            }
            return o;
        }

        public override string ToString()
        {
            var l = new List<string>();
            if (Tone) l.Add("t=1");
            if (Exp != 86) l.Add("e=" + Exp);
            if (Fire != "fire") l.Add("f=" + Fire);
            if (Smoke != "soot") l.Add("s=" + Smoke);
            return string.Join(";", l);
        }

        public static bool IsHex(string s) => s != null && s.Length == 7 && s[0] == '#';

        public static bool TryHex(string s, out Color c)
        {
            c = Colors.White;
            if (!IsHex(s)) return false;
            int v;
            if (!int.TryParse(s.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return false;
            c = Color.FromArgb(255, (byte)(v >> 16), (byte)(v >> 8), (byte)v);
            return true;
        }
    }

    static partial class Effects
    {
        static FxOptions Opt = new FxOptions();

        // ------------------------------------------------------------------ colore

        static double S2L(double s) => s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4);
        static double L2S(double l) { l = Math.Max(0, Math.Min(1, l)); return l <= 0.0031308 ? l * 12.92 : 1.055 * Math.Pow(l, 1 / 2.4) - 0.055; }
        static double Fr(double x) => x - Math.Floor(x);
        static double SStep(double x) { x = Math.Max(0, Math.Min(1, x)); return x * x * (3 - 2 * x); }
        static double[] Mix(double[] a, double[] b, double t) => new[] { a[0] + (b[0] - a[0]) * t, a[1] + (b[1] - a[1]) * t, a[2] + (b[2] - a[2]) * t };
        static double[] Mul(double[] a, double k) => new[] { a[0] * k, a[1] * k, a[2] * k };
        static Color FromLin(double[] l, double alpha = 1) =>
            Color.FromArgb((byte)Math.Round(Math.Max(0, Math.Min(1, alpha)) * 255), (byte)Math.Round(L2S(l[0]) * 255), (byte)Math.Round(L2S(l[1]) * 255), (byte)Math.Round(L2S(l[2]) * 255));
        static double[] ToLin(Color c) => new[] { S2L(c.R / 255.0), S2L(c.G / 255.0), S2L(c.B / 255.0) };
        static Color MixC(Color a, Color b, double t) =>
            Color.FromArgb(255, (byte)Math.Round(a.R + (b.R - a.R) * t), (byte)Math.Round(a.G + (b.G - a.G) * t), (byte)Math.Round(a.B + (b.B - a.B) * t));

        /// <summary>Colore di base (lineare) di una rampa non "fuoco".</summary>
        static double[] Accent(string mode)
        {
            switch (mode)
            {
                case "blue": return new[] { 0.1, 0.35, 1.0 };
                case "ice": return new[] { 0.15, 0.8, 1.0 };
                case "green": return new[] { 0.2, 0.9, 0.3 };
                case "violet": return new[] { 0.45, 0.15, 1.0 };
            }
            Color c;
            if (FxOptions.TryHex(mode, out c)) return ToLin(c);
            return null; // fuoco
        }

        static readonly double[][] FireStops =
        {
            new[] { 0, .05, .001, .002 }, new[] { .25, .74, .006, .007 }, new[] { .5, 1, .095, .003 },
            new[] { .72, 1, .6, .016 }, new[] { .86, 1, .95, .48 }, new[] { 1, .28, .72, 1 }
        };

        /// <summary>Rampa di calore: da 0 (spento) a 1 (nucleo) restituisce il colore lineare.</summary>
        static double[] Ramp(string mode, double t)
        {
            double[][] st = FireStops;
            var a = Accent(mode);
            if (a != null)
            {
                var wh = new[] { 1.0, 1, 1 };
                var m = Mul(a, 1);
                st = new[]
                {
                    Cat(0, Mul(a, .12)), Cat(.2, Mul(a, .75)), Cat(.5, m), Cat(.75, Mix(a, wh, .3)), Cat(1, Mix(a, wh, .75))
                };
            }
            t = Math.Max(0, Math.Min(1, t));
            for (int i = 1; i < st.Length; i++)
                if (t <= st[i][0])
                {
                    double u = (t - st[i - 1][0]) / Math.Max(1e-6, st[i][0] - st[i - 1][0]);
                    return Mix(new[] { st[i - 1][1], st[i - 1][2], st[i - 1][3] }, new[] { st[i][1], st[i][2], st[i][3] }, u);
                }
            var l = st[st.Length - 1];
            return new[] { l[1], l[2], l[3] };
        }
        static double[] Cat(double t, double[] c) => new[] { t, c[0], c[1], c[2] };

        /// <summary>Adatta (minimi quadrati) il canale della rampa a una curva a*x^e+b, che è quel che sa fare l'effetto di trasferimento gamma.</summary>
        static void FitGamma(string mode, int ch, out float amp, out float exp, out float off)
        {
            const int N = 33;
            var y = new double[N];
            for (int i = 0; i < N; i++) y[i] = L2S(Ramp(mode, i / (double)(N - 1))[ch]);
            double best = double.MaxValue, ba = 1, bb = 0, be = 1;
            for (double e = 0.2; e <= 6.0001; e += 0.05)
            {
                double sx = 0, sy = 0, sxx = 0, sxy = 0;
                for (int i = 0; i < N; i++)
                {
                    double x = Math.Pow(i / (double)(N - 1), e);
                    sx += x; sy += y[i]; sxx += x * x; sxy += x * y[i];
                }
                double den = N * sxx - sx * sx;
                if (Math.Abs(den) < 1e-9) continue;
                double a = (N * sxy - sx * sy) / den, b = (sy - a * sx) / N, err = 0;
                for (int i = 0; i < N; i++)
                {
                    double x = Math.Pow(i / (double)(N - 1), e), d = a * x + b - y[i];
                    err += d * d;
                }
                if (err < best) { best = err; ba = a; bb = b; be = e; }
            }
            amp = (float)ba; exp = (float)be; off = (float)bb;
        }

        // ------------------------------------------------------------------ fuoco ricolorabile (Win2D)

        /// <summary>
        /// Il fuoco ha un canale di densità (verde e alpha della sequenza di fotogrammi): lo si converte in "calore" e lo si colora con una rampa.
        /// Catena: toglie la premoltiplicazione, calcola il calore, applica la rampa (una curva per canale), ripristina la premoltiplicazione.
        /// </summary>
        static CompositionEffectFactory FireFactory(Compositor c, string mode)
        {
            const float Peak = 0.9f, Cool = 0.9f;
            var m = new Matrix5x4();
            m.M21 = m.M22 = m.M23 = Cool * 0.956f;   // verde -> calore
            m.M41 = m.M42 = m.M43 = Cool * 0.40f;    // alpha -> calore
            m.M44 = 1;                                // l'alpha resta quella della sequenza
            m.M51 = m.M52 = m.M53 = Peak - Cool;

            float ra, re, ro, ga, ge, go, ba, be, bo;
            FitGamma(mode, 0, out ra, out re, out ro);
            FitGamma(mode, 1, out ga, out ge, out go);
            FitGamma(mode, 2, out ba, out be, out bo);

            var un = new UnPremultiplyEffect { Source = new CompositionEffectSourceParameter("src") };
            var cm = new ColorMatrixEffect { Source = un, ColorMatrix = m, AlphaMode = CanvasAlphaMode.Straight, ClampOutput = true };
            var gt = new GammaTransferEffect
            {
                Source = cm, ClampOutput = true, AlphaDisable = true,
                RedAmplitude = ra, RedExponent = re, RedOffset = ro,
                GreenAmplitude = ga, GreenExponent = ge, GreenOffset = go,
                BlueAmplitude = ba, BlueExponent = be, BlueOffset = bo
            };
            var pm = new PremultiplyEffect { Source = gt };
            return c.CreateEffectFactory(pm);
        }

        // ------------------------------------------------------------------ tavolozza dei bagliori e delle scintille

        sealed class Pal { public Color Hot, Mid, Red, Deep, SparkA, SparkB, SparkC; }

        static Pal MakePal(string mode)
        {
            var a = Accent(mode);
            if (a == null)
                return new Pal
                {
                    Hot = Color.FromArgb(255, 255, 214, 100), Mid = Color.FromArgb(255, 255, 130, 30), Red = Color.FromArgb(255, 225, 60, 12), Deep = Color.FromArgb(255, 150, 25, 0),
                    SparkA = Color.FromArgb(255, 255, 214, 100), SparkB = Color.FromArgb(255, 255, 70, 8), SparkC = Color.FromArgb(255, 200, 24, 4)
                };
            var mid = FromLin(a);
            var white = Colors.White;
            var hot = MixC(mid, white, 0.55);
            var red = MixC(mid, Colors.Black, 0.3);
            return new Pal { Hot = hot, Mid = mid, Red = red, Deep = MixC(mid, Colors.Black, 0.6), SparkA = hot, SparkB = mid, SparkC = red };
        }

        static Color WithA(Color c, double a) => Color.FromArgb((byte)Math.Round(Math.Max(0, Math.Min(1, a)) * 255), c.R, c.G, c.B);

        // ------------------------------------------------------------------ chiavi di un ciclo con fase

        /// <summary>Istanti (0..1, valore di u) di un'animazione ciclica che parte già alla fase indicata.</summary>
        static List<KeyValuePair<float, float>> PhaseKeys(float[] us, float phase)
        {
            var l = new List<KeyValuePair<float, float>>();
            l.Add(new KeyValuePair<float, float>(0f, phase));
            foreach (var u in us) if (u > phase + 1e-3f) l.Add(new KeyValuePair<float, float>(u - phase, u));
            foreach (var u in us) if (u < phase - 1e-3f) l.Add(new KeyValuePair<float, float>(Math.Min(0.9995f, 1 - phase + u + 0.0005f), u));
            l.Add(new KeyValuePair<float, float>(1f, phase));
            // tempi strettamente crescenti
            for (int i = l.Count - 2; i >= 1; i--)
                if (l[i].Key >= l[i + 1].Key - 1e-5f) l.RemoveAt(i);
            return l;
        }

        /// <summary>Sequenza di fotogrammi a scatti (valori per istante di inizio), con fase.</summary>
        static Vector2KeyFrameAnimation Flipbook(Compositor c, double seconds, float phase, float[] times, Vector2[] vals)
        {
            var a = c.CreateVector2KeyFrameAnimation();
            a.Duration = TimeSpan.FromSeconds(seconds);
            a.IterationBehavior = AnimationIterationBehavior.Forever;
            var step = c.CreateStepEasingFunction(1);
            int j0 = 0;
            for (int j = 0; j < times.Length; j++) if (times[j] <= phase) j0 = j;
            a.InsertKeyFrame(0f, vals[j0]);
            float last = 0;
            for (int j = j0 + 1; j < times.Length; j++)
            {
                float t = times[j] - phase;
                if (t > last + 1e-4f && t < 0.9998f) { a.InsertKeyFrame(t, vals[j], step); last = t; }
            }
            for (int j = 0; j <= j0; j++)
            {
                float t = 1 - phase + times[j];
                if (t > last + 1e-4f && t < 0.9998f) { a.InsertKeyFrame(t, vals[j], step); last = t; }
            }
            a.InsertKeyFrame(1f, vals[j0], step);
            return a;
        }

        // ------------------------------------------------------------------ fumo: sbuffi con rampa soot

        static Func<double, Color> SmokeColors(string smoke, string fireMode, double bright)
        {
            double[] hot = { .86, .19, .024 }, ash = { .17, .046, .018 }, grey = { .103, .082, .083 }, black = { .01, .01, .01 };
            double[] tint = null;
            if (smoke == "flame") tint = Accent(fireMode);
            else { Color cc; if (FxOptions.TryHex(smoke, out cc)) tint = ToLin(cc); }
            if (tint != null) { hot = tint; ash = Mul(tint, .2); grey = Mul(tint, .12); black = Mul(tint, .03); }
            return age =>
            {
                var col = Mix(hot, ash, SStep(age / .26));
                col = Mix(col, grey, SStep((age - .18) / .38));
                col = Mix(col, black, SStep((age - .48) / .5));
                return FromLin(Mul(col, Math.Min(1.0, bright)));
            };
        }

        static void Puffs(Compositor c, ContainerVisual layer, float w, float h, FxOptions o)
        {
            const int Cols = 10, Rows = 6, FrW = 256, FrH = 192, Pad = 4, Nf = 60;
            const float Cw = FrW + 2 * Pad, Ch = FrH + 2 * Pad;
            int n = Math.Max(4, (int)Math.Round(9 * Area(w, h)));

            // bordi morbidi dello sbuffo: la maschera è il fotogramma moltiplicato per un'ellisse sfumata
            var radial = Radial(c, 0.5f, 0.5f, 0.5f, 0.5f, (0f, Col(1, 255, 255, 255)), (0.55f, Col(0.85, 255, 255, 255)), (1f, Col(0, 255, 255, 255)));
            CompositionEffectFactory fac = null;
            try
            {
                var ar = new ArithmeticCompositeEffect
                {
                    Source1 = new CompositionEffectSourceParameter("f"), Source2 = new CompositionEffectSourceParameter("r"),
                    MultiplyAmount = 1, Source1Amount = 0, Source2Amount = 0, Offset = 0, ClampOutput = true
                };
                fac = c.CreateEffectFactory(ar);
            }
            catch { fac = null; }

            // istante di ogni fotogramma: il fumo si espande in fretta e poi rallenta
            var times = new float[Nf];
            for (int i = 0; i < Nf; i++)
            {
                double B = 1.31 * 59, A2 = 0.31 * 59, disc = Math.Max(0, B * B - 4 * A2 * i);
                times[i] = (float)Math.Max(0, Math.Min(1, (B - Math.Sqrt(disc)) / (2 * A2)));
            }
            var ages = new float[] { 0, .08f, .16f, .26f, .38f, .5f, .62f, .75f, .88f, 1f };

            for (int i = 0; i < n; i++)
            {
                double r1 = Fr(i * 0.7548777 + 0.23), r2 = Fr(i * 0.5698403 + 0.61), r3 = Fr(i * 0.3247 + 0.11);
                double life = 3.5 + 3 * r1;
                float phase = (float)Fr(i * 0.618034 + 0.07);
                float pw = w * (0.30f + 0.24f * (float)r2), ph = pw * 0.75f;
                float cx = w * (0.1f + 0.8f * (float)r3), cy = h * 0.93f, rise = h * (0.35f + 0.35f * (float)r2);
                double bright = 0.36 + 0.96 * r1;

                var sp = c.CreateSpriteVisual();
                sp.Size = new Vector2(pw, ph);
                sp.CenterPoint = new Vector3(pw / 2, ph / 2, 0);
                sp.Offset = new Vector3(cx - pw / 2, cy - ph / 2, 0);
                sp.Opacity = 0;

                // colore che cambia con l'età
                var f = SmokeColors(o.Smoke, o.Fire, bright);
                var cb = c.CreateColorBrush(f(0));
                var ca = c.CreateColorKeyFrameAnimation();
                ca.Duration = TimeSpan.FromSeconds(life);
                ca.IterationBehavior = AnimationIterationBehavior.Forever;
                foreach (var k in PhaseKeys(ages, phase)) ca.InsertKeyFrame(k.Key, f(k.Value));
                cb.StartAnimation("Color", ca);

                // fotogramma (a scatti) usato come maschera
                var fb = Surface(c, ref smokeSheet, "smoke_sheet.png");
                fb.Scale = new Vector2(Cols * Cw / FrW, Rows * Ch / FrH);
                int off = (i * 17) % Nf;
                var vals = new Vector2[Nf];
                for (int q = 0; q < Nf; q++)
                {
                    int fr = (q + off) % Nf;
                    vals[q] = new Vector2(-((fr % Cols) * Cw + Pad) / FrW * pw, -((fr / Cols) * Ch + Pad) / FrH * ph);
                }
                fb.StartAnimation("Offset", Flipbook(c, life, phase, times, vals));

                CompositionBrush mask = fb;
                if (fac != null)
                {
                    try
                    {
                        var eb = fac.CreateBrush();
                        eb.SetSourceParameter("f", fb);
                        eb.SetSourceParameter("r", radial);
                        mask = eb;
                    }
                    catch { mask = fb; }
                }
                var mb = c.CreateMaskBrush();
                mb.Source = cb;
                mb.Mask = mask;
                sp.Brush = mb;

                // sale rallentando, si allarga, compare e svanisce
                var yp = new List<(float, float)>(); var sc = new List<(float, float)>(); var op = new List<(float, float)>();
                for (int k = 0; k <= 8; k++)
                {
                    float a = k / 8f;
                    yp.Add((a, cy - ph / 2 - rise * (float)((1 - Math.Exp(-1.7 * a)) / (1 - Math.Exp(-1.7)))));
                    sc.Add((a, 0.55f + 1.5f * a));
                    op.Add((a, (float)(SStep(a / .22) * SStep((1 - a) / .55) * .62)));
                }
                sp.StartAnimation("Offset.Y", Loop(c, life, phase, yp.ToArray()));
                sp.StartAnimation("Scale.X", Loop(c, life, phase, sc.ToArray()));
                sp.StartAnimation("Scale.Y", Loop(c, life, phase, sc.ToArray()));
                sp.StartAnimation("Opacity", Loop(c, life, phase, op.ToArray()));
                layer.Children.InsertAtTop(sp);
            }
        }

        // ------------------------------------------------------------------ scintille balistiche con scia

        static void Sparks(Compositor c, ContainerVisual layer, float w, float h, float hb, Pal P)
        {
            const float Base = 10f;
            var mask = VGradient(c, false, (0f, Col(0, 255, 255, 255)), (0.6f, Col(0.45, 255, 255, 255)), (1f, Col(1, 255, 255, 255)));
            int count = Math.Max(3, (int)Math.Round(10 * Area(w, h)));
            for (int i = 0; i < count; i++)
            {
                double ra = Fr(i * 0.7548777 + 0.23), rb = Fr(i * 0.5698403 + 0.61);
                double period = 2.2 + 4.3 * ra, ls = 0.7 + 1.4 * rb * rb;
                float phase = (float)Fr(i * 0.618034 + 0.31);
                float th = R(1.2f, 2.2f);
                float x0 = w * (0.05f + 0.9f * (float)Fr(i * 0.7548777 + 0.5)), y0 = h - R(0, hb * 0.55f);
                float apex = h * (float)(0.14 + 0.26 * rb);
                float g = (float)(8 * apex / (ls * ls)), v0 = -g * (float)ls / 2;
                float vx = R(-w * 0.22f, w * 0.22f) / (float)ls;

                var px = new List<(float, float)>(); var py = new List<(float, float)>(); var rot = new List<(float, float)>();
                var len = new List<(float, float)>(); var op = new List<(float, float)>();
                float prevAng = 0;
                for (int k = 0; k <= 8; k++)
                {
                    float t = (float)ls * k / 8, u = t / (float)period, age = k / 8f;
                    float x = x0 + vx * t, y = y0 + v0 * t + 0.5f * g * t * t, vy = v0 + g * t;
                    float speed = (float)Math.Sqrt(vx * vx + vy * vy);
                    float ang = (float)(Math.Atan2(-vx, vy) * 180 / Math.PI);
                    if (k > 0) { while (ang - prevAng > 180) ang -= 360; while (ang - prevAng < -180) ang += 360; }
                    prevAng = ang;
                    float L = Math.Max(th * 1.4f, speed * 0.04f * (0.62f - 0.31f * age) * 1.6f);
                    px.Add((u, x - th / 2)); py.Add((u, y - Base)); rot.Add((u, ang)); len.Add((u, L / Base));
                    op.Add((u, k == 0 ? 0f : (float)(Math.Min(1, k / 1.0) * (1 - Math.Pow(age, 2.2)))));
                }
                float ue = (float)(ls / period);
                px.Add((1f, px[px.Count - 1].Item2)); py.Add((1f, py[py.Count - 1].Item2)); rot.Add((1f, prevAng)); len.Add((1f, len[len.Count - 1].Item2)); op.Add((1f, 0f));

                // colore che si raffredda: oro -> arancio -> rosso
                var cb = c.CreateColorBrush(P.SparkA);
                var ca = c.CreateColorKeyFrameAnimation();
                ca.Duration = TimeSpan.FromSeconds(period);
                ca.IterationBehavior = AnimationIterationBehavior.Forever;
                var cu = new float[] { 0f, ue * 0.35f, ue * 0.75f, ue, 1f };
                Func<float, Color> cf = u =>
                {
                    float a = u / Math.Max(1e-4f, ue);
                    if (a <= 0.35f) return MixC(P.SparkA, P.SparkB, a / 0.35);
                    if (a <= 0.75f) return MixC(P.SparkB, P.SparkC, (a - 0.35) / 0.4);
                    return P.SparkC;
                };
                foreach (var k in PhaseKeys(cu, phase)) ca.InsertKeyFrame(k.Key, cf(k.Value));
                cb.StartAnimation("Color", ca);

                var mb = c.CreateMaskBrush();
                mb.Source = cb; mb.Mask = mask;
                var e = c.CreateSpriteVisual();
                e.Brush = mb;
                e.Size = new Vector2(th, Base);
                e.CenterPoint = new Vector3(th / 2, Base, 0);
                e.Opacity = 0;
                e.StartAnimation("Offset.X", Loop(c, period, phase, px.ToArray()));
                e.StartAnimation("Offset.Y", Loop(c, period, phase, py.ToArray()));
                e.StartAnimation("RotationAngleInDegrees", Loop(c, period, phase, rot.ToArray()));
                e.StartAnimation("Scale.Y", Loop(c, period, phase, len.ToArray()));
                e.StartAnimation("Opacity", Loop(c, period, phase, op.ToArray()));
                layer.Children.InsertAtTop(e);
            }
        }

        // ------------------------------------------------------------------ Brace

        static void Embers(Compositor c, ContainerVisual layer, float w, float h, FxOptions o)
        {
            bool wide = w > h * 1.25f;
            float hb = h * (wide ? 0.29f : 0.21f);
            var P = MakePal(o.Fire);

            // bordi che si scuriscono e arrossano, alone dal basso
            Fill(c, layer, Radial(c, 0.5f, 0.45f, 0.85f, 0.85f, (0.55f, Col(0, 0, 0, 0)), (1f, WithA(MixC(P.Deep, Colors.Black, 0.85), 0.55))), 0, 0, w, h);
            Fill(c, layer, VGradient(c, true, (0f, WithA(P.Deep, 0.34)), (0.45f, WithA(MixC(P.Deep, Colors.Black, 0.25), 0.22)), (0.85f, WithA(MixC(P.Deep, Colors.Black, 0.6), 0)), (1f, WithA(P.Deep, 0))), 0, 0, w, h);

            // fumo: sbuffi con rampa soot (se la maschera non si può costruire resta il fumo a fotogrammi)
            try { Puffs(c, layer, w, h, o); }
            catch
            {
                Frames(c, layer, ref smokeSheet, "smoke_sheet.png", 256, 192, 10, 6, 60, w, h * 0.62f, 0, h * 0.38f, 0.85f, false, 8, 0);
                Frames(c, layer, ref smokeSheet, "smoke_sheet.png", 256, 192, 10, 6, 60, w, h * 0.46f, 0, h * 0.54f, 0.55f, true, 9, 30);
            }

            // alone caldo
            Fill(c, layer, Radial(c, 0.5f, 1f, 0.75f, 0.62f,
                (0f, WithA(P.Hot, 0.46)), (0.3f, WithA(P.Mid, 0.30)), (0.58f, WithA(P.Red, 0.16)), (1f, WithA(P.Red, 0))), 0, 0, w, h);

            // fuoco: due strati sfasati e specchiati, ricolorati dalla rampa; se Win2D non risponde, le fiamme originali
            float fh = hb * 1.05f;
            Func<CompositionSurfaceBrush, CompositionBrush> wrap = null;
            try
            {
                var fac = FireFactory(c, o.Fire);
                wrap = sb => { var b = fac.CreateBrush(); b.SetSourceParameter("src", sb); return b; };
            }
            catch { wrap = null; }
            Frames(c, layer, ref fireSheet, "fire_sheet.png", 256, 128, 8, 5, 40, w, fh * 1.2f, 0, h - fh * 1.2f + fh * 0.024f, 0.38f, true, 11, 20, wrap);
            Frames(c, layer, ref fireSheet, "fire_sheet.png", 256, 128, 8, 5, 40, w, fh, 0, h - fh + fh * 0.02f, 0.62f, false, 13, 0, wrap);

            // puntini che salgono piano (distribuzione a bassa discrepanza), uno ogni tanto più grande e fievole
            var glow = Radial(c, 0.5f, 0.5f, 0.5f, 0.5f,
                (0f, Col(1, 255, 255, 255)), (0.35f, WithA(P.Hot, 1)), (0.65f, WithA(P.Mid, 0.35)), (1f, WithA(P.Red, 0)));
            float energy = (float)Math.Max(0.6, Math.Min(1.5, 1 / Math.Sqrt(Level)));
            for (int i = 0, count = (int)Math.Round(34 * Area(w, h)); i < count; i++)
            {
                bool big = i % 6 == 0;
                float size = big ? R(5, 8) : R(1.8f, 3.6f);
                var e = c.CreateSpriteVisual();
                e.Brush = glow;
                e.Size = new Vector2(size, size);
                float x = w * (float)Fr(i * 0.7548777 + 0.23), y = h * (1 - 0.75f * (float)Math.Pow(Fr(i * 0.5698403 + 0.23), 1.1)), rise = h * R(0.1f, 0.4f), dx = R(-12, 20);
                float peak = Math.Min(1f, (big ? 0.4f : 0.9f) * energy), phase = R(0, 1);
                double secs = R(5, 11);
                e.Opacity = 0;
                e.StartAnimation("Offset.Y", Loop(c, secs, phase, (0f, y), (1f, y - rise)));
                e.StartAnimation("Offset.X", Loop(c, secs, phase, (0f, x), (1f, x + dx)));
                e.StartAnimation("Opacity", Loop(c, secs, phase, (0f, 0), (0.15f, peak), (0.4f, peak * 0.5f), (0.6f, peak), (1f, 0)));
                layer.Children.InsertAtTop(e);
            }

            Sparks(c, layer, w, h, hb, P);
        }

        // ------------------------------------------------------------------ fuochi d'artificio

        static readonly Color[][] FwPal =
        {
            new[] { Color.FromArgb(255, 255, 205, 90), Color.FromArgb(255, 255, 150, 40) },    // oro
            new[] { Color.FromArgb(255, 255, 70, 60), Color.FromArgb(255, 255, 150, 110) },    // rosso
            new[] { Color.FromArgb(255, 90, 160, 255), Color.FromArgb(255, 170, 215, 255) },   // blu
            new[] { Color.FromArgb(255, 110, 255, 150), Color.FromArgb(255, 200, 255, 120) },  // verde
            new[] { Color.FromArgb(255, 190, 110, 255), Color.FromArgb(255, 255, 140, 230) },  // viola
            new[] { Color.FromArgb(255, 235, 240, 255), Color.FromArgb(255, 190, 210, 255) }   // argento
        };

        /// <summary>
        /// Tre colpi sfalsati (peonia, crisantemo, salice). Ogni colpo ha un solo gruppo di particelle riusato a ogni ciclo: posizione e colori
        /// cambiano a ogni giro (4 varianti) con animazioni più lunghe di un ciclo. Scoppio: moto frenato dall'aria più gravità, con scia.
        /// </summary>
        static void Fireworks(Compositor c, ContainerVisual layer, float w, float h)
        {
            const int Variants = 4;
            float mpx = Math.Min(w, h) * 0.3f;
            int n = (int)Math.Round(120 * Area(w, h) / 1.17f);
            n = Math.Max(30, Math.Min(260, n));
            string[] types = { "peonia", "crisantemo", "salice" };
            double[] kk = { 2.6, 2.2, 1.6 }, life = { 1.8, 2.3, 3.2 }, tau = { 0.07, 0.16, 0.22 };
            const float Base = 10f;
            var mask = VGradient(c, false, (0f, Col(0, 255, 255, 255)), (1f, Col(1, 255, 255, 255)));
            var flashBrush = Radial(c, 0.5f, 0.5f, 0.5f, 0.5f, (0f, Col(0.9, 255, 248, 225)), (0.4f, Col(0.35, 255, 235, 190)), (1f, Col(0, 255, 220, 150)));
            var rocketMask = mask;

            for (int s = 0; s < 3; s++)
            {
                bool wil = s == 2;
                double k = kk[s], lf = life[s], ta = tau[s];
                double rocketT = 0.9 + 0.4 * Fr(s * 0.7548777 + 0.3);
                double period = rocketT + lf + 1.2;
                double delay = s * period / 3.0;
                double T = period * Variants;           // durata della sequenza completa
                float rf = (float)(rocketT / period), tl = (float)((rocketT + lf + 0.15) / period); // frazioni di un ciclo
                float R0 = mpx * 1.33f * (wil ? 0.85f : 1f), S0 = R0 * (float)k, g = mpx * (wil ? 1.0f : 0.6f);

                // posizioni e colori per ciascun giro
                var bx = new float[Variants]; var by = new float[Variants]; var lx = new float[Variants];
                var colA = new Color[Variants]; var colB = new Color[Variants];
                for (int v = 0; v < Variants; v++)
                {
                    bx[v] = w * R(0.25f, 0.75f); by[v] = h * R(0.2f, 0.45f); lx[v] = bx[v] + R(-w * 0.1f, w * 0.1f);
                    int pi = wil ? (v % 2 == 0 ? 0 : 5) : Rng.Next(FwPal.Length);
                    colA[v] = FwPal[pi][0]; colB[v] = FwPal[pi][1];
                }

                // contenitore dello scoppio (si sposta tra un giro e l'altro mentre è invisibile)
                var burst = c.CreateContainerVisual();
                burst.Size = new Vector2(w, h);
                var moveB = c.CreateVector3KeyFrameAnimation();
                moveB.Duration = TimeSpan.FromSeconds(T);
                moveB.DelayTime = TimeSpan.FromSeconds(delay);
                moveB.IterationBehavior = AnimationIterationBehavior.Forever;
                var ca = c.CreateColorKeyFrameAnimation(); var cbn = c.CreateColorKeyFrameAnimation();
                ca.Duration = cbn.Duration = TimeSpan.FromSeconds(T);
                ca.DelayTime = cbn.DelayTime = TimeSpan.FromSeconds(delay);
                ca.IterationBehavior = cbn.IterationBehavior = AnimationIterationBehavior.Forever;
                for (int v = 0; v < Variants; v++)
                {
                    float t0 = v / (float)Variants, t1 = (v + tl) / Variants;
                    moveB.InsertKeyFrame(t0, new Vector3(bx[v], by[v], 0));
                    moveB.InsertKeyFrame(Math.Min(0.9995f, t1), new Vector3(bx[v], by[v], 0));
                    ca.InsertKeyFrame(t0, colA[v]); ca.InsertKeyFrame(Math.Min(0.9995f, t1), colA[v]);
                    cbn.InsertKeyFrame(t0, colB[v]); cbn.InsertKeyFrame(Math.Min(0.9995f, t1), colB[v]);
                }
                moveB.InsertKeyFrame(1f, new Vector3(bx[0], by[0], 0));
                ca.InsertKeyFrame(1f, colA[0]); cbn.InsertKeyFrame(1f, colB[0]);
                burst.StartAnimation("Offset", moveB);
                var brushA = c.CreateColorBrush(colA[0]); brushA.StartAnimation("Color", ca);
                var brushB = c.CreateColorBrush(colB[0]); brushB.StartAnimation("Color", cbn);
                var mA = c.CreateMaskBrush(); mA.Source = brushA; mA.Mask = mask;
                var mB = c.CreateMaskBrush(); mB.Source = brushB; mB.Mask = mask;
                // il bagliore dello scoppio (durata breve, subito dopo il razzo)
                var flash = c.CreateSpriteVisual();
                float fs = R0 * 1.6f;
                flash.Brush = flashBrush;
                flash.Size = new Vector2(fs, fs);
                flash.Offset = new Vector3(-fs / 2, -fs / 2, 0);
                flash.Opacity = 0;
                flash.CenterPoint = new Vector3(fs / 2, fs / 2, 0);
                float fe = (float)(0.16 / period);
                var fo = Forever(c, period, delay);
                fo.InsertKeyFrame(0f, 0f); fo.InsertKeyFrame(rf, 0f); fo.InsertKeyFrame(rf + 0.002f, 1f); fo.InsertKeyFrame(rf + fe, 0f); fo.InsertKeyFrame(1f, 0f);
                flash.StartAnimation("Opacity", fo);
                var fsz = c.CreateVector3KeyFrameAnimation();
                fsz.Duration = TimeSpan.FromSeconds(period); fsz.DelayTime = TimeSpan.FromSeconds(delay); fsz.IterationBehavior = AnimationIterationBehavior.Forever;
                fsz.InsertKeyFrame(0f, new Vector3(0.3f, 0.3f, 1)); fsz.InsertKeyFrame(rf, new Vector3(0.3f, 0.3f, 1));
                fsz.InsertKeyFrame(rf + fe, new Vector3(1f, 1f, 1), c.CreateLinearEasingFunction()); fsz.InsertKeyFrame(1f, new Vector3(1f, 1f, 1));
                flash.StartAnimation("Scale", fsz);
                burst.Children.InsertAtTop(flash);

                // particelle
                for (int j = 0; j < n; j++)
                {
                    double a = 2 * Math.PI * Fr(j * 0.7548777 + 0.11 + s * 0.31), rr = Fr(j * 0.5698403 + 0.37 + s * 0.17);
                    double sp = s == 0 ? S0 * (0.35 + 0.65 * Math.Sqrt(rr)) : s == 1 ? S0 * (0.72 + 0.28 * rr) : S0 * (0.4 + 0.6 * rr);
                    float vx = (float)(Math.Cos(a) * sp), vy = (float)(-Math.Sin(a) * sp); // y verso il basso
                    float th = wil ? 1.5f : 2.1f;

                    var offs = new List<(float, float)>(); var offy = new List<(float, float)>(); var rot = new List<(float, float)>();
                    var len = new List<(float, float)>(); var op = new List<(float, float)>();
                    offs.Add((0f, 0f)); offy.Add((0f, 0f)); rot.Add((0f, 0f)); len.Add((0f, 1f)); op.Add((0f, 0f));
                    float prevAng = 0; bool first = true;
                    const int Ns = 10;
                    for (int q = 0; q < Ns; q++)
                    {
                        double ph2 = Math.Pow(q / (double)(Ns - 1), 1.6);
                        float b = (float)(lf * ph2), e = (float)(1 - Math.Exp(-k * b));
                        float x = vx / (float)k * e;
                        float y = (vy - g / (float)k) / (float)k * e + g / (float)k * b;
                        float ex = (float)Math.Exp(-k * b);
                        float cvx = vx * ex, cvy = (vy - g / (float)k) * ex + g / (float)k;
                        float speed = (float)Math.Sqrt(cvx * cvx + cvy * cvy);
                        float ang = (float)(Math.Atan2(-cvx, cvy) * 180 / Math.PI);
                        if (!first) { while (ang - prevAng > 180) ang -= 360; while (ang - prevAng < -180) ang += 360; }
                        first = false; prevAng = ang;
                        float L = Math.Max(th * 2.2f, speed * (float)ta) / Base;
                        float u = rf + b / (float)period;
                        float age = b / (float)lf;
                        float al = (float)Math.Pow(1 - age, 1.0);
                        if (age > 0.6f) al *= 0.55f + 0.45f * (float)Math.Sin(b * 45 + j * 5);
                        if (q == 0) { offs.Add((rf, x)); offy.Add((rf, y)); rot.Add((rf, ang)); len.Add((rf, L)); op.Add((rf, 0f)); op.Add((rf + 0.002f, 1f)); offs.Add((rf + 0.002f, x)); offy.Add((rf + 0.002f, y)); rot.Add((rf + 0.002f, ang)); len.Add((rf + 0.002f, L)); }
                        else { offs.Add((u, x)); offy.Add((u, y)); rot.Add((u, ang)); len.Add((u, L)); op.Add((u, Math.Max(0, Math.Min(1, al)))); }
                    }
                    float uEnd = rf + (float)(lf / period) + 0.001f;
                    offs.Add((Math.Min(0.999f, uEnd), offs[offs.Count - 1].Item2)); offy.Add((Math.Min(0.999f, uEnd), offy[offy.Count - 1].Item2));
                    rot.Add((Math.Min(0.999f, uEnd), prevAng)); len.Add((Math.Min(0.999f, uEnd), len[len.Count - 1].Item2)); op.Add((Math.Min(0.999f, uEnd), 0f));
                    offs.Add((1f, offs[offs.Count - 1].Item2)); offy.Add((1f, offy[offy.Count - 1].Item2)); rot.Add((1f, prevAng)); len.Add((1f, len[len.Count - 1].Item2)); op.Add((1f, 0f));

                    var e2 = c.CreateSpriteVisual();
                    e2.Brush = (j % 2 == 0) ? mA : mB;
                    e2.Size = new Vector2(th, Base);
                    e2.CenterPoint = new Vector3(th / 2, Base, 0);
                    e2.Opacity = 0;
                    var ax = Loop(c, period, 0f, Shift(offs, -th / 2)); ax.DelayTime = TimeSpan.FromSeconds(delay);
                    var ay = Loop(c, period, 0f, Shift(offy, -Base)); ay.DelayTime = TimeSpan.FromSeconds(delay);
                    var ar = Loop(c, period, 0f, rot.ToArray()); ar.DelayTime = TimeSpan.FromSeconds(delay);
                    var al2 = Loop(c, period, 0f, len.ToArray()); al2.DelayTime = TimeSpan.FromSeconds(delay);
                    var ao = Loop(c, period, 0f, op.ToArray()); ao.DelayTime = TimeSpan.FromSeconds(delay);
                    e2.StartAnimation("Offset.X", ax);
                    e2.StartAnimation("Offset.Y", ay);
                    e2.StartAnimation("RotationAngleInDegrees", ar);
                    e2.StartAnimation("Scale.Y", al2);
                    e2.StartAnimation("Opacity", ao);
                    burst.Children.InsertAtTop(e2);
                }
                layer.Children.InsertAtTop(burst);

                // razzo: sale dal basso fino al punto dello scoppio
                var rk = c.CreateSpriteVisual();
                var rkb = c.CreateColorBrush(Color.FromArgb(255, 255, 225, 160));
                var rmb = c.CreateMaskBrush(); rmb.Source = rkb; rmb.Mask = rocketMask;
                rk.Brush = rmb;
                rk.Size = new Vector2(2.4f, 14f);
                rk.CenterPoint = new Vector3(1.2f, 14f, 0);
                rk.Opacity = 0;
                var rp = c.CreateVector3KeyFrameAnimation();
                rp.Duration = TimeSpan.FromSeconds(T); rp.DelayTime = TimeSpan.FromSeconds(delay); rp.IterationBehavior = AnimationIterationBehavior.Forever;
                var ro = c.CreateScalarKeyFrameAnimation();
                ro.Duration = TimeSpan.FromSeconds(T); ro.DelayTime = TimeSpan.FromSeconds(delay); ro.IterationBehavior = AnimationIterationBehavior.Forever;
                var easeUp = c.CreateCubicBezierEasingFunction(new Vector2(0.2f, 0.6f), new Vector2(0.5f, 1f));
                for (int v = 0; v < Variants; v++)
                {
                    float t0 = v / (float)Variants, t1 = (v + rf) / Variants, t2 = (v + rf + 0.004f) / Variants;
                    rp.InsertKeyFrame(t0, new Vector3(lx[v] - 1.2f, h, 0));
                    rp.InsertKeyFrame(Math.Min(0.9995f, t1), new Vector3(bx[v] - 1.2f, by[v] - 14f, 0), easeUp);
                    ro.InsertKeyFrame(t0, 1f); ro.InsertKeyFrame(Math.Min(0.9995f, t1), 1f); ro.InsertKeyFrame(Math.Min(0.9996f, t2), 0f);
                }
                rp.InsertKeyFrame(1f, new Vector3(lx[0] - 1.2f, h, 0));
                ro.InsertKeyFrame(1f, 0f);
                rk.StartAnimation("Offset", rp);
                rk.StartAnimation("Opacity", ro);
                layer.Children.InsertAtTop(rk);
            }
        }

        static (float, float)[] Shift(List<(float, float)> l, float d)
        {
            var r = new (float, float)[l.Count];
            for (int i = 0; i < r.Length; i++) r[i] = (l[i].Item1, l[i].Item2 + d);
            return r;
        }

        // ------------------------------------------------------------------ tono filmico

        /// <summary>
        /// Tono filmico (curva ACES) con esposizione: una curva a potenza sui colori già disegnati sotto lo strato (copertina ed effetto).
        /// ACES è approssimata da una sola curva a potenza (amp 1,084, esponente 0,8, offset -0,109 a esposizione 0,86);
        /// l'esposizione moltiplica l'ingresso, e per una potenza equivale a scalare l'ampiezza.
        /// </summary>
        static SpriteVisual ToneLayer(Compositor c, float w, float h, int exposure)
        {
            try
            {
                double m = Math.Max(0.3, Math.Min(2.0, exposure / 86.0));
                float amp = (float)(1.084 * Math.Pow(m, 0.8));
                var gt = new GammaTransferEffect
                {
                    Source = new CompositionEffectSourceParameter("backdrop"), ClampOutput = true, AlphaDisable = true,
                    RedAmplitude = amp, RedExponent = 0.8f, RedOffset = -0.109f,
                    GreenAmplitude = amp, GreenExponent = 0.8f, GreenOffset = -0.109f,
                    BlueAmplitude = amp, BlueExponent = 0.8f, BlueOffset = -0.109f
                };
                var b = c.CreateEffectFactory(gt).CreateBrush();
                b.SetSourceParameter("backdrop", c.CreateBackdropBrush());
                var sv = c.CreateSpriteVisual();
                sv.Brush = b;
                sv.Size = new Vector2(w, h);
                return sv;
            }
            catch { return null; }
        }
    }
}
