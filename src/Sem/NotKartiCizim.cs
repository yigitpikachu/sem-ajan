// Masaüstündeki not kartının ölçüsü ve çizimi. Zemin, gölge ve renkler Yapılacaklar kartıyla ortaktır (IsKartiCizim).
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Linq;
using Sem.Arayuz;
using Sem.Mantik;

namespace Sem.Ajan
{
    enum NotBolge { Yok, Govde, Not, Kopya, Ekle, Liste, Kapat }

    /// <summary>Kartın içeriği, anlık hâli ve son çizimde oluşan tıklama bölgeleri (kart köşesine göre).</summary>
    class NotKartHali
    {
        /// <summary>Masaüstünde gösterilecek notlar.</summary>
        public List<NotKaydi> Masa = new List<NotKaydi>();
        public int Toplam; public bool Koyu, FareUstunde;
        public (NotBolge Tur, string Id, string Kopya) Uzerinde;
        /// <summary>Az önce kopyalanan bilgi: düğmesinde kısa süre "Kopyalandı" yazar.</summary>
        public string Kopyalanan = "";
        public readonly List<(RectangleF Alan, NotBolge Tur, string Id, string Kopya)> Bolgeler = new List<(RectangleF, NotBolge, string, string)>();

        public static NotKartHali Kur(List<NotKaydi> hepsi, bool koyu) => new NotKartHali { Masa = hepsi.Where(n => n.Masaustu).ToList(), Toplam = hepsi.Count, Koyu = koyu };
    }

    static class NotKartiCizim
    {
        const int UstH = 46, AltH = 38, KapaliH = 52, SatirH = 18, BaslikH = 22, CipH = 26, Kenar = 10;

        class Yer { public NotKaydi Not; public string Baslik, Govde; public int Y, H, GovdeH; public List<(NotBilgisi Bilgi, RectangleF Alan)> Cipler; public int CipH; }
        class Yerlesim { public Size Boy; public List<Yer> Notlar = new List<Yer>(); }

        static bool Kucuk(NotKartHali d) => d.Masa.Count == 0;

        static string Oz(string s) => new string(s.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();

        /// <summary>Kısa ilk satır başlıktır; uzun bir paragrafla başlayan notun başlığı yoktur.</summary>
        static (string, string) Bol(string metin)
        {
            var m = NotMantik.Duzelt(metin).Trim('\n', ' ', '\t'); int s = m.IndexOf('\n'); var ilk = (s < 0 ? m : m.Substring(0, s)).Trim();
            if (ilk.Length > 42) return ("", m.Length > 1200 ? m.Substring(0, 1200) : m);
            var d = s < 0 ? "" : m.Substring(s + 1).Trim('\n'); return (ilk, d.Length > 1200 ? d.Substring(0, 1200) : d);
        }

        static Yerlesim Diz(NotKartHali d, int enCokYukseklik)
        {
            var y = new Yerlesim();
            if (Kucuk(d)) { y.Boy = new Size(Tema.S(d.Toplam > 0 ? 238 : 204), Tema.S(d.Toplam > 0 ? KapaliH : 44)); return y; }
            int satir = d.Masa.Count == 1 ? 12 : d.Masa.Count == 2 ? 6 : 3, gen = IsKartiCizim.TamGenislik - 2 * Tema.S(18), sinir = Math.Max(Tema.S(200), Math.Min(Tema.S(440), enCokYukseklik)) - Tema.S(AltH), alt = Tema.S(UstH);
            using (var b = new Bitmap(1, 1)) using (var g = Graphics.FromImage(b))
                foreach (var n in d.Masa)
                {
                    var (baslik, govde) = Bol(n.Metin); var k = new Yer { Not = n, Baslik = baslik, Govde = govde, Y = alt, Cipler = CipDiz(g, NotMantik.Bilgiler(n.Metin), gen) }; k.CipH = k.Cipler.Count == 0 ? 0 : (int)k.Cipler.Max(c => c.Alan.Bottom) + Tema.S(8);
                    // Yalnız telefon ya da IBAN yazan satır düğmede zaten okunur, iki kez yazılmaz
                    govde = k.Govde = string.Join("\n", govde.Split('\n').Where(s => s.Trim() == "" || !k.Cipler.Any(c => Oz(c.Bilgi.Goster) == Oz(s) || Oz(c.Bilgi.Kopya) == Oz(s)))).Trim('\n');
                    if (govde != "")
                    {
                        int gerek = (int)Math.Ceiling(g.MeasureString(govde, Tema.Yazi(Tema.Pt.Govde), gen, StringFormat.GenericTypographic).Height);
                        float bir = g.MeasureString("Ağ", Tema.Yazi(Tema.Pt.Govde), gen, StringFormat.GenericTypographic).Height;
                        k.GovdeH = Math.Min(gerek, (int)Math.Ceiling(bir * satir)) + 1;
                    }
                    k.H = Tema.S(Kenar) + (baslik != "" ? Tema.S(BaslikH) : 0) + k.GovdeH + (n.Gonderilen ? Tema.S(SatirH) : 0) + k.CipH + Tema.S(Kenar);
                    // Sığmayan notlar "Tüm notlar"dan açılır; ilk not sığmazsa yazısı kısalır
                    if (alt + k.H > sinir) { if (y.Notlar.Count > 0) break; k.GovdeH = Math.Max(0, k.GovdeH - (alt + k.H - sinir)); k.H = sinir - alt; }
                    y.Notlar.Add(k); alt += k.H;
                }
            y.Boy = new Size(IsKartiCizim.TamGenislik, alt + Tema.S(AltH)); return y;
        }

        /// <summary>Kartı çizer. Resim her kenarda <see cref="IsKartiCizim.Pay"/> kadar geniştir. boy: gölgesiz ölçü.</summary>
        public static Bitmap Ciz(NotKartHali d, int enCokYukseklik, out Size boy)
        {
            var y = Diz(d, enCokYukseklik); boy = y.Boy; int pay = IsKartiCizim.Pay; var p = d.Koyu ? IsKartiCizim.Palet.Koyu : IsKartiCizim.Palet.Acik;
            var bmp = new Bitmap(boy.Width + pay * 2, boy.Height + pay * 2, PixelFormat.Format32bppArgb); d.Bolgeler.Clear();
            using (var g = Graphics.FromImage(bmp))
            {
                float yaricap = IsKartiCizim.Zemin(g, boy, p, d.Koyu); var kutu = new RectangleF(0, 0, boy.Width, boy.Height);
                var durum = g.Save(); using (var yol = Tema.Yuvarlak(kutu, yaricap)) g.SetClip(yol, CombineMode.Intersect);
                d.Bolgeler.Add((kutu, NotBolge.Govde, "", ""));
                if (Kucuk(d)) KucukCiz(g, d, p, boy); else TamCiz(g, d, p, y);
                g.Restore(durum); IsKartiCizim.Kenar(g, boy, p, yaricap);
                if (d.FareUstunde) d.Bolgeler.Add((IsKartiCizim.KapatCiz(g, d.Uzerinde.Tur == NotBolge.Kapat), NotBolge.Kapat, "", ""));
            }
            return bmp;
        }

        static void EkleCiz(Graphics g, NotKartHali d, IsKartiCizim.Palet p, float x, float orta) => d.Bolgeler.Add((IsKartiCizim.EkleCiz(g, p, x, orta, d.Uzerinde.Tur == NotBolge.Ekle), NotBolge.Ekle, "", ""));

        static void KucukCiz(Graphics g, NotKartHali d, IsKartiCizim.Palet p, Size boy)
        {
            d.Bolgeler.Add((new RectangleF(0, 0, boy.Width, boy.Height), d.Toplam > 0 ? NotBolge.Liste : NotBolge.Ekle, "", ""));
            float cap = Tema.S(24); var daire = new RectangleF(Tema.S(14), (boy.Height - cap) / 2f, cap, cap);
            using (var b = new SolidBrush(Color.FromArgb(d.Koyu ? 44 : 26, p.Vurgu))) g.FillEllipse(b, daire);
            Tema.Ikon(g, Ik.Not, daire, 14, p.Vurgu, 2f);
            float x = daire.Right + Tema.S(10), gen = boy.Width - x - Tema.S(42);
            if (d.Toplam == 0) Yaz(g, "Not ekle", Tema.YaziKalin(Tema.Pt.Govde), p.Yazi, new RectangleF(x, 0, gen, boy.Height));
            else
            {
                Yaz(g, "Notlar", Tema.YaziKalin(Tema.Pt.Govde), p.Yazi, new RectangleF(x, Tema.S(8), gen, Tema.S(18)));
                Yaz(g, d.Toplam + " not, masaüstünde yok", Tema.Yazi(Tema.Pt.Ikincil), p.Yazi2, new RectangleF(x, Tema.S(26), gen, Tema.S(17)));
            }
            EkleCiz(g, d, p, boy.Width - Tema.S(38), boy.Height / 2f);
        }

        static void TamCiz(Graphics g, NotKartHali d, IsKartiCizim.Palet p, Yerlesim y)
        {
            int x = Tema.S(18), sag = y.Boy.Width - x, alt = y.Boy.Height - Tema.S(AltH);
            Yaz(g, "Notlar", Tema.YaziKalin(Tema.Pt.Baslik), p.Yazi, new RectangleF(x, Tema.S(4), Tema.S(180), Tema.S(UstH - 4)));
            EkleCiz(g, d, p, sag - Tema.S(24), Tema.S(4) + Tema.S(UstH - 4) / 2f);
            foreach (var k in y.Notlar)
            {
                var alan = new RectangleF(0, k.Y, y.Boy.Width, k.H); d.Bolgeler.Add((alan, NotBolge.Not, k.Not.Id, ""));
                bool ust = d.Uzerinde.Id == k.Not.Id && d.Uzerinde.Tur == NotBolge.Not;
                if (ust) Tema.Doldur(g, new RectangleF(Tema.S(8), k.Y + Tema.S(2), y.Boy.Width - Tema.S(16), k.H - Tema.S(4)), Tema.S(10), p.Uzerinde);
                else if (k != y.Notlar[0] && !(d.Uzerinde.Tur == NotBolge.Not && y.Notlar[y.Notlar.IndexOf(k) - 1].Not.Id == d.Uzerinde.Id)) IsKartiCizim.Cizgi(g, p, x, sag, k.Y);
                float ic = k.Y + Tema.S(Kenar);
                if (k.Baslik != "") { Yaz(g, k.Baslik, Tema.YaziKalin(Tema.Pt.Govde), p.Yazi, new RectangleF(x, ic, sag - x, Tema.S(BaslikH - 2))); ic += Tema.S(BaslikH); }
                if (k.GovdeH > 0) { Tema.YaziCiz(g, k.Govde, Tema.Yazi(Tema.Pt.Govde), k.Baslik != "" ? p.Yazi2 : p.Yazi, new RectangleF(x, ic, sag - x, k.GovdeH), StringAlignment.Near, StringAlignment.Near, false); ic += k.GovdeH; }
                if (k.Not.Gonderilen) { Yaz(g, "Yönetimden", Tema.Yazi(Tema.Pt.Ikincil), p.Vurgu, new RectangleF(x, ic, sag - x, Tema.S(SatirH))); ic += Tema.S(SatirH); }
                if (k.Cipler.Count > 0) CiplerCiz(g, d, p, k, x, ic + Tema.S(8));
            }
            var ac = new RectangleF(0, alt, y.Boy.Width, Tema.S(AltH)); d.Bolgeler.Add((ac, NotBolge.Liste, "", ""));
            if (d.Uzerinde.Tur == NotBolge.Liste) using (var b = new SolidBrush(p.Uzerinde)) g.FillRectangle(b, ac);
            IsKartiCizim.Cizgi(g, p, 0, y.Boy.Width, alt);
            Yaz(g, d.Toplam > 1 ? "Tüm notlar (" + d.Toplam + ")" : "Tüm notlar", Tema.Yazi(Tema.Pt.Ikincil), p.Yazi2, new RectangleF(x, alt, sag - x - Tema.S(24), Tema.S(AltH)));
            Tema.Ikon(g, Ik.Ara, new RectangleF(sag - Tema.S(18), alt, Tema.S(18), Tema.S(AltH)), 14, p.Yazi2, 2f);
        }

        /// <summary>Telefon, IBAN gibi bilgiler: tıklayınca kopyalanır. Tek sıraya sığanlar görünür.</summary>
        /// <summary>Kopyalama düğmelerinin yeri (ilk düğmenin köşesine göre): sığmayan alt satıra geçer, en çok 3 satır.</summary>
        static List<(NotBilgisi, RectangleF)> CipDiz(Graphics g, List<NotBilgisi> l, int gen)
        {
            var r = new List<(NotBilgisi, RectangleF)>(); var f = Tema.Yazi(Tema.Pt.Ikincil); float x = 0; int satir = 0;
            foreach (var c in l)
            {
                float w = Math.Min(gen, Math.Max(En(g, c.Goster, f), En(g, "Kopyalandı", f)) + Tema.S(36));
                if (x > 0 && x + w > gen) { if (++satir == 3) break; x = 0; }
                r.Add((c, new RectangleF(x, satir * Tema.S(CipH + 6), w, Tema.S(CipH)))); x += w + Tema.S(6);
            }
            return r;
        }

        static void CiplerCiz(Graphics g, NotKartHali d, IsKartiCizim.Palet p, Yer k, int x, float y)
        {
            var f = Tema.Yazi(Tema.Pt.Ikincil);
            foreach (var (c, alan) in k.Cipler)
            {
                bool tamam = d.Kopyalanan == c.Kopya, uzerinde = d.Uzerinde.Tur == NotBolge.Kopya && d.Uzerinde.Id == k.Not.Id && d.Uzerinde.Kopya == c.Kopya;
                var r = alan; r.Offset(x, y);
                Tema.Doldur(g, r, Tema.S(8), uzerinde ? Color.FromArgb(d.Koyu ? 60 : 34, p.Vurgu) : p.Uzerinde);
                Tema.Ikon(g, tamam ? Ik.Tik : Ik.Kopyala, new RectangleF(r.X + Tema.S(8), r.Y, Tema.S(14), r.Height), 13, p.Vurgu, 1.8f);
                Yaz(g, tamam ? "Kopyalandı" : c.Goster, f, p.Vurgu, new RectangleF(r.X + Tema.S(27), r.Y, r.Width - Tema.S(34), r.Height));
                d.Bolgeler.Add((r, NotBolge.Kopya, k.Not.Id, c.Kopya));
            }
        }

        /// <summary>Kartın yazısı saydam zeminde GDI+ ile çizilir ve Windows'un kendi ölçüsünden geniştir: Tema.Olc ile ölçülünce numaranın sonu kesiliyordu.</summary>
        static float En(Graphics g, string s, Font f) => (float)Math.Ceiling(g.MeasureString(s, f, int.MaxValue, StringFormat.GenericTypographic).Width) + Tema.S(3);

        static void Yaz(Graphics g, string s, Font f, Color c, RectangleF r) => Tema.YaziCiz(g, s, f, c, r);
    }
}
