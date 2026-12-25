using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Sem.Ajan;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Yonetici
{
    public class Pc
    {
        public string Ad = "", Ip = "", Mac = "";
        public string GorunenAd = "", Grup = Gruplar.Varsayilan, Simge = "";
        public bool Acik;
        public string Hata = "";
        public Mesaj SonDurum;
        public DateTime SonGorulme = DateTime.MinValue;
        public string SonIslem = "", SonSaglik = "";

        // Ekran önizlemesi
        public Image Onizleme;
        public DateTime OnizlemeZaman = DateTime.MinValue;
        public string OnizlemeHata = "";

        /// <summary>Kartta görünen ad: verilen ad varsa o, yoksa bilgisayarın adı.</summary>
        public string Baslik => GorunenAd != "" ? GorunenAd : Ad;
        public string Ikon => Simge != "" ? Simge : Ik.Masaustu;
    }

    /// <summary>Oda grupları. Adları yönetici belirler (gruplar.txt); renk koddan gelir, böylece her bilgisayarda aynı renk görünür.
    /// Son grup her zaman "Diğer" yerine geçen genel gruptur: gruba atanmamış bilgisayarlar orada durur ve silinemez.</summary>
    static class Gruplar
    {
        public const string Varsayilan = "diger";
        public const int EnFazla = 8;
        static (string Kod, string Ad, Color Renk)[] liste; static RenkTakimi takim;
        static readonly (string Kod, string Ad)[] ilk = { ("sinif", "Sınıflar"), ("terapi", "Terapi odaları"), ("ofis", "Ofis"), ("diger", "Diğer") };
        static Color[] EkRenkler => new[]
        {
            Renk.Pembe, Color.FromArgb(124, 92, 214), Color.FromArgb(0, 150, 136), Renk.MaviKoyu,
            Color.FromArgb(214, 96, 64), Renk.YesilKoyu, Color.FromArgb(176, 120, 40), Renk.PembeKoyu,
        };
        static string Dosya => Path.Combine(Depo.Klasor, "gruplar.txt");

        public static (string Kod, string Ad, Color Renk)[] Liste { get { if (liste == null) liste = Oku(); if (takim != Renk.Takim) { takim = Renk.Takim; liste = liste.Select(x => (x.Kod, x.Ad, KodRengi(x.Kod))).ToArray(); } return liste; } }

        public static Color KodRengi(string kod)
        {
            switch (kod)
            {
                case "sinif": return Renk.Mavi;
                case "terapi": return Renk.Yesil;
                case "ofis": return Renk.Turuncu;
                case "diger": return Renk.Yazi3;
            }
            int n;
            if (kod != null && kod.StartsWith("g") && int.TryParse(kod.Substring(1), out n) && n > 0) { var ek = EkRenkler; return ek[(n - 1) % ek.Length]; }
            return Renk.Mavi;
        }

        static (string Kod, string Ad, Color Renk)[] Oku()
        {
            var l = new List<(string, string)>();
            try
            {
                foreach (var satir in Depo.GuvenliOku(Dosya))
                    {
                        var a = satir.Split('\t');
                        if (a.Length >= 2 && a[0].Trim() != "" && a[1].Trim() != "" && !l.Any(x => x.Item1 == a[0].Trim())) l.Add((a[0].Trim(), a[1].Trim()));
                    }
            }
            catch { }
            if (l.Count == 0) l.AddRange(ilk);
            if (!l.Any(x => x.Item1 == Varsayilan)) l.Add((Varsayilan, "Diğer"));
            // Genel grup her zaman en sonda
            var genel = l.First(x => x.Item1 == Varsayilan); l.Remove(genel); l.Add(genel);
            return l.Select(x => (x.Item1, x.Item2, KodRengi(x.Item1))).ToArray();
        }

        public static void Kaydet(IEnumerable<(string Kod, string Ad)> yeni)
        {
            Depo.GuvenliYaz(Dosya, yeni.Select(x => x.Kod + "\t" + x.Ad.Replace("\t", " ").Replace("\n", " ").Trim()));
            liste = null;
        }

        /// <summary>
        /// Grubu sürükleyip başka bir grubun üstüne bırakınca: o grubun yerini alır (yukarı taşınıyorsa önüne, aşağıysa arkasına).
        /// "Diğer" grubu her zaman en sonda kalır. Değiştiyse true.
        /// </summary>
        public static bool Tasi(string kod, string hedef)
        {
            if (kod == hedef || kod == Varsayilan) return false;
            var l = Liste.Select(x => (x.Kod, x.Ad)).ToList();
            int i = l.FindIndex(x => x.Kod == kod), j = l.FindIndex(x => x.Kod == hedef);
            if (i < 0 || j < 0) return false;
            var g = l[i]; l.RemoveAt(i);
            l.Insert(Math.Min(j, l.Count(x => x.Kod != Varsayilan)), g);
            Kaydet(l);
            return true;
        }

        /// <summary>Önizleme için: dosyaya yazmadan grup listesini belirler.</summary>
        internal static void Gecici(params (string Kod, string Ad)[] l) => liste = l.Select(x => (x.Kod, x.Ad, KodRengi(x.Kod))).ToArray();

        /// <summary>Henüz kullanılmamış yeni bir grup kodu (g1, g2, …).</summary>
        public static string YeniKod(IEnumerable<string> mevcut)
        {
            for (int n = 1; ; n++) if (!mevcut.Contains("g" + n)) return "g" + n;
        }

        public static string Ikon(string kod) =>
            kod == "sinif" ? Ik.Mezuniyet : kod == "terapi" ? Ik.Kalp : kod == "ofis" ? Ik.Bina : kod == Varsayilan ? Ik.Daire : Ik.Etiket;

        public static int Sira(string kod) { int i = Array.FindIndex(Liste, g => g.Kod == kod); return i < 0 ? Liste.Length - 1 : i; }
        public static string Ad(string kod) => Liste[Sira(kod)].Ad;
        public static Color Renk_(string kod) => Liste[Sira(kod)].Renk;
    }

    /// <summary>Bilgisayar kartında seçilebilecek simgeler.</summary>
    static class Simgeler
    {
        public static readonly (string Ikon, string Ad)[] Liste =
        {
            (Ik.Masaustu, "Bilgisayar"), (Ik.Dizustu, "Dizüstü"), (Ik.Mezuniyet, "Sınıf"), (Ik.Ogretmen, "Öğretmen"),
            (Ik.Kalp, "Terapi"), (Ik.Yapboz, "Duyu"), (Ik.Kitap, "Kitap"), (Ik.Muzik, "Müzik"),
            (Ik.Firca, "Sanat"), (Ik.Oyun, "Oyun"), (Ik.Sohbet, "Dil ve konuşma"), (Ik.Bina, "Ofis"),
            (Ik.Kisi, "Kişi"), (Ik.Yildiz, "Yıldız"),
        };
    }

    /// <summary>Yönetim ekranının bu bilgisayardaki dosyaları (%LocalAppData%\Sem).</summary>
    static class Depo
    {
        internal static string OnizlemeKlasoru;
        public static string Klasor { get { if (OnizlemeKlasoru != null) return OnizlemeKlasoru; var k = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem"); Directory.CreateDirectory(k); return k; } }
        static string ListeDosya => Path.Combine(Klasor, "bilgisayarlar.txt");
        static string EskiDosya => Path.Combine(Klasor, "eski_anahtarlar.txt");

        // Satır biçimi: ad, ip, mac, görünen ad, grup, simge (sekmeyle ayrılmış)
        public static List<Pc> ListeOku()
        {
            var l = new List<Pc>();
            foreach (var s in GuvenliOku(ListeDosya))
            {
                var p = s.Split('\t');
                Func<int, string> a = i => p.Length > i ? p[i].Trim() : "";
                if (a(0) == "") continue;
                l.Add(new Pc { Ad = a(0), Ip = a(1), Mac = a(2), GorunenAd = a(3), Grup = a(4) == "" ? Gruplar.Varsayilan : a(4), Simge = a(5) });
            }
            return l;
        }

        static string Temiz(string s) => (s ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ").Trim();

        static string sonListe;

        /// <summary>Liste yalnız değiştiyse yazılır (önceden her 10 saniyede bir yazılıyordu).</summary>
        public static void ListeYaz(IEnumerable<Pc> l)
        {
            var satirlar = l.Select(p => string.Join("\t", new[] { p.Ad, p.Ip, p.Mac, p.GorunenAd, p.Grup, p.Simge }.Select(Temiz))).ToList();
            var metin = string.Join("\n", satirlar);
            if (metin == sonListe) return;
            GuvenliYaz(ListeDosya, satirlar);
            sonListe = metin;
        }

        /// <summary>Dosyayı yarım bırakmadan yazar: önce ".yeni" dosyasına yazılır, sonra tek adımda yerine konur; önceki sürüm ".yedek" olarak kalır.
        /// Panel yazarken kapanırsa (güncelleme, yeniden açılma) dosya boş ya da yarım kalmaz.</summary>
        public static void GuvenliYaz(string yol, IEnumerable<string> satirlar)
        {
            var yeni = yol + ".yeni";
            File.WriteAllLines(yeni, satirlar, Encoding.UTF8);
            if (File.Exists(yol) && new FileInfo(yol).Length > 0) File.Replace(yeni, yol, yol + ".yedek", true);
            else { if (File.Exists(yol)) File.Delete(yol); File.Move(yeni, yol); }
        }

        /// <summary>Dosya yoksa ya da boşsa (eski sürümlerde yarım kalmış olabilir) yedekten okur.</summary>
        public static string[] GuvenliOku(string yol)
        {
            foreach (var y in new[] { yol, yol + ".yedek" })
                try
                {
                    if (!File.Exists(y)) continue;
                    var l = File.ReadAllLines(y, Encoding.UTF8);
                    if (l.Any(x => x.Trim() != "")) return l;
                }
                catch { }
            return new string[0];
        }

        /// <summary>Şifre değiştirildiğinde o an kapalı olan bilgisayarlar açılınca yeni şifreye geçirilsin diye eski anahtarlar.</summary>
        /// Dosyada bu Windows kullanıcısına kilitli (DPAPI, "d:" önekli) durur; eski düz biçim de okunur ve ilk yazışta kilitlenir.
        public static List<byte[]> EskiAnahtarlar()
        {
            var l = new List<byte[]>();
            if (!File.Exists(EskiDosya)) return l;
            foreach (var x in File.ReadAllLines(EskiDosya).Select(y => y.Trim()).Where(y => y != ""))
            {
                try { l.Add(x.StartsWith("d:") ? AjanAyar.Dpapi(Convert.FromBase64String(x.Substring(2)), false) : Convert.FromBase64String(x)); }
                catch { }
            }
            return l;
        }

        public static void EskiAnahtarEkle(byte[] k)
        {
            var l = EskiAnahtarlar();
            if (!l.Any(x => Sifreleme.Esit(x, k))) l.Add(k);
            File.WriteAllLines(EskiDosya, l.Skip(Math.Max(0, l.Count - 5)).Select(x => "d:" + Convert.ToBase64String(AjanAyar.Dpapi(x, true))));
        }
    }

    /// <summary>Yönetim ekranı ayarları: hangi özellikler görünsün, kart mı liste mi.</summary>
    class YonetimAyar
    {
        public bool Onizleme = true, Dosya = true, Yazici = true, Program = true, Duvar = true, Duyurular = true, Sabah = true;
        public bool Liste = true;
        public bool MesajYanit = true, KlasikMenu = true, TusGosterge = true; // gelen mesaja yanıt; Windows 11 klasik sağ tık menüsü

        // Açılış ve kapanış (tek ekran): tanımlandıysa bilgisayarlara sürekli bu ayarlar uygulanır (kapalı olanlara açılınca).
        public bool AcKapTanimli;
        public string[] Kapanma = { "", "", "18:00", "18:00", "18:00", "18:00", "17:00" }; // DayOfWeek sırası; "" = merkez kapalı
        public int UyariDk = 5, ErteleDk = 15, ErteleHak = 2;
        public bool AcilistaAc = true;      // ana bilgisayar açılınca diğerlerini aç
        public string SabahSaat = "";       // ayrıca belirli saatte (ana bilgisayar açıksa)
        public HashSet<string> Acilmayan = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public HashSet<string> Kapanmayan = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public string[] Acilis = { "", "", "", "", "", "", "" };   // gün gün sabah açılma saati; "" = o gün saatle açılmaz
        // Bilgisayara özel saat (bütün açık günlerde geçerli); yoksa programdaki saat
        public Dictionary<string, string> AcilisOzel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, string> KapanisOzel = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        public bool YoneticiAyarli;
        // Bütün bilgisayarlara uygulanan anahtarlar: "" = panelden hiç ayarlanmadı (dokunulmaz), "1"/"0" = kapalı olanlara da açılınca uygulanır
        public string Paylasim = "", Telefon = "", OtoGuncelle = "";
        // Rapor arşivi (1.9.0): hangi bilgisayarda çalıştığı, süre bildiriminin son günü,
        // "Sem Raporlar" penceresine erişim: bilgisayar adı → "gor" (görüntüle) / "yonet" (onay, düzeltme, kaldırma)
        public string RaporPc = "", RaporBildirim = "", RaporYedek = ""; // RaporYedek: ikinci kopyanın tutulduğu bilgisayar
        public Dictionary<string, string> RaporErisim = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        // Toplantı/etkinlik modu: bitiş ("o" biçimi); boşsa kapalı. Açılan bilgisayarlara da uygulanır.
        public string ToplantiBitis = "";
        // Kapalı bilgisayarlara duyuru: açılınca bu kadar saat içinde gönderilir
        public int DuyuruGecerlilikSaat = 24;
        // "Yeni bilgisayarı hazırla" ekranında son seçilen programlar (winget kimlikleri, virgüllü)
        public string HazirlaProgramlar = "", IsBildirim = "";
        // Sabah durum kartı (Müdür panelinde, her açık gün bir kez)
        public bool SabahKart = true; public string SabahKartSaat = "09:15", SabahKartGun = "";
        // Akşam bakımı: haftanın günü (DayOfWeek) ve saat; varsayılan kapalı
        public bool BakimAcik; public int BakimGun = 5; public string BakimSaat = "18:00", BakimSon = "";
        public bool BakimWu = true, BakimKapat = true;
        // Gece yedeği: Sem Dosyalar (ve istenirse ek klasör) her gün bu saatte Müdür bilgisayarına
        public bool YedekAcik; public string YedekYol = @"D:\Sem Yedek", YedekEk = "", YedekSaat = "17:30", YedekSon = "";
        public int YedekGun = 30, YedekSinirMb = 200;
        /// <summary>Rapor bilgisayarına gönderilen izin listesi: "AD=seviye;…" (sıralı, karşılaştırılabilir)</summary>
        public string RaporIzinMetni() => string.Join(";", RaporErisim.Where(x => x.Value == "gor" || x.Value == "yonet").OrderBy(x => x.Key, StringComparer.OrdinalIgnoreCase).Select(x => x.Key + "=" + x.Value));
        // Alt+Q (öndeki programı kapat): bilgisayar bilgisayar. Hiç ayarlanmadıysa yalnız Müdür bilgisayarında açık.
        public bool AltQTanimli;
        public HashSet<string> AltQ = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public bool AltQAcik(Pc p) => AltQTanimli ? AltQ.Contains(p.Ad) : p.SonDurum?["yonetici"] == "1" || p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);          // Müdür bilgisayarının kapanışı bu ekrandan ayarlandı mı (yoksa dokunulmaz)

        /// <summary>Bu bilgisayarın o günkü kapanma saati: merkez kapalıysa ya da "Hiç" ise boş.</summary>
        public string KapanisSaati(string pc, int gun) =>
            Kapanma[gun] == "" || Kapanmayan.Contains(pc) ? "" : KapanisOzel.TryGetValue(pc, out var o) ? o : Kapanma[gun];

        static Dictionary<string, string> SozlukOku(string v)
        {
            var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in v.Split(';')) { var p = x.Split('|'); if (p.Length == 2 && p[0] != "" && p[1] != "") d[p[0]] = p[1]; }
            return d;
        }
        static string SozlukYaz(Dictionary<string, string> d) => string.Join(";", d.Select(x => x.Key + "|" + x.Value));

        /// <summary>Merkezin açık olduğu günler (DayOfWeek): kapanma saati olan günler.</summary>
        public string AcikGunler => string.Join(",", Enumerable.Range(0, 7).Where(g => Kapanma[g] != ""));

        static string Dosya_ => Path.Combine(Depo.Klasor, "ayarlar.txt");

        public static YonetimAyar Oku()
        {
            var a = new YonetimAyar();
            try
            {
                var d = Depo.GuvenliOku(Dosya_).Select(x => { int i = x.IndexOf('='); return i < 0 ? null : new[] { x.Substring(0, i).Trim(), x.Substring(i + 1).Trim() }; })
                    .Where(x => x != null).GroupBy(x => x[0]).ToDictionary(x => x.Key, x => x.Last()[1]);
                Func<string, bool, bool> b = (k, vars) => d.TryGetValue(k, out var v) ? v == "1" : vars;
                a.Onizleme = b("onizleme", true); a.Dosya = b("dosya", true); a.Yazici = b("yazici", true); a.Program = b("program", true);
                a.Duvar = b("duvar", true); a.Duyurular = b("duyurular", true); a.Sabah = b("sabah", true); a.Liste = b("liste_b", true); // Tasarım B: liste + denetçi varsayılan (eski "liste" anahtarı yok sayılır)
                a.MesajYanit = b("mesaj_yanit", true); a.KlasikMenu = b("klasik_menu", true); a.TusGosterge = b("tus_gosterge", true);
                a.AcKapTanimli = b("ackap", false); a.AcilistaAc = b("acilista_ac", true);
                for (int g = 0; g < 7; g++) if (d.TryGetValue("kapanma_" + AjanAyar.GunKod[g], out var k)) a.Kapanma[g] = k;
                int n;
                if (d.TryGetValue("uyari_dk", out var u) && int.TryParse(u, out n)) a.UyariDk = n;
                if (d.TryGetValue("ertele_dk", out u) && int.TryParse(u, out n)) a.ErteleDk = n;
                if (d.TryGetValue("ertele_hak", out u) && int.TryParse(u, out n)) a.ErteleHak = n;
                if (d.TryGetValue("sabah_saat", out u)) a.SabahSaat = u;
                if (d.TryGetValue("acilmayan", out u)) foreach (var x in u.Split(';').Where(x => x != "")) a.Acilmayan.Add(x);
                if (d.TryGetValue("kapanmayan", out u)) foreach (var x in u.Split(';').Where(x => x != "")) a.Kapanmayan.Add(x);
                bool gunlukVar = false;
                for (int g = 0; g < 7; g++) if (d.TryGetValue("acilis_" + AjanAyar.GunKod[g], out var k)) { a.Acilis[g] = k; gunlukVar = true; }
                // Eski tek saatli ayar: açık günlerin hepsine dağıtılır
                if (!gunlukVar && a.SabahSaat != "") for (int g = 0; g < 7; g++) if (a.Kapanma[g] != "") a.Acilis[g] = a.SabahSaat;
                if (d.TryGetValue("acilis_ozel", out u)) a.AcilisOzel = SozlukOku(u);
                if (d.TryGetValue("kapanis_ozel", out u)) a.KapanisOzel = SozlukOku(u);
                a.YoneticiAyarli = b("yonetici_ayarli", false);
                a.AltQTanimli = b("alt_q_tanimli", false);
                if (d.TryGetValue("alt_q", out u)) foreach (var x in u.Split(';').Where(x => x != "")) a.AltQ.Add(x);
                if (d.TryGetValue("paylasim_hedef", out u)) a.Paylasim = u;
                if (d.TryGetValue("telefon_hedef", out u)) a.Telefon = u;
                if (d.TryGetValue("oto_guncelle_hedef", out u)) a.OtoGuncelle = u;
                if (d.TryGetValue("rapor_pc", out u)) a.RaporPc = u;
                if (d.TryGetValue("rapor_bildirim", out u)) a.RaporBildirim = u;
                if (d.TryGetValue("rapor_yedek", out u)) a.RaporYedek = u;
                if (d.TryGetValue("hazirla_programlar", out u)) a.HazirlaProgramlar = u;
                if (d.TryGetValue("is_bildirim", out u)) a.IsBildirim = u;
                if (d.TryGetValue("toplanti_bitis", out u)) a.ToplantiBitis = u;
                if (d.TryGetValue("duyuru_gecerlilik", out u) && int.TryParse(u, out n) && n >= 1 && n <= 24 * 14) a.DuyuruGecerlilikSaat = n;
                a.SabahKart = b("sabah_kart", true);
                if (d.TryGetValue("sabah_kart_saat", out u) && u != "") a.SabahKartSaat = u;
                if (d.TryGetValue("sabah_kart_gun", out u)) a.SabahKartGun = u;
                a.BakimAcik = b("bakim", false); a.BakimWu = b("bakim_wu", true); a.BakimKapat = b("bakim_kapat", true);
                if (d.TryGetValue("bakim_gun", out u) && int.TryParse(u, out n) && n >= 0 && n <= 6) a.BakimGun = n;
                if (d.TryGetValue("bakim_saat", out u) && u != "") a.BakimSaat = u;
                if (d.TryGetValue("bakim_son", out u)) a.BakimSon = u;
                a.YedekAcik = b("yedek", false);
                if (d.TryGetValue("yedek_yol", out u) && u != "") a.YedekYol = u;
                if (d.TryGetValue("yedek_ek", out u)) a.YedekEk = u;
                if (d.TryGetValue("yedek_saat", out u) && u != "") a.YedekSaat = u;
                if (d.TryGetValue("yedek_son", out u)) a.YedekSon = u;
                if (d.TryGetValue("yedek_gun", out u) && int.TryParse(u, out n) && n >= 1 && n <= 365) a.YedekGun = n;
                if (d.TryGetValue("yedek_sinir_mb", out u) && int.TryParse(u, out n) && n >= 1) a.YedekSinirMb = n;
                if (d.TryGetValue("rapor_erisim", out u)) foreach (var x in u.Split(';')) { var q = x.Split('|'); if (q.Length == 2 && q[0] != "") a.RaporErisim[q[0]] = q[1]; }
            }
            catch { }
            return a;
        }

        public void Yaz()
        {
            Func<bool, string> b = x => x ? "1" : "0";
            try
            {
                var l = new List<string> {
                    "onizleme=" + b(Onizleme), "dosya=" + b(Dosya), "yazici=" + b(Yazici), "program=" + b(Program),
                    "duvar=" + b(Duvar), "duyurular=" + b(Duyurular), "sabah=" + b(Sabah), "liste_b=" + b(Liste), "mesaj_yanit=" + b(MesajYanit), "klasik_menu=" + b(KlasikMenu), "tus_gosterge=" + b(TusGosterge),
                    "ackap=" + b(AcKapTanimli), "acilista_ac=" + b(AcilistaAc), "sabah_saat=" + SabahSaat,
                    "uyari_dk=" + UyariDk, "ertele_dk=" + ErteleDk, "ertele_hak=" + ErteleHak,
                    "acilmayan=" + string.Join(";", Acilmayan), "kapanmayan=" + string.Join(";", Kapanmayan) };
                for (int g = 0; g < 7; g++) l.Add("kapanma_" + AjanAyar.GunKod[g] + "=" + Kapanma[g]);
                for (int g = 0; g < 7; g++) l.Add("acilis_" + AjanAyar.GunKod[g] + "=" + Acilis[g]);
                l.Add("acilis_ozel=" + SozlukYaz(AcilisOzel)); l.Add("kapanis_ozel=" + SozlukYaz(KapanisOzel)); l.Add("yonetici_ayarli=" + b(YoneticiAyarli)); l.Add("alt_q_tanimli=" + b(AltQTanimli)); l.Add("alt_q=" + string.Join(";", AltQ));
                l.Add("paylasim_hedef=" + Paylasim); l.Add("telefon_hedef=" + Telefon); l.Add("oto_guncelle_hedef=" + OtoGuncelle);
                l.Add("hazirla_programlar=" + HazirlaProgramlar); l.Add("is_bildirim=" + IsBildirim);
                l.Add("toplanti_bitis=" + ToplantiBitis); l.Add("duyuru_gecerlilik=" + DuyuruGecerlilikSaat);
                l.Add("sabah_kart=" + b(SabahKart)); l.Add("sabah_kart_saat=" + SabahKartSaat); l.Add("sabah_kart_gun=" + SabahKartGun);
                l.Add("bakim=" + b(BakimAcik)); l.Add("bakim_wu=" + b(BakimWu)); l.Add("bakim_kapat=" + b(BakimKapat)); l.Add("bakim_gun=" + BakimGun); l.Add("bakim_saat=" + BakimSaat); l.Add("bakim_son=" + BakimSon);
                l.Add("yedek=" + b(YedekAcik)); l.Add("yedek_yol=" + YedekYol); l.Add("yedek_ek=" + YedekEk); l.Add("yedek_saat=" + YedekSaat); l.Add("yedek_son=" + YedekSon); l.Add("yedek_gun=" + YedekGun); l.Add("yedek_sinir_mb=" + YedekSinirMb);
                l.Add("rapor_pc=" + RaporPc); l.Add("rapor_bildirim=" + RaporBildirim); l.Add("rapor_yedek=" + RaporYedek); l.Add("rapor_erisim=" + string.Join(";", RaporErisim.Select(x => x.Key + "|" + x.Value)));
                Depo.GuvenliYaz(Dosya_, l);
            }
            catch { }
        }
    }

    /// <summary>Gönderilen bir duyuru ve kimlerin "Tamam"a bastığı.</summary>
    class DuyuruKaydi
    {
        public string Id = Guid.NewGuid().ToString("N").Substring(0, 12), Baslik = "", Metin = "";
        public DateTime Zaman = DateTime.Now;
        public List<string> Ulasan = new List<string>();
        public List<string> Hedef = new List<string>(); // gönderilmek istenen bütün bilgisayarlar (o an kapalı olanlar dahil)
        public Dictionary<string, DateTime> Okuyan = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
    }

    static class DuyuruGecmisi
    {
        static string Dosya => Path.Combine(Depo.Klasor, "duyurular.txt");
        static readonly object kilit = new object();
        static List<DuyuruKaydi> liste;

        public static List<DuyuruKaydi> Liste { get { lock (kilit) { Yukle(); return liste.ToList(); } } }

        static void Yukle()
        {
            if (liste != null) return;
            liste = new List<DuyuruKaydi>();
            try
            {
                foreach (var s in Depo.GuvenliOku(Dosya))
                {
                    var p = s.Split('\t').Select(Uri.UnescapeDataString).ToArray();
                    if (p.Length < 6) continue;
                    var k = new DuyuruKaydi { Id = p[0], Baslik = p[2], Metin = p[3] };
                    DateTime z; if (DateTime.TryParse(p[1], out z)) k.Zaman = z;
                    k.Ulasan = p[4].Split(',').Where(x => x != "").ToList();
                    foreach (var o in p[5].Split(';').Select(x => x.Split('=')).Where(x => x.Length == 2))
                        if (DateTime.TryParse(o[1], out z)) k.Okuyan[o[0]] = z;
                    if (p.Length >= 7) k.Hedef = p[6].Split(',').Where(x => x != "").ToList();
                    liste.Add(k);
                }
            }
            catch { }
        }

        static void Kaydet()
        {
            try
            {
                Depo.GuvenliYaz(Dosya, liste.Select(k => string.Join("\t", new[] {
                    k.Id, k.Zaman.ToString("s"), k.Baslik, k.Metin, string.Join(",", k.Ulasan),
                    string.Join(";", k.Okuyan.Select(o => o.Key + "=" + o.Value.ToString("s"))), string.Join(",", k.Hedef) }.Select(Uri.EscapeDataString))));
            }
            catch { }
        }

        public static void Ekle(DuyuruKaydi k) { lock (kilit) { Yukle(); liste.Insert(0, k); if (liste.Count > 200) liste.RemoveRange(200, liste.Count - 200); Kaydet(); } }

        public static void Ulasti(string id, string pc) { lock (kilit) { Yukle(); var k = liste.FirstOrDefault(x => x.Id == id); if (k != null && !k.Ulasan.Contains(pc, StringComparer.OrdinalIgnoreCase)) { k.Ulasan.Add(pc); Kaydet(); } } }

        /// <summary>Bilgisayarın bildirdiği okunan duyuruları ("id|zaman;...") işler; yeni bir şey varsa true.</summary>
        public static bool OkunanlariIsle(string pc, string okunan)
        {
            if (string.IsNullOrEmpty(okunan)) return false;
            bool degisti = false;
            lock (kilit)
            {
                Yukle();
                foreach (var o in okunan.Split(';').Select(x => x.Split('|')).Where(x => x.Length == 2))
                {
                    var k = liste.FirstOrDefault(x => x.Id == o[0]);
                    DateTime z;
                    if (k == null || k.Okuyan.ContainsKey(pc) || !DateTime.TryParse(o[1], out z)) continue;
                    k.Okuyan[pc] = z; degisti = true;
                }
                if (degisti) Kaydet();
            }
            return degisti;
        }

        public static void Temizle() { lock (kilit) { liste = new List<DuyuruKaydi>(); Kaydet(); } }
    }

    static class Baglanti
    {
        public static byte[] Anahtar;

        /// <summary>Komut gönderir. Bilgisayar eski bir şifrede kaldıysa (şifre değişirken kapalıydı) önce şifresini günceller.</summary>
        /// <summary>Yalnız önizleme (Onizleme.Sahte.cs) atar: ağa çıkmadan sahte cevap.</summary>
        internal static Func<string, Mesaj, Mesaj> OnizlemeCevap;

        public static Mesaj Gonder(string ip, Mesaj m, int zamanAsimiMs = 5000)
        {
            if (OnizlemeCevap != null) return OnizlemeCevap(ip, m);
            try { return Ag.Gonder(ip, Anahtar, m, zamanAsimiMs); }
            catch (CryptographicException)
            {
                foreach (var eski in Depo.EskiAnahtarlar())
                {
                    try
                    {
                        var s = new Mesaj("SIFRE") { Veri = Anahtar };
                        if (Ag.Gonder(ip, eski, s, zamanAsimiMs).Tamam) return Ag.Gonder(ip, Anahtar, m, zamanAsimiMs);
                    }
                    catch (CryptographicException) { }
                }
                throw new Exception("Şifre uyuşmuyor (bu bilgisayar farklı bir şifreyle kurulmuş)");
            }
        }

        /// <summary>Ağa "kim var?" diye sorar, cevap veren Sem bilgisayarlarını döndürür (IP → ad).</summary>
        public static Dictionary<string, string> Kesfet(int beklemeMs = 1200) => Kesif.Sor(beklemeMs).ToDictionary(k => k.Ip, k => k.Ad);

        /// <summary>Kapalı bilgisayarı ağdan açmayı dener (BIOS'ta Wake-on-LAN açık olmalı).</summary>
        public static void Uyandir(string mac) => Uyandirma.Gonder(mac);
    }
}
