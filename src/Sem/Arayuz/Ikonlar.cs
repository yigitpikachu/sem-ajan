// Çizgi ikonlar: 24×24 kutuda SVG yol verisi, 1.6 kalınlık, yuvarlak uç ve köşe (tasarım B, sembol seti).
// Ik adları eski sabitlerle aynı kalır (kayıtlı "simge" değerleri ve ağ iletisi bozulmasın); her ad bir vektöre eşlenir.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;

namespace Sem.Arayuz
{
    /// <summary>İkon adları. Değer, eski yazı tipi karakteri (kayıtlı veriyle uyumluluk); çizim <see cref="Vektor"/> ile yapılır.</summary>
    public static class Ik
    {
        public const string Masaustu = "\uf35a", Megafon = "\uf538", Yukle = "\uf1a5", Indir = "\uf151", Kilit = "\ue790",
            Guc = "\uf60f", Yenile = "\uf13e", Gunes = "\uf8a2", Saat = "\uf2de", Takvim = "\ue24f", Duraklat = "\ue8cf",
            Resim = "\uf489", Yazici = "\uf62b", Anahtar_ = "\uf8c1", ProgramEkle = "\uf137", Esitle = "v:esitle", Ekle = "\uf10a",
            Sil = "\uf34d", Anahtar = "\uf4b7", Gecmis = "\uf47f", Tik = "\uf295", TikDaire = "\uf299", Kapat = "\uf36a",
            Daha = "\ue825", Klasor = "\uf419", Belge = "\uf379", Ara = "\uf690", Ayar = "\uf6aa", Uyari = "\uf86a",
            Bilgi = "\uf4a4", Kisi = "\uf5be", Yukari = "\uf19c", Ev = "\uf481", Gonder = "\uf69a", Zamanlayici = "\uf827",
            Kalkan = "\ueac9", HepsiniSec = "\uea87", Dizustu = "\uf4c4", Zil = "\uf115", Sag = "\uf2b1", Kopuk = "\uf60a",
            Daire = "\uf2bc", Uygulamalar = "\uf134", HataDaire = "\uf3f2", Goz = "\ue5f3", Sol = "\uf15c", Eksi = "\uebd1",
            KapatDaire = "\uf36e",
            Kamera = "\uf255", Liste = "\uf4ee", Kareler = "\uf463", Kisiler = "\uf5a9", Duzenle = "\uf3de",
            Mezuniyet = "\ue6e7", Kalp = "\uf47a", Bina = "\uf205", Kitap = "\uf8fe", Yapboz = "\ue9ea",
            Muzik = "\ue855", Firca = "\uf593", Sohbet = "\uf287", Secenekler = "\uf588", Buyut = "\uf160",
            Ac = "\uf583", Etiket = "\uf77d", Yildiz = "\uf710", Ogretmen = "\uf5ce", Oyun = "\uf451",
            Okundu = "\uf522", AsagiOk = "\uf2a4", Pencere = "\uee5e", GozKapali = "\ue5f6", Parilti = "\ueb34",
            Telefon = "\uf5e1", YaziciIk = "\uf62b", GonderOk = "\uf69a", Kopyala = "\uf32c", BulutYukle = "\ue394",
            Dosya = "v:dosya", KlasorAc = "\uf42f", Fotograf = "\uf489", DuvarKagidi = "\uf867", Paylas = "\uf6b0", Esitle2 = "\uf191";

        // Tasarım B ile gelen yeni ikonlar (yalnız ad; eski karşılığı yok)
        public const string Aktivite = "v:act", Wifi = "v:wifi", Paket = "v:pkg", IngilizAnahtari = "v:wrench",
            Kucult = "v:min", Buyult = "v:max", PencereGeri = "v:restore", Geri = "v:geri", Nokta = "v:nokta", Yazdir = "v:prn", Ekran = "v:pc", Not = "v:not", Igne = "v:igne", Ay = "v:ay";
    }

    /// <summary>Vektör ikon çizici. Bütün çizimler buradan geçer: <see cref="Ciz"/>.</summary>
    public static class Vektor
    {
        static string Daire(float cx, float cy, float r) =>
            F("M{0} {1}a{2} {2} 0 1 0 {3} 0a{2} {2} 0 1 0 {4} 0", cx - r, cy, r, 2 * r, -2 * r);
        static string Kutu(float x, float y, float w, float h, float rx) => rx <= 0
            ? F("M{0} {1}h{2}v{3}h{4}z", x, y, w, h, -w)
            : F("M{0} {1}h{2}a{3} {3} 0 0 1 {3} {3}v{4}a{3} {3} 0 0 1 {5} {3}h{6}a{3} {3} 0 0 1 {5} {5}v{7}a{3} {3} 0 0 1 {3} {5}z",
                x + rx, y, w - 2 * rx, rx, h - 2 * rx, -rx, -(w - 2 * rx), -(h - 2 * rx));
        static string F(string f, params object[] a)
        {
            for (int i = 0; i < a.Length; i++) a[i] = Convert.ToSingle(a[i]).ToString(CultureInfo.InvariantCulture);
            return string.Format(CultureInfo.InvariantCulture, f, a);
        }

        static readonly Dictionary<string, string> veri = new Dictionary<string, string>();
        static readonly Dictionary<string, GraphicsPath> onbellek = new Dictionary<string, GraphicsPath>();
        static readonly Dictionary<string, List<PointF>> noktalar = new Dictionary<string, List<PointF>>();

        static void T(string ad, string yol) { veri[ad] = yol; }

        static Vektor()
        {
            // Mockup sembolleri
            string pc = Kutu(3, 4, 18, 12, 2) + "M8 20h8M12 16v4";
            string meg = "M3 11v2a1 1 0 0 0 1 1h2l5 4V6L6 10H4a1 1 0 0 0-1 1zM15 9a3 3 0 0 1 0 6M18 6a7 7 0 0 1 0 12";
            string act = "M3 12h4l3-7 4 14 3-7h4";
            string hrt = "M12 20s-7-4.4-7-10a4 4 0 0 1 7-2.6A4 4 0 0 1 19 10c0 5.6-7 10-7 10z";
            string doc = "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5M9 13h6M9 17h4";
            string prn = "M7 9V3h10v6M7 18H5a2 2 0 0 1-2-2v-5a2 2 0 0 1 2-2h14a2 2 0 0 1 2 2v5a2 2 0 0 1-2 2h-2" + Kutu(7, 14, 10, 7, 1);
            string wifi = "M2 9a15 15 0 0 1 20 0M5 12.5a10 10 0 0 1 14 0M8.5 16a5 5 0 0 1 7 0M12 19.5v.01";
            string tri = "M10.3 4 2.6 18a2 2 0 0 0 1.7 3h15.4a2 2 0 0 0 1.7-3L13.7 4a2 2 0 0 0-3.4 0zM12 10v4M12 17.5v.01";
            string key = Daire(8, 15, 4) + "M11 12l9-9M17 6l3 3M14 9l2 2";
            string plus = "M12 5v14M5 12h14";
            string lck = Kutu(5, 11, 14, 10, 2) + "M8 11V7a4 4 0 0 1 8 0v4";
            string rf = "M20 11a8 8 0 0 0-14.7-4M4 4v4h4M4 13a8 8 0 0 0 14.7 4M20 20v-4h-4";
            string gear = Daire(12, 12, 3) + "M19.4 15a1.7 1.7 0 0 0 .3 1.8l.1.1a2 2 0 1 1-2.8 2.8l-.1-.1a1.7 1.7 0 0 0-1.8-.3 1.7 1.7 0 0 0-1 1.5V21a2 2 0 1 1-4 0v-.1a1.7 1.7 0 0 0-1.1-1.5 1.7 1.7 0 0 0-1.8.3l-.1.1a2 2 0 1 1-2.8-2.8l.1-.1a1.7 1.7 0 0 0 .3-1.8 1.7 1.7 0 0 0-1.5-1H3a2 2 0 1 1 0-4h.1a1.7 1.7 0 0 0 1.5-1.1 1.7 1.7 0 0 0-.3-1.8l-.1-.1a2 2 0 1 1 2.8-2.8l.1.1a1.7 1.7 0 0 0 1.8.3H9a1.7 1.7 0 0 0 1-1.5V3a2 2 0 1 1 4 0v.1a1.7 1.7 0 0 0 1 1.5 1.7 1.7 0 0 0 1.8-.3l.1-.1a2 2 0 1 1 2.8 2.8l-.1.1a1.7 1.7 0 0 0-.3 1.8V9a1.7 1.7 0 0 0 1.5 1H21a2 2 0 1 1 0 4h-.1a1.7 1.7 0 0 0-1.5 1z";
            string dl = "M12 4v11M7 10l5 5 5-5M5 20h14";
            string up = "M12 16V5M7 10l5-5 5 5M5 20h14";
            string snd = "M21 3 10 14M21 3l-7 18-4-7-7-4z";
            string fld = "M3 7a2 2 0 0 1 2-2h4l2 2h8a2 2 0 0 1 2 2v8a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z";
            string pwr = "M12 3v9M6.3 6.3a8 8 0 1 0 11.4 0";
            string rst = "M3 12a9 9 0 1 0 3-6.7L3 8M3 3v5h5";
            string more = "M5 12h.01M12 12h.01M19 12h.01";
            string src = Daire(11, 11, 7) + "M20 20l-4-4";
            string grd = Kutu(4, 4, 7, 7, 1.5f) + Kutu(13, 4, 7, 7, 1.5f) + Kutu(4, 13, 7, 7, 1.5f) + Kutu(13, 13, 7, 7, 1.5f);
            string lst = "M8 6h12M8 12h12M8 18h12M4 6v.01M4 12v.01M4 18v.01";
            string ok = "m5 12 5 5 9-10";
            string clk = Daire(12, 12, 9) + "M12 7v5l3 2";
            string x = "M6 6l12 12M18 6 6 18";
            string cpy = Kutu(9, 9, 11, 11, 2) + "M5 15V6a2 2 0 0 1 2-2h8";
            string cam = Kutu(3, 6, 18, 13, 2) + Daire(12, 12.5f, 3) + "M8 6l1.5-2h5L16 6";
            string info = Daire(12, 12, 9) + "M12 11v5M12 8v.01";
            string edit = "M4 20h4L19 9l-4-4L4 16z";
            string tag = "M3 12V4h8l9 9-8 8z" + Daire(7.5f, 8.5f, 1);
            string cal = Kutu(4, 5, 16, 16, 2) + "M4 10h16M9 3v4M15 3v4";
            string sun = Daire(12, 12, 4) + "M12 2v2M12 20v2M4 12H2M22 12h-2M5 5l1.5 1.5M17.5 17.5 19 19M5 19l1.5-1.5M17.5 6.5 19 5";
            string img = Kutu(3, 4, 18, 16, 2) + Daire(9, 10, 2) + "M21 16l-5-5-9 9";
            string trash = "M4 7h16M10 11v6M14 11v6M6 7l1 13h10l1-13M9 7V4h6v3";
            string brush = "M14 4l6 6-8 8-6-6zM6 12l-3 8 8-3";
            string pkg = "M3 7l9-4 9 4v10l-9 4-9-4zM3 7l9 4 9-4M12 11v10";
            string wrench = "M15 6a4 4 0 0 0 5 5l-9 9a2.1 2.1 0 0 1-3-3l9-9a4 4 0 0 1-2-2z";
            string pause = "M9 5v14M15 5v14";
            string phn = Kutu(7, 2.5f, 10, 19, 2.5f) + "M11 18h2";
            string eye = "M2 12s4-7 10-7 10 7 10 7-4 7-10 7S2 12 2 12z" + Daire(12, 12, 3);
            string daireX = Daire(12, 12, 9) + "M9 9l6 6M15 9l-6 6";
            string daireTik = Daire(12, 12, 9) + "M8 12.5l2.8 2.8L16 9.5";

            T(Ik.Masaustu, pc); T(Ik.Ekran, pc); T(Ik.Pencere, Kutu(3, 4, 18, 12, 2) + "M8 20h8M12 16v4M9 8.5l2.5 2.5L9 13.5");
            T(Ik.Megafon, meg); T(Ik.Aktivite, act); T(Ik.Kalp, hrt); T(Ik.Belge, doc);
            T(Ik.Dosya, "M14 3H7a2 2 0 0 0-2 2v14a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8zM14 3v5h5");
            T(Ik.Yazici, prn); T(Ik.YaziciIk, prn); T(Ik.Yazdir, prn);
            T(Ik.Wifi, wifi);
            T(Ik.Kopuk, "M2 9a15 15 0 0 1 4.2-2.9M10 5.1A15 15 0 0 1 22 9M5 12.5a10 10 0 0 1 3.4-2.2M8.5 16a5 5 0 0 1 6-.8M12 19.5v.01M3 3l18 18");
            T(Ik.Uyari, tri); T(Ik.Anahtar, key); T(Ik.Ekle, plus); T(Ik.Kilit, lck);
            T(Ik.Yenile, rf); T(Ik.Esitle2, rf); T(Ik.Ayar, gear);
            T(Ik.Indir, dl); T(Ik.Esitle, dl); T(Ik.Yukle, up);
            T(Ik.Gonder, snd); T(Ik.GonderOk, snd); T(Ik.Klasor, fld);
            T(Ik.KlasorAc, "M3 17V7a2 2 0 0 1 2-2h4l2 2h6a2 2 0 0 1 2 2v1M3 17l2.4-6.2A1.5 1.5 0 0 1 6.8 10H21l-2.6 7.7a1.8 1.8 0 0 1-1.7 1.3H5a2 2 0 0 1-2-2z");
            T(Ik.Guc, pwr); T(Ik.Gecmis, rst + "M12 8v4l3 2"); T(Ik.Geri, rst);
            T(Ik.Daha, more); T(Ik.Ara, src); T(Ik.Kareler, grd); T(Ik.Uygulamalar, grd); T(Ik.Liste, lst);
            T(Ik.Tik, ok); T(Ik.Okundu, "m2 12.5 4.5 4.5 8.5-9.5M12 16l1 1 9-9.5");
            T(Ik.Saat, clk); T(Ik.Zamanlayici, Daire(12, 13, 8) + "M12 9v4l2.5 1.5M9 2h6");
            T(Ik.Kucult, "M6 12h12"); T(Ik.Eksi, "M6 12h12"); T(Ik.Buyult, Kutu(6, 6, 12, 12, 1)); T(Ik.PencereGeri, Kutu(5, 8.5f, 10.5f, 10.5f, 1) + "M8.5 8.5V6a1 1 0 0 1 1-1H18a1 1 0 0 1 1 1v8.5a1 1 0 0 1-1 1h-3");
            T(Ik.Kapat, x); T(Ik.Kopyala, cpy); T(Ik.Kamera, cam); T(Ik.Bilgi, info); T(Ik.Duzenle, edit); T(Ik.Etiket, tag);
            T(Ik.Takvim, cal); T(Ik.Gunes, sun); T(Ik.Ay, "M20.5 14.2A8.5 8.5 0 1 1 9.8 3.5a6.8 6.8 0 0 0 10.7 10.7z"); T(Ik.Resim, img); T(Ik.Fotograf, img);
            T(Ik.DuvarKagidi, Kutu(3, 4, 18, 16, 2) + "M3 16l5-5 4 4 3-3 6 6" + Daire(16, 8.5f, 1.5f));
            T(Ik.Sil, trash); T(Ik.Firca, brush); T(Ik.ProgramEkle, pkg); T(Ik.Paket, pkg);
            T(Ik.Anahtar_, wrench); T(Ik.IngilizAnahtari, wrench);
            T(Ik.Duraklat, pause); T(Ik.Telefon, phn); T(Ik.Goz, eye);
            T(Ik.GozKapali, "M3 3l18 18M10.6 5.1A10 10 0 0 1 12 5c6 0 10 7 10 7a17 17 0 0 1-3.2 3.9M6.6 6.6C3.8 8.4 2 12 2 12s4 7 10 7a9.6 9.6 0 0 0 5.4-1.6M9.9 9.9a3 3 0 0 0 4.2 4.2");
            T(Ik.TikDaire, daireTik); T(Ik.HataDaire, daireX); T(Ik.KapatDaire, daireX);
            T(Ik.HepsiniSec, Kutu(4, 4, 16, 16, 3) + "M8 12.5l2.8 2.8L16 9.5");
            T(Ik.Kisi, Daire(12, 8, 4) + "M4 21a8 8 0 0 1 16 0");
            T(Ik.Kisiler, Daire(9, 8, 3.5f) + "M2.5 20a6.5 6.5 0 0 1 13 0M16 4.6a3.5 3.5 0 0 1 0 6.8M18 14.2a6.5 6.5 0 0 1 3.5 5.8");
            T(Ik.Yukari, "m6 15 6-6 6 6"); T(Ik.AsagiOk, "m6 9 6 6 6-6"); T(Ik.Sag, "m9 6 6 6-6 6"); T(Ik.Sol, "m15 6-6 6 6 6");
            T(Ik.Ev, "M4 11 12 4l8 7M6 9.5V20h12V9.5M10 20v-5h4v5");
            T(Ik.Kalkan, "M12 3 5 6v5c0 4.5 3 8 7 10 4-2 7-5.5 7-10V6z");
            T(Ik.Dizustu, Kutu(5, 5, 14, 10, 1.5f) + "M3 19h18");
            T(Ik.Zil, "M6 16v-5a6 6 0 0 1 12 0v5l1.5 2h-15zM10 20.5a2 2 0 0 0 4 0");
            T(Ik.Daire, Daire(12, 12, 8)); T(Ik.Nokta, Daire(12, 12, 3));
            T(Ik.Mezuniyet, "M2 9l10-5 10 5-10 5zM6 11v5c3 2.5 9 2.5 12 0v-5M22 9v6");
            T(Ik.Bina, "M4 21V5a2 2 0 0 1 2-2h8a2 2 0 0 1 2 2v16M16 9h2a2 2 0 0 1 2 2v10M2 21h20M8 7h4M8 11h4M8 15h4");
            T(Ik.Kitap, "M4 19V5a2 2 0 0 1 2-2h13v14H6a2 2 0 0 0-2 2 2 2 0 0 0 2 2h13v-4");
            T(Ik.Yapboz, "M4 7h4a2 2 0 1 1 4 0h4v4a2 2 0 1 1 0 4v4H4v-4a2 2 0 1 0 0-4z");
            T(Ik.Muzik, "M9 18V5l11-2v13" + Daire(6, 18, 3) + Daire(17, 16, 3));
            T(Ik.Sohbet, "M4 5h16a1 1 0 0 1 1 1v10a1 1 0 0 1-1 1H9l-5 4V6a1 1 0 0 1 1-1z");
            T(Ik.Secenekler, "M4 7h9M17 7h3M4 17h3M11 17h9" + Daire(15, 7, 2) + Daire(9, 17, 2));
            T(Ik.Buyut, "M14 4h6v6M10 20H4v-6M20 4l-7 7M4 20l7-7");
            T(Ik.Ac, "M14 4h6v6M20 4l-9 9M18 14v4a2 2 0 0 1-2 2H6a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h4");
            T(Ik.Not, "M6 4h12a2 2 0 0 1 2 2v8l-6 6H6a2 2 0 0 1-2-2V6a2 2 0 0 1 2-2zM20 14h-4a2 2 0 0 0-2 2v4M8 9h8M8 13h4");
            T(Ik.Igne, "M9 3h6M10 3v6l-3 4v2h10v-2l-3-4V3M12 15v6");
            T(Ik.Yildiz, "M12 3l2.8 5.7 6.2.9-4.5 4.4 1 6.2L12 17.3l-5.5 2.9 1-6.2L3 9.6l6.2-.9z");
            T(Ik.Ogretmen, "M8 4h12v11h-7" + Daire(7, 10, 2.5f) + "M2.5 20a4.5 4.5 0 0 1 9 0M13 11l3-3");
            T(Ik.Oyun, Kutu(2, 7, 20, 11, 5) + "M7 10.5v4M5 12.5h4M15.5 11.5v.01M18 13.5v.01");
            T(Ik.Parilti, "M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8zM19 16l.7 1.8 1.8.7-1.8.7L19 21l-.7-1.8-1.8-.7 1.8-.7z");
            T(Ik.BulutYukle, "M7 18a4.5 4.5 0 0 1-.5-9A6 6 0 0 1 18 8.5a4 4 0 0 1 0 9.5M12 12v8M9 15l3-3 3 3");
            T(Ik.Paylas, "M4 13v6a1 1 0 0 0 1 1h14a1 1 0 0 0 1-1v-6M12 3v12M7 8l5-5 5 5");
        }

        /// <summary>İkon tanımlı mı (bilinmeyen değer çizilmez).</summary>
        public static bool Var(string ad) => !string.IsNullOrEmpty(ad) && veri.ContainsKey(ad);

        /// <summary>İkonu alanın ortasına çizer. boyutPx: ikon kutusunun kenarı (24 birimlik kutu bu boyuta ölçeklenir), ölçeklenmiş piksel.
        /// kalinlik: 24 birimlik kutuda çizgi kalınlığı (varsayılan 1.6).</summary>
        public static void Ciz(Graphics g, string ad, RectangleF alan, float boyutPx, Color renk, float kalinlik = 1.6f)
        {
            if (!Var(ad) || boyutPx <= 0) return;
            GraphicsPath yol; List<PointF> nk;
            lock (onbellek)
            {
                if (!onbellek.TryGetValue(ad, out yol))
                {
                    nk = new List<PointF>();
                    yol = Cozumle(veri[ad], nk);
                    onbellek[ad] = yol; noktalar[ad] = nk;
                }
                nk = noktalar[ad];
            }
            float k = boyutPx / 24f;
            // Piksele oturt: kutunun sol üstü tam piksele gelsin (ince çizgiler bulanıklaşmasın)
            float x0 = (float)Math.Round(alan.X + (alan.Width - boyutPx) / 2f), y0 = (float)Math.Round(alan.Y + (alan.Height - boyutPx) / 2f);
            var eskiS = g.SmoothingMode; var eskiP = g.PixelOffsetMode;
            g.SmoothingMode = SmoothingMode.AntiAlias; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            var durum = g.Save();
            g.TranslateTransform(x0, y0); g.ScaleTransform(k, k);
            using (var pen = new Pen(renk, Math.Max(kalinlik, 1.15f / k)) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
            {
                lock (yol) g.DrawPath(pen, yol);
                if (nk.Count > 0)
                    using (var b = new SolidBrush(renk))
                    {
                        float r = pen.Width * 0.62f;
                        foreach (var p in nk) g.FillEllipse(b, p.X - r, p.Y - r, r * 2, r * 2);
                    }
            }
            g.Restore(durum);
            g.SmoothingMode = eskiS; g.PixelOffsetMode = eskiP;
        }

        // ------------------------------------------------------------------ SVG yol verisi çözümleyici (M L H V C S Q T A Z, göreli/mutlak)
        static GraphicsPath Cozumle(string d, List<PointF> noktaList)
        {
            var yol = new GraphicsPath(FillMode.Winding);
            int i = 0; char komut = ' ';
            float cx = 0, cy = 0, sx = 0, sy = 0, kx = 0, ky = 0; // geçerli, alt yol başı, son kontrol noktası
            char onceki = ' ';
            var alt = new List<PointF>(); bool acik = false;
            Action bitir = () =>
            {
                if (alt.Count == 0) return;
                // Uzunluğu sıfıra yakın alt yol: nokta olarak doldurulur (GDI+ sıfır boy çizgiyi çizmez)
                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                foreach (var p in alt) { minX = Math.Min(minX, p.X); minY = Math.Min(minY, p.Y); maxX = Math.Max(maxX, p.X); maxY = Math.Max(maxY, p.Y); }
                if (maxX - minX < 0.1f && maxY - minY < 0.1f) noktaList.Add(new PointF((minX + maxX) / 2, (minY + maxY) / 2));
                alt.Clear();
            };
            Func<float> sayi = () =>
            {
                while (i < d.Length && (d[i] == ' ' || d[i] == ',' || d[i] == '\n' || d[i] == '\t')) i++;
                int bas = i;
                if (i < d.Length && (d[i] == '-' || d[i] == '+')) i++;
                bool nokta = false;
                while (i < d.Length && (char.IsDigit(d[i]) || (d[i] == '.' && !nokta))) { if (d[i] == '.') nokta = true; i++; }
                if (i < d.Length && (d[i] == 'e' || d[i] == 'E')) { i++; if (d[i] == '-' || d[i] == '+') i++; while (i < d.Length && char.IsDigit(d[i])) i++; }
                return float.Parse(d.Substring(bas, i - bas), CultureInfo.InvariantCulture);
            };
            Func<int> bayrak = () =>
            {
                while (i < d.Length && (d[i] == ' ' || d[i] == ',')) i++;
                return d[i++] == '1' ? 1 : 0;
            };
            Func<bool> sayiVar = () =>
            {
                int j = i; while (j < d.Length && (d[j] == ' ' || d[j] == ',')) j++;
                return j < d.Length && (char.IsDigit(d[j]) || d[j] == '-' || d[j] == '+' || d[j] == '.');
            };
            Action<float, float> cizgi = (x, y) =>
            {
                yol.AddLine(cx, cy, x, y); if (alt.Count == 0) alt.Add(new PointF(cx, cy)); alt.Add(new PointF(x, y)); cx = x; cy = y;
            };
            Action<float, float, float, float, float, float> egri = (x1, y1, x2, y2, x, y) =>
            {
                yol.AddBezier(cx, cy, x1, y1, x2, y2, x, y);
                if (alt.Count == 0) alt.Add(new PointF(cx, cy));
                alt.Add(new PointF(x1, y1)); alt.Add(new PointF(x2, y2)); alt.Add(new PointF(x, y));
                kx = x2; ky = y2; cx = x; cy = y;
            };
            while (i < d.Length)
            {
                char c = d[i];
                if (char.IsLetter(c) && c != 'e' && c != 'E') { komut = c; i++; }
                else if (c == ' ' || c == ',') { i++; continue; }
                else if (!sayiVar()) { i++; continue; }
                bool rel = char.IsLower(komut);
                float ox = rel ? cx : 0, oy = rel ? cy : 0;
                switch (char.ToUpper(komut))
                {
                    case 'M':
                        {
                            float x = sayi() + ox, y = sayi() + oy;
                            if (acik) { bitir(); }
                            yol.StartFigure(); acik = true;
                            cx = sx = x; cy = sy = y; alt.Add(new PointF(x, y));
                            komut = rel ? 'l' : 'L'; // ardışık sayılar çizgi
                            break;
                        }
                    case 'L': { float x = sayi() + ox, y = sayi() + oy; cizgi(x, y); break; }
                    case 'H': { float x = sayi() + ox; cizgi(x, cy); break; }
                    case 'V': { float y = sayi() + oy; cizgi(cx, y); break; }
                    case 'C': { float a = sayi() + ox, b = sayi() + oy, e = sayi() + ox, f = sayi() + oy, x = sayi() + ox, y = sayi() + oy; egri(a, b, e, f, x, y); break; }
                    case 'S':
                        {
                            float a = "CcSs".IndexOf(onceki) >= 0 ? 2 * cx - kx : cx, b = "CcSs".IndexOf(onceki) >= 0 ? 2 * cy - ky : cy;
                            float e = sayi() + ox, f = sayi() + oy, x = sayi() + ox, y = sayi() + oy; egri(a, b, e, f, x, y); break;
                        }
                    case 'Q':
                        {
                            float qx = sayi() + ox, qy = sayi() + oy, x = sayi() + ox, y = sayi() + oy;
                            egri(cx + 2f / 3 * (qx - cx), cy + 2f / 3 * (qy - cy), x + 2f / 3 * (qx - x), y + 2f / 3 * (qy - y), x, y); break;
                        }
                    case 'A':
                        {
                            float rx = sayi(), ry = sayi(), rot = sayi(); int buyuk = bayrak(), yon = bayrak();
                            float x = sayi() + ox, y = sayi() + oy;
                            Yay(cx, cy, rx, ry, rot, buyuk == 1, yon == 1, x, y, egri, cizgi);
                            cx = x; cy = y; break;
                        }
                    case 'Z':
                        yol.CloseFigure(); cx = sx; cy = sy; bitir(); acik = false; break;
                    default: i++; break;
                }
                onceki = komut;
            }
            bitir();
            return yol;
        }

        /// <summary>SVG eliptik yayı kübik Bezier parçalarına çevirir (uç nokta → merkez dönüşümü).</summary>
        static void Yay(float x1, float y1, float rx, float ry, float aciDer, bool buyuk, bool yon, float x2, float y2,
            Action<float, float, float, float, float, float> egri, Action<float, float> cizgi)
        {
            if (rx == 0 || ry == 0) { cizgi(x2, y2); return; }
            if (x1 == x2 && y1 == y2) return;
            double phi = aciDer * Math.PI / 180, cs = Math.Cos(phi), sn = Math.Sin(phi);
            double dx = (x1 - x2) / 2.0, dy = (y1 - y2) / 2.0;
            double x1p = cs * dx + sn * dy, y1p = -sn * dx + cs * dy;
            double rxa = Math.Abs(rx), rya = Math.Abs(ry);
            double lam = x1p * x1p / (rxa * rxa) + y1p * y1p / (rya * rya);
            if (lam > 1) { rxa *= Math.Sqrt(lam); rya *= Math.Sqrt(lam); }
            double ust = rxa * rxa * rya * rya - rxa * rxa * y1p * y1p - rya * rya * x1p * x1p;
            double alt_ = rxa * rxa * y1p * y1p + rya * rya * x1p * x1p;
            double kat = Math.Sqrt(Math.Max(0, ust / alt_)) * (buyuk == yon ? -1 : 1);
            double cxp = kat * rxa * y1p / rya, cyp = -kat * rya * x1p / rxa;
            double ccx = cs * cxp - sn * cyp + (x1 + x2) / 2.0, ccy = sn * cxp + cs * cyp + (y1 + y2) / 2.0;
            Func<double, double, double, double, double> aci = (ux, uy, vx, vy) =>
            {
                double a = Math.Atan2(ux * vy - uy * vx, ux * vx + uy * vy); return a;
            };
            double t1 = aci(1, 0, (x1p - cxp) / rxa, (y1p - cyp) / rya);
            double dt = aci((x1p - cxp) / rxa, (y1p - cyp) / rya, (-x1p - cxp) / rxa, (-y1p - cyp) / rya);
            if (!yon && dt > 0) dt -= 2 * Math.PI; else if (yon && dt < 0) dt += 2 * Math.PI;
            int n = (int)Math.Ceiling(Math.Abs(dt) / (Math.PI / 2) - 1e-6);
            if (n < 1) n = 1;
            double parca = dt / n, al = 4.0 / 3 * Math.Tan(parca / 4);
            for (int k = 0; k < n; k++)
            {
                double a1 = t1 + k * parca, a2 = a1 + parca;
                double c1 = Math.Cos(a1), s1 = Math.Sin(a1), c2 = Math.Cos(a2), s2 = Math.Sin(a2);
                // birim çemberde kontrol noktaları
                double p1x = c1 - al * s1, p1y = s1 + al * c1, p2x = c2 + al * s2, p2y = s2 - al * c2;
                Func<double, double, PointF> don = (ux, uy) =>
                {
                    double xx = ux * rxa, yy = uy * rya;
                    return new PointF((float)(cs * xx - sn * yy + ccx), (float)(sn * xx + cs * yy + ccy));
                };
                var q1 = don(p1x, p1y); var q2 = don(p2x, p2y); var q3 = k == n - 1 ? new PointF(x2, y2) : don(c2, s2);
                egri(q1.X, q1.Y, q2.X, q2.Y, q3.X, q3.Y);
            }
        }
    }
}
