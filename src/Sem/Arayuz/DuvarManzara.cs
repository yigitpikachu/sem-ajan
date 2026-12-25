// Mevsim manzaraları (1.9.36): katmanlı tepeler, deniz ve ağaçlar; koddan çizilir. "kurumsal" ve "otomatik" kipleri bunları kullanır.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;

namespace Sem.Arayuz
{
    public static partial class Duvar
    {
        public class Sahne
        {
            /// <summary>0 kış, 1 ilkbahar, 2 yaz, 3 sonbahar.</summary>
            public int Mevsim;
            public Color[] Gok; public Color Gunes, Uzak, Yakin; public float Gx, Gy, Gr; public int Seed;
        }

        static Color C(int v) => Color.FromArgb(255, (v >> 16) & 255, (v >> 8) & 255, v & 255);

        /// <summary>O güne düşen manzara: her mevsimde iki görünüm, ayın 1'inde ve 16'sında değişir.</summary>
        public static Tasarim Manzara(DateTime t)
        {
            int m = t.Month == 12 || t.Month <= 2 ? 0 : t.Month <= 5 ? 1 : t.Month <= 8 ? 2 : 3;
            return Manzara(m, t.Day <= 15 ? 0 : 1);
        }

        /// <summary>gorunum: 0 gündüz, 1 ikinci görünüm, 2 koyu tema.</summary>
        public static Tasarim Manzara(int mevsim, int gorunum)
        {
            Tasarim Y(bool koyu, int g0, int g1, int g2, int gunes, float gx, float gy, float gr, int uzak, int yakin, int seed) => new Tasarim
            {
                Kod = new[] { "kis", "ilkbahar", "yaz", "sonbahar" }[mevsim],
                Ust = new[] { "KIŞ", "İLKBAHAR", "YAZ", "SONBAHAR" }[mevsim],
                Baslik = new[] { "Sıcacık bir kış\ndileriz", "Her şey yeniden\nyeşeriyor", "Güneşli günler,\nmutlu çocuklar", "Yeni bir dönem,\nyeni umutlar" }[mevsim],
                Alt = Motto, Koyu = koyu,
                Sahne = new Sahne { Mevsim = mevsim, Gok = new[] { C(g0), C(g1), C(g2) }, Gunes = C(gunes), Gx = gx, Gy = gy, Gr = gr, Uzak = C(uzak), Yakin = C(yakin), Seed = seed },
            };
            switch (mevsim * 3 + gorunum)
            {
                case 0: return Y(false, 0xBFD6F2, 0xDCE8F8, 0xF6E9E4, 0xFFF6E8, .37f, .36f, 46, 0x6F8DBA, 0xE9F0FA, 11);
                case 1:
                case 2: return Y(true, 0x0E1630, 0x22305A, 0x5A5F8C, 0xF3F1DF, .34f, .27f, 40, 0x3B4A78, 0x141C38, 23);
                case 3: return Y(false, 0xC4E4F6, 0xE6F3F4, 0xFFF1DC, 0xFFF3C4, .36f, .33f, 50, 0x8BBF9A, 0x4E8B4C, 31);
                case 4: return Y(false, 0xC9C3EE, 0xF3CFDD, 0xFFE4C2, 0xFFF0D0, .31f, .56f, 62, 0x8E9BB4, 0x43704F, 47);
                case 5: return Y(true, 0x151A3A, 0x3B3266, 0x8A5C7E, 0xF3F1DF, .34f, .27f, 40, 0x3A4668, 0x16261F, 39);
                case 6: return Y(false, 0x9FD8F2, 0xCDEDF4, 0xFFF0CF, 0xFFE08A, .35f, .40f, 66, 0x4F9A86, 0x1F86B0, 52);
                case 7:
                case 8: return Y(true, 0x2A2F66, 0x9A4F7C, 0xFF9A5C, 0xFFD27A, .34f, .62f, 80, 0x4A2F55, 0x2B3A6B, 64);
                case 9: return Y(false, 0xCFE0EA, 0xF4E6D2, 0xFCD9AE, 0xFFE3A6, .36f, .42f, 56, 0xC08A62, 0x7A4A30, 71);
                default: return Y(true, 0x1F2344, 0x6E3F5E, 0xE88A55, 0xFFC27A, .33f, .60f, 70, 0x6A3B4A, 0x2A1B28, 83);
            }
        }

        static void GokCiz(Graphics g, int w, int h, Color[] c)
        {
        using (var b = new LinearGradientBrush(new Rectangle(0, 0, w, h), c[0], c[2], 90f))
        {
            b.InterpolationColors = new ColorBlend { Colors = new[] { c[0], c[1], c[2], c[2] }, Positions = new[] { 0f, .45f, .72f, 1f } };
            g.FillRectangle(b, 0, 0, w, h);
        }
    }
        static void Isik(Graphics g, float cx, float cy, float r, Color c, int alfa)
        {
        using (var p = new GraphicsPath())
        {
            p.AddEllipse(cx - r, cy - r, r * 2, r * 2);
            using (var b = new PathGradientBrush(p)) { b.CenterColor = Color.FromArgb(alfa, c); b.SurroundColors = new[] { Color.FromArgb(0, c) }; g.FillPath(b, p); }
        }
    }
        static float Sirt(float x, int w, double taban, double genlik, Random r, double[] f)
        => (float)(taban + genlik * (Math.Sin(x / w * f[0] + f[1]) * .62 + Math.Sin(x / w * f[2] + f[3]) * .28 + Math.Sin(x / w * f[4] + f[5]) * .10));
        static Func<float, float> Tepe(int w, double taban, double genlik, int seed)
        {
        var r = new Random(seed);
        var f = new[] { 3.5 + r.NextDouble() * 2.5, r.NextDouble() * 6.28, 7 + r.NextDouble() * 4, r.NextDouble() * 6.28, 15 + r.NextDouble() * 6, r.NextDouble() * 6.28 };
        return x => Sirt(x, w, taban, genlik, r, f);
    }
        static void Katman(Graphics g, int w, int h, Func<float, float> y, Color ust, Color alt)
        {
        using (var p = new GraphicsPath())
        {
            var n = w / 6 + 2; var pts = new PointF[n + 2]; float min = h;
            for (int i = 0; i < n; i++) { float x = i * 6; pts[i] = new PointF(x, y(x)); min = Math.Min(min, pts[i].Y); }
            pts[n] = new PointF(w + 10, h + 2); pts[n + 1] = new PointF(0, h + 2);
            p.AddPolygon(pts);
            using (var b = new LinearGradientBrush(new RectangleF(0, min - 2, w, h - min + 6), ust, alt, 90f)) g.FillPath(b, p);
        }
    }
        static void CamAgaci(Graphics g, float x, float y, float boy, Color c, Color? kar)
        {
        using (var b = new SolidBrush(c)) g.FillRectangle(b, x - boy * .025f, y - boy * .14f, boy * .05f, boy * .18f);
        for (int k = 0; k < 3; k++)
        {
            float alt = y - boy * (.10f + k * .23f), gen = boy * (.25f - k * .055f), tepe = alt - boy * .42f;
            using (var b = new SolidBrush(c)) g.FillPolygon(b, new[] { new PointF(x - gen, alt), new PointF(x, tepe), new PointF(x + gen, alt) });
            if (kar is Color kc) using (var b = new SolidBrush(kc)) g.FillPolygon(b, new[] { new PointF(x - gen * .42f, tepe + boy * .17f), new PointF(x, tepe), new PointF(x + gen * .42f, tepe + boy * .17f), new PointF(x + gen * .14f, tepe + boy * .14f), new PointF(x - gen * .1f, tepe + boy * .19f) });
        }
    }
        static void Agac(Graphics g, Random r, float x, float y, float boy, Color govde, Color[] yaprak)
        {
        using (var p = new Pen(govde, boy * .045f) { StartCap = LineCap.Round, EndCap = LineCap.Round })
        {
            g.DrawLine(p, x, y, x, y - boy * .55f);
            p.Width = boy * .025f; g.DrawLine(p, x, y - boy * .30f, x - boy * .14f, y - boy * .48f); g.DrawLine(p, x, y - boy * .38f, x + boy * .13f, y - boy * .55f);
        }
        float cx = x, cy = y - boy * .66f;
        for (int i = 0; i < 9; i++)
        {
            double a = i / 9.0 * 6.283; float rr = boy * (.14f + (float)r.NextDouble() * .06f);
            float ox = (float)Math.Cos(a) * boy * .17f, oy = (float)Math.Sin(a) * boy * .13f;
            using (var b = new SolidBrush(yaprak[i % yaprak.Length])) g.FillEllipse(b, cx + ox - rr, cy + oy - rr, rr * 2, rr * 2);
        }
        using (var b = new SolidBrush(yaprak[0])) g.FillEllipse(b, cx - boy * .2f, cy - boy * .17f, boy * .4f, boy * .34f);
    }

        static Bitmap ManzaraCiz(Tasarim t, int w, int h, string oda, Image logo)
        {
            var v = t.Sahne;
            var bmp = new Bitmap(w, h, PixelFormat.Format32bppArgb); float s = h / 1080f; var r = new Random(v.Seed);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality; g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            GokCiz(g, w, h, v.Gok);
            var gun = v.Gunes; float gx = v.Gx * w, gy = v.Gy * h, gr = v.Gr * s;
            Isik(g, gx, gy, gr * 5.5f, gun, t.Koyu ? 60 : 130);
            using (var b = new SolidBrush(gun)) g.FillEllipse(b, gx - gr, gy - gr, gr * 2, gr * 2);
            if (t.Koyu) for (int i = 0; i < 90; i++) { float x = r.Next(w), y = r.Next((int)(h * .55)), q = (float)(.6 + r.NextDouble() * 1.4) * s; using (var b = new SolidBrush(Color.FromArgb(40 + r.Next(120), 255, 255, 255))) g.FillEllipse(b, x, y, q * 2, q * 2); }

            var uzak = v.Uzak; var yakin = v.Yakin; var ufuk = v.Gok[2];
            if (v.Mevsim == 2)
            {
                // yaz: deniz, güneşin yansıması, ada ve yelkenli
                float su = h * .70f;
                var ada = Tepe(w, h * .80, h * .09, v.Seed);
                Katman(g, w, h, x => Math.Min(su + 2, ada(x) - (float)(x < w * .28 ? (w * .28 - x) * .22 : 0) + (float)(x > w * .28 ? (x - w * .28) * .55 : 0)), Karistir(uzak, ufuk, .45), Karistir(uzak, ufuk, .25));
                using (var b = new LinearGradientBrush(new RectangleF(0, su - 1, w, h - su + 2), Karistir(yakin, ufuk, .55), Karistir(yakin, Color.Black, .12), 90f)) g.FillRectangle(b, 0, su, w, h - su);
                for (int i = 0; i < 70; i++)
                {
                    float oran = i / 70f, y = su + 6 * s + oran * (h - su - 20 * s), gen = (20 + (float)r.NextDouble() * 120) * s * (.5f + oran), x = gx + (float)(r.NextDouble() - .5) * gr * (2 + oran * 5) - gen / 2;
                    using (var p = new Pen(Color.FromArgb((int)(150 * (1 - oran * .7)), Karistir(gun, Color.White, .4)), (1.5f + oran * 2.5f) * s) { StartCap = LineCap.Round, EndCap = LineCap.Round }) g.DrawLine(p, x, y, x + gen, y);
                }
                float bx = w * .62f, by = su + 34 * s;
                using (var b = new SolidBrush(Color.FromArgb(235, 255, 255, 255))) { g.FillPolygon(b, new[] { new PointF(bx, by - 96 * s), new PointF(bx, by - 6 * s), new PointF(bx + 50 * s, by - 6 * s) }); g.FillPolygon(b, new[] { new PointF(bx - 6 * s, by - 74 * s), new PointF(bx - 6 * s, by - 6 * s), new PointF(bx - 40 * s, by - 6 * s) }); }
                using (var b = new SolidBrush(Karistir(yakin, Color.Black, .35))) g.FillPolygon(b, new[] { new PointF(bx - 52 * s, by), new PointF(bx + 58 * s, by), new PointF(bx + 36 * s, by + 16 * s), new PointF(bx - 34 * s, by + 16 * s) });
                var kum = Tepe(w, h * .965, h * .035, v.Seed + 9);
                Katman(g, w, h, x => kum(x) + (float)(x / w * h * .10) - h * .02f, Karistir(C(0xF2D3A2), ufuk, t.Koyu ? .7 : .1), Karistir(C(0xD9AE7A), yakin, t.Koyu ? .6 : .05));
            }
            else
            {
                var t1 = Tepe(w, h * .70, h * .070, v.Seed); var t2 = Tepe(w, h * .77, h * .055, v.Seed + 1);
                var t3 = Tepe(w, h * .86, h * .045, v.Seed + 2); var t4 = Tepe(w, h * .945, h * .030, v.Seed + 3);
                Katman(g, w, h, t1, Karistir(uzak, ufuk, .55), Karistir(uzak, ufuk, .35));
                Katman(g, w, h, t2, Karistir(uzak, ufuk, .2), Karistir(uzak, yakin, .25));
                var cimen = Karistir(uzak, yakin, .55);
                if (v.Mevsim == 0) for (int i = 0; i < 46; i++) { float x = r.Next(w); CamAgaci(g, x, t2(x) + (8 + r.Next(30)) * s, (34 + r.Next(36)) * s, Karistir(uzak, yakin, .6), t.Koyu ? (Color?)null : Color.FromArgb(220, 255, 255, 255)); }
                Katman(g, w, h, t3, Karistir(uzak, yakin, .55), Karistir(uzak, yakin, .75));
                Color[][] tac = v.Mevsim == 1
                    ? new[] { new[] { C(0xF7B8CC), C(0xF9CBDA), C(0xF2A3BD) }, new[] { C(0xFFF0F3), C(0xFADDE6), C(0xF6CBD8) } }
                    : new[] { new[] { C(0xE8873A), C(0xF2A04B), C(0xD9702E) }, new[] { C(0xC8452F), C(0xDB5B38), C(0xB13A2B) }, new[] { C(0xF0B641), C(0xF6C75A), C(0xDD9E2E) } };
                if (t.Koyu) foreach (var l in tac) for (int i = 0; i < l.Length; i++) l[i] = Karistir(l[i], v.Gok[0], .45);
                float[] agacX = { .06f, .10f, .17f, .50f, .56f, .80f, .88f, .93f };
                for (int i = 0; i < agacX.Length; i++)
                {
                    float x = w * agacX[i] + r.Next(-20, 20) * s, boy = (i % 3 == 0 ? 190 : i % 3 == 1 ? 130 : 95) * s;
                    if (v.Mevsim == 0) CamAgaci(g, x, t3(x) + 14 * s, boy * 1.15f, t.Koyu ? Karistir(yakin, Color.Black, .1) : Karistir(uzak, C(0x14305A), .45), t.Koyu ? Color.FromArgb(120, 255, 255, 255) : Color.FromArgb(245, 255, 255, 255));
                    else Agac(g, r, x, t3(x) + 12 * s, boy, Karistir(yakin, C(0x4A2E22), .6), tac[i % tac.Length]);
                }
                Katman(g, w, h, t4, Karistir(yakin, uzak, .15), yakin);
                if (v.Mevsim == 0) for (int i = 0; i < 260; i++) { float x = r.Next(w), y = r.Next(h), q = (float)(1 + r.NextDouble() * 2.6) * s; using (var b = new SolidBrush(Color.FromArgb(70 + r.Next(150), 255, 255, 255))) g.FillEllipse(b, x, y, q * 2, q * 2); }
                if (v.Mevsim == 1 || v.Mevsim == 3)
                    for (int i = 0; i < 46; i++)
                    {
                        float x = r.Next((int)(w * .5)) + (i % 4 == 0 ? w * .5f : 0), y = h * .18f + r.Next((int)(h * .76)), q = (float)(5 + r.NextDouble() * 9) * s;
                        var c = tac[r.Next(tac.Length)][0]; var st = g.Save(); g.TranslateTransform(x, y); g.RotateTransform(r.Next(360));
                        using (var b = new SolidBrush(Color.FromArgb(200, c))) g.FillEllipse(b, -q, -q * .48f, q * 2, q * .96f); g.Restore(st);
                    }
            }

                // Yazı sağ yarıda, gökyüzünde (sol üst masaüstü simgelerine kalır)
                var yazi = t.Koyu ? C(0xF4F5F8) : C(0x172033); var yazi2 = t.Koyu ? Color.FromArgb(190, 235, 238, 245) : Color.FromArgb(175, 23, 32, 51);
                float sol = Math.Max(w * 0.40f, w - 800 * s), y0 = h * .20f;
                if (logo != null) LogoCiz(g, logo, new RectangleF(sol - 4 * s, y0, 96 * s, 96 * s), t.Koyu && LogoTekRenk ? Color.White : (Color?)null, 1f);
                y0 += 130 * s;
                using (var f = F(17 * s, "yari")) using (var b = new SolidBrush(yazi2)) Aralikli(g, t.Ust, f, b, sol, y0, 3.2f * s);
                y0 += 40 * s;
                using (var f = F(76 * s, "ince")) using (var b = new SolidBrush(yazi))
                    foreach (var satir in t.Baslik.Split('\n')) { g.DrawString(satir, f, b, sol - 6 * s, y0); y0 += 94 * s; }
                y0 += 14 * s;
                using (var f = F(22 * s)) using (var b = new SolidBrush(yazi2)) g.DrawString(t.Alt, f, b, sol - 2 * s, y0);
                if (!string.IsNullOrWhiteSpace(oda))
                    using (var fu = F(13 * s, "yari")) using (var fa = F(28 * s, "yari"))
                    using (var b = new SolidBrush(yazi)) using (var b2 = new SolidBrush(yazi2))
                    {
                        g.DrawString("BU BİLGİSAYAR", fu, b2, w - 72 * s - g.MeasureString("BU BİLGİSAYAR", fu).Width, 56 * s);
                        g.DrawString(oda, fa, b, w - 70 * s - g.MeasureString(oda, fa).Width, 76 * s);
                    }
            }
            Doku(bmp, 3);
            return bmp;
        }
    }
}
