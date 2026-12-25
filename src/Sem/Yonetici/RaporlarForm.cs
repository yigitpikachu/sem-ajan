// Rapor arşivi (ÇÖZGER / RAM): veri, bağlantı (panel ya da Raporlar penceresi), ortak görünüm (arama + tablo),
// panel sayfası, "Sem Raporlar" penceresi, kurulum sihirbazı, kontrol / düzeltme penceresi.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;
using Timer = System.Windows.Forms.Timer;

namespace Sem.Yonetici
{
    // ================================================================== Veri (rapor bilgisayarından gelen durum)
    class RKayit
    {
        public string Id, Durum, Tur, Alt, Ad, Tc, No, Tarih, Bitis, Dosya, Eklendi, Gonderen, Neden, Metin, Isaret = "", Egitim = "", VeliNeden = "";
        /// <summary>Eksik rapor satırında eksik olan: "ikisi" / "RAM" / "ÇÖZGER".</summary>
        public string Eksik = "";
        /// <summary>Eksik satırında: arşivde listeyle eşleşmemiş, adı ya da TC'si buna çok benzeyen rapor (TC yanlış okunmuş olabilir).</summary>
        public RKayit Benzer;
        public bool Surekli;
        public string TurTam => Tur + (Alt != "" ? " (" + Alt + ")" : "");
        /// <summary>Yenilenmesi gereken gün: bitiş; RAM'de bitiş yoksa rapor tarihinden bir yıl sonra (her yıl yeni rapor no ile yenilenir).</summary>
        public DateTime? SonGun => Rapor.RaporArsivi.SonGun(Tur, Tarih, Bitis, Surekli);
        /// <summary>Süresiz değil ama bitişi ne yazıyor ne hesaplanabiliyor.</summary>
        public bool SureBilinmiyor => !Surekli && SonGun == null && (Durum == "guncel" || Durum == "eski");
        /// <summary>Kalan gün; süresiz ya da bilinmiyorsa int.MaxValue.</summary>
        public int GunKaldi => SonGun is DateTime b ? (int)(b.Date - DateTime.Today).TotalDays : int.MaxValue;
        /// <summary>Süresi dolunca Eskiler'e alınmış ama yenisi gelmemiş rapor: "Süresi yaklaşan" listesinde de görünür (Isaretle doldurur).</summary>
        public bool YenisiGelmedi;
        public const int EnCokGecen = 90;
        /// <summary>Öğrencinin aynı türdeki en son raporu son 90 günde dolduysa ve yerine geçerli rapor yoksa işaretler.</summary>
        public static void Isaretle(IEnumerable<RKayit> hepsi)
        {
            foreach (var g in hepsi.Where(k => k.Durum == "guncel" || k.Durum == "eski").GroupBy(k => k.VeliAnahtari + "|" + k.Tur))
            {
                foreach (var k in g) k.YenisiGelmedi = false;
                if (g.Any(k => k.Durum == "guncel")) continue;
                var son = g.Where(k => k.SonGun != null).OrderByDescending(k => k.SonGun).FirstOrDefault();
                if (son != null && !g.Any(k => k.Surekli) && son.GunKaldi < 0 && son.GunKaldi >= -EnCokGecen) son.YenisiGelmedi = true;
            }
        }
        /// <summary>Öğrenci listesindeki, raporu olmayan öğrenci satırı (arşiv kaydı değil).</summary>
        public bool ListeSatiri => Durum == "liste";
        public string VeliAnahtari => Rapor.RaporArsivi.VeliAnahtar(Tc, Ad);
    }

    /// <summary>Atlanan dosya (rapor değil / okunamadı / çok büyük).</summary>
    class RAtlanan { public string Id, Neden, Gonderen, Dosya, Tarih, Metin = ""; public bool YokSay, Foto, Var; }

    class RDurum
    {
        public bool Acik, Bagli, GirisVar, GecmisBitti;
        public string YedekAd = "", SonYedek = "", YedekHata = "";
        public string Yedekten = "", Grup = "", Hesap = "", Klasor = "", Makine = "", Paylasim = "", PaylasimDurum = "", Asama = "", Hata = "", SonKontrol = "", GirisAdimi = "", Yetki = "";
        public int Ilerleme, Toplam, Atlanan;
        public List<RKayit> Kayitlar = new List<RKayit>();
        public List<string[]> Olaylar = new List<string[]>(); // zaman | tür | metin
        public List<RAtlanan> Atlananlar = new List<RAtlanan>();
        public List<(string tc, string ad, string no, string egitim)> Ogrenciler = new List<(string, string, string, string)>();
        public List<(string id, string sorun)> DenetimSorun = new List<(string, string)>();
        public int ListeSayisi, Tekrar, Sahiplik;
        public string ListeZaman = "", SonDenetim = "";
        public string Imza = "";
        public bool Yonetir => Yetki == "tam" || Yetki == "yonet";
    }

    /// <summary>Rapor bilgisayarıyla konuşma yolu: panelde doğrudan, Raporlar penceresinde bu bilgisayarın Sem hizmeti üzerinden.</summary>
    interface IRaporKanal
    {
        Mesaj Gonder(Mesaj m, int zaman);
        string Ad { get; }
    }

    class PanelKanali : IRaporKanal
    {
        public readonly Pc Host;
        public PanelKanali(Pc host) { Host = host; }
        public string Ad => Host.Baslik;
        public Mesaj Gonder(Mesaj m, int zaman) => Baglanti.Gonder(Host.Ip, m, zaman);
    }

    /// <summary>Rapor bilgisayarı kapalıyken panel: yedek bilgisayarındaki kopyayı salt okunur gösterir.</summary>
    class YedekKanali : IRaporKanal
    {
        readonly Pc yedek;
        public YedekKanali(Pc yedek) { this.yedek = yedek; }
        public string Ad => yedek.Baslik;
        public Mesaj Gonder(Mesaj m, int zaman)
        {
            m["yedekten"] = "1";
            var c = Baglanti.Gonder(yedek.Ip, m, zaman);
            if (c.Tamam && c["yedekten"] != "1") return Mesaj.Hata(Ad + " bilgisayarındaki Sem güncellenmeli.");
            return c;
        }
    }

    /// <summary>Raporlar penceresi: istek yerel Sem hizmetine (SemAjanPaylas kanalı) gider, hizmet bu bilgisayarın adıyla iletir.</summary>
    class PencereKanali : IRaporKanal
    {
        public string Ad => "rapor bilgisayarı";
        public Mesaj Gonder(Mesaj m, int zaman)
        {
            Yalitim.Denetle("hizmet kanalı");
            using (var p = new NamedPipeClientStream(".", Sabitler.PaylasPipe, PipeDirection.InOut))
            {
                try { p.Connect(3000); } catch { throw new Exception("Sem Ajan hizmetine ulaşılamadı. Bilgisayarı yeniden başlatmayı deneyin."); }
                if (!Ajan.Yerel.BoruSunucusuHizmetMi(p)) throw new Exception("Sem Ajan hizmetine ulaşılamadı (kanal hizmete ait değil).");
                var yaz = new StreamWriter(p, new UTF8Encoding(false)) { AutoFlush = true };
                var oku = new StreamReader(p, new UTF8Encoding(false));
                var id = Guid.NewGuid().ToString("N");
                yaz.WriteLine(Ajan.EkranHatti.Paketle(new[] { "RAPOR", id, Convert.ToBase64String(m.Paketle()), zaman.ToString() }));
                var son = DateTime.Now.AddMilliseconds(zaman + 20000);
                var oku1 = Task.Run(() =>
                {
                    string s;
                    while ((s = oku.ReadLine()) != null)
                    {
                        var a = Ajan.EkranHatti.Coz(s);
                        if (a.Length >= 3 && a[0] == "RAPOR_CEVAP" && a[1] == id) return Mesaj.Coz(Convert.FromBase64String(a[2]));
                    }
                    return null;
                });
                if (!oku1.Wait(TimeSpan.FromMilliseconds(zaman + 20000)) || oku1.Result == null) throw new TimeoutException("Rapor bilgisayarı cevap vermedi.");
                return oku1.Result;
            }
        }
    }

    /// <summary>Rapor bilgisayarı ya da bu bilgisayarın hizmeti isteği geri çevirdi. Baglanti: yalnız ulaşılamadı (izin sorunu değil).</summary>
    class RaporRet : Exception
    {
        public RaporRet(string mesaj) : base(mesaj) { }
        public bool Baglanti => new[] { "ağda görünmüyor", "cevap vermedi", "ulaşılamadı", "Çok fazla istek" }.Any(Message.Contains);
    }

    static class RaporIstemci
    {
        /// <summary>
        /// Eksik görünen öğrenciye en çok benzeyen (listeyle eşleşmemiş) rapor: TC'de en çok 2 rakam farkı (OCR) ya da
        /// adda en çok 2 harf farkı / aynı adlar başka sırada. Emin olunamıyorsa (iki aday) null.
        /// </summary>
        public static RKayit BenzerRapor(string tc, string ad, IEnumerable<RKayit> adaylar)
        {
            var anahtar = ad != "" ? Rapor.RaporOkuyucu.AdAnahtar(ad) : "";
            var sirali = string.Join(" ", anahtar.Split(' ').OrderBy(x => x, StringComparer.Ordinal));
            var puanli = new List<(RKayit k, int puan)>();
            foreach (var k in adaylar)
            {
                int puan = int.MaxValue;
                var ktc = k.Tc ?? "";
                if (tc.Length == 11 && ktc.Length == 11 && ktc.All(char.IsDigit))
                {
                    int fark = 0; for (int i = 0; i < 11; i++) if (tc[i] != ktc[i]) fark++;
                    // TC'de 1-2 rakam farkı ancak ad da yakınsa (başka öğrencinin TC'si de rastlantıyla yakın olabilir)
                    if (fark <= 2 && (anahtar == "" || k.Ad == "" || Mesafe(anahtar, Rapor.RaporOkuyucu.AdAnahtar(k.Ad)) <= 4)) puan = fark;
                }
                if (anahtar.Length >= 6 && k.Ad != "")
                {
                    var ka = Rapor.RaporOkuyucu.AdAnahtar(k.Ad);
                    if (string.Join(" ", ka.Split(' ').OrderBy(x => x, StringComparer.Ordinal)) == sirali) puan = Math.Min(puan, 0);
                    else { int m = Mesafe(anahtar, ka); if (m <= 2) puan = Math.Min(puan, m + 1); }
                }
                if (puan != int.MaxValue) puanli.Add((k, puan));
            }
            if (puanli.Count == 0) return null;
            var en = puanli.Min(x => x.puan);
            var enIyi = puanli.Where(x => x.puan == en).Select(x => x.k).ToList();
            return enIyi.Count == 1 ? enIyi[0] : null;
        }

        static int Mesafe(string a, string b)
        {
            if (Math.Abs(a.Length - b.Length) > 4) return 99;
            var o = new int[b.Length + 1]; var y = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) o[j] = j;
            for (int i = 1; i <= a.Length; i++)
            {
                y[0] = i;
                for (int j = 1; j <= b.Length; j++) y[j] = Math.Min(Math.Min(y[j - 1] + 1, o[j] + 1), o[j - 1] + (a[i - 1] == b[j - 1] ? 0 : 1));
                var t = o; o = y; y = t;
            }
            return o[b.Length];
        }

        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>Rapor arşivini çalıştıran bilgisayar (DURUM'da rapor=1;...).</summary>
        /// <param name="secili">Panelde seçili rapor bilgisayarı: varsa yalnız o (eski bir kopya açık olsa bile ona bağlanılmaz).</param>
        public static Pc Bul(IEnumerable<Pc> pcler, string secili = "")
        {
            var l = pcler.Where(p => p.Acik && p.SonDurum != null && p.SonDurum["rapor"].StartsWith("1;")).ToList();
            if (!string.IsNullOrEmpty(secili)) return l.FirstOrDefault(p => string.Equals(p.Ad, secili, StringComparison.OrdinalIgnoreCase));
            return l.OrderBy(p => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? 0 : 1).FirstOrDefault();
        }

        /// <summary>Bilgisayarın diskindeki arşiv (DURUM "rapor_arsiv"): rapor sayısı, son eklenme, çalışıyor mu.</summary>
        public static (int n, string son, bool calisiyor) ArsivBilgisi(Pc p)
        {
            if (p?.SonDurum == null || !p.SonDurum.Alan.ContainsKey("rapor_arsiv")) return (0, "", false);
            var x = p.SonDurum["rapor_arsiv"].Split('|'); int n;
            return x.Length >= 3 && int.TryParse(x[0], out n) ? (n, x[1], x[2] == "1") : (0, "", false);
        }

        /// <summary>Açık bilgisayarlarda duran, çalışmayan (durdurulmuş) arşivler; en çok raporu olan önce.</summary>
        public static List<(Pc pc, int n, string son)> DurmusArsivler(IEnumerable<Pc> pcler, Pc haric) =>
            pcler.Where(p => p.Acik && (haric == null || !string.Equals(p.Ad, haric.Ad, StringComparison.OrdinalIgnoreCase)))
                 .Select(p => (p, b: ArsivBilgisi(p))).Where(x => x.b.n > 0 && !x.b.calisiyor)
                 .OrderByDescending(x => x.b.n).Select(x => (x.p, x.b.n, x.b.son)).ToList();

        /// <summary>Açık ve Sem'i güncel yedek bilgisayarı (rapor bilgisayarı kapalıyken yedekten kurmak için).</summary>
        public static Pc YedekPc(IEnumerable<Pc> pcler, YonetimAyar a) =>
            a.RaporYedek == "" ? null : pcler.FirstOrDefault(p => string.Equals(p.Ad, a.RaporYedek, StringComparison.OrdinalIgnoreCase) && p.Acik && p.SonDurum != null && p.SonDurum.Alan.ContainsKey("rapor"));

        public static RDurum Durum(IRaporKanal k)
        {
            var c = k.Gonder(new Mesaj("RAPOR_DURUM"), 15000);
            if (!c.Tamam) throw new RaporRet(c["aciklama"].Contains("Bilinmeyen") ? k.Ad + " bilgisayarındaki Sem güncellenmeli." : c["aciklama"]);
            var metin = Encoding.UTF8.GetString(c.Veri);
            var j = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(metin);
            string S(Dictionary<string, object> d, string a) => d.TryGetValue(a, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
            bool B(Dictionary<string, object> d, string a) => d.TryGetValue(a, out var v) && v is bool b && b;
            int I(Dictionary<string, object> d, string a) { int n; return int.TryParse(S(d, a), out n) ? n : 0; }
            var r = new RDurum
            {
                Acik = B(j, "acik"), Bagli = B(j, "bagli"), GirisVar = B(j, "girisVar"), GecmisBitti = B(j, "gecmisBitti"),
                Grup = S(j, "grup"), Hesap = S(j, "hesap"), Klasor = S(j, "klasor"), Makine = S(j, "makine"), Paylasim = S(j, "paylasim"), PaylasimDurum = S(j, "paylasimDurum"),
                Yedekten = S(j, "yedekten"), YedekAd = S(j, "yedekAd"), SonYedek = S(j, "sonYedek"), YedekHata = S(j, "yedekHata"),
                Asama = S(j, "asama"), Hata = S(j, "hata"), SonKontrol = S(j, "sonKontrol"), GirisAdimi = S(j, "girisAdimi"), Yetki = S(j, "yetki"),
                Ilerleme = I(j, "ilerleme"), Toplam = I(j, "toplam"), Atlanan = I(j, "atlanan"),
                ListeSayisi = I(j, "listeSayisi"), ListeZaman = S(j, "listeZaman"), SonDenetim = S(j, "sonDenetim"), Tekrar = I(j, "tekrar"), Sahiplik = I(j, "sahiplik"),
            };
            IEnumerable<Dictionary<string, object>> L(string a) => j.TryGetValue(a, out var v) && v is System.Collections.IEnumerable e2 ? e2.OfType<Dictionary<string, object>>() : Enumerable.Empty<Dictionary<string, object>>();
            foreach (var o in L("atlananlar"))
                r.Atlananlar.Add(new RAtlanan { Id = S(o, "id"), Neden = S(o, "neden"), Gonderen = S(o, "gonderen"), Dosya = S(o, "dosya"), Tarih = S(o, "tarih"), YokSay = B(o, "yoksay"), Foto = B(o, "foto"), Var = B(o, "var"), Metin = S(o, "metin") });
            foreach (var o in L("ogrenciler")) r.Ogrenciler.Add((S(o, "tc"), S(o, "ad"), S(o, "no"), S(o, "egitim")));
            if (j.TryGetValue("denetimSorun", out var ds) && ds is System.Collections.IEnumerable dse)
                foreach (var x in dse.OfType<string>()) { var p = x.Split(new[] { '|' }, 2); if (p.Length == 2) r.DenetimSorun.Add((p[0], p[1])); }
            if (j.TryGetValue("kayitlar", out var kl) && kl is System.Collections.IEnumerable e)
                foreach (var o in e.OfType<Dictionary<string, object>>())
                    r.Kayitlar.Add(new RKayit
                    {
                        Id = S(o, "id"), Durum = S(o, "durum"), Tur = S(o, "tur"), Alt = S(o, "alt"), Ad = S(o, "ad"), Tc = S(o, "tc"), No = S(o, "no"),
                        Tarih = S(o, "tarih"), Bitis = S(o, "bitis"), Surekli = B(o, "surekli"), Dosya = S(o, "dosya"), Eklendi = S(o, "eklendi"),
                        Gonderen = S(o, "gonderen"), Neden = S(o, "neden"), Metin = S(o, "metin"), Isaret = S(o, "isaret"), Egitim = S(o, "egitim"),
                    });
            if (j.TryGetValue("olaylar", out var ol) && ol is System.Collections.IEnumerable oe)
                foreach (var s in oe.OfType<string>()) { var p = s.Split(new[] { '|' }, 3); if (p.Length == 3) r.Olaylar.Add(p); }
            // Liste yalnız değişince yeniden çizilsin (kaydırma ve seçim kaybolmasın)
            r.Imza = string.Join(";", r.Kayitlar.Select(x => x.Id + x.Durum + x.Ad + x.Tur + x.Bitis + x.Tarih + x.No + x.Tc + x.Isaret)) + "#" + r.Olaylar.Count + (r.Olaylar.LastOrDefault()?[2] ?? "") +
                     "#" + r.Atlananlar.Count(x => !x.YokSay) + "#" + r.ListeZaman + "#" + r.DenetimSorun.Count;
            return r;
        }

        /// <param name="amac">Erişim kaydı için: ac, yazdir, kaydet, kontrol.</param>
        public static (string ad, byte[] veri) Dosya(IRaporKanal k, RKayit r, string amac = "ac") => Dosya(k, r.Id, amac);

        public static (string ad, byte[] veri) Dosya(IRaporKanal k, string id, string amac)
        {
            var c = k.Gonder(new Mesaj("RAPOR_DOSYA") { ["id"] = id, ["amac"] = amac, ["kullanici"] = Environment.UserName }, 60000);
            if (!c.Tamam) throw new Exception(c["aciklama"]);
            var ad = new string(c["ad"].Select(ch => Path.GetInvalidFileNameChars().Contains(ch) ? ' ' : ch).ToArray());
            return (ad, c.Veri);
        }

        static string GeciciKlasor => Path.Combine(Path.GetTempPath(), "Sem Raporlar");

        /// <summary>Raporu geçici klasöre alıp varsayılan PDF programıyla açar.</summary>
        public static void Ac(IRaporKanal k, RKayit r, string amac = "ac") => AcDosya(Dosya(k, r, amac));

        /// <summary>Raporlar yalnız belge/görsel olarak açılır: başka uzantılı dosya (exe, hta, lnk...) çalıştırılmaz.</summary>
        public static readonly string[] AcilabilirUzanti = { ".pdf", ".jpg", ".jpeg", ".png", ".gif", ".bmp", ".tif", ".tiff", ".webp", ".heic" };

        public static void AcDosya((string ad, byte[] veri) d)
        {
            if (Array.IndexOf(AcilabilirUzanti, (Path.GetExtension(d.ad) ?? "").ToLowerInvariant()) < 0)
                throw new Exception("Bu dosya türü açılamaz (" + Path.GetExtension(d.ad) + "). Yalnız PDF ve fotoğraflar açılır.");
            Directory.CreateDirectory(GeciciKlasor);
            var yol = Path.Combine(GeciciKlasor, d.ad);
            File.WriteAllBytes(yol, d.veri);
            Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true });
        }

        /// <summary>Açılan raporların geçici kopyaları silinir (pencere açılınca ve kapanınca; o an açık olanlar sonraki sefere kalır).</summary>
        public static void GeciciTemizle()
        {
            try { if (Directory.Exists(GeciciKlasor)) foreach (var f in Directory.GetFiles(GeciciKlasor)) try { File.Delete(f); } catch { } } catch { }
        }

        /// <summary>Raporu merkezin yazıcısına (Canon) gönderir; hata yoksa null.</summary>
        public static string Yazdir(IRaporKanal k, RKayit r)
        {
            var (ad, veri) = Dosya(k, r, "yazdir");
            Directory.CreateDirectory(GeciciKlasor);
            var yol = Path.Combine(GeciciKlasor, ad);
            File.WriteAllBytes(yol, veri);
            return Ajan.Yazdirici.Yazdir(yol);
        }

        /// <summary>Raporu kullanıcının masaüstüne kaydeder; dosya adını döndürür.</summary>
        public static string MasaustuneKaydet(IRaporKanal k, RKayit r)
        {
            var (ad, veri) = Dosya(k, r, "kaydet");
            var masa = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            var yol = Path.Combine(masa, ad);
            for (int i = 2; File.Exists(yol); i++) yol = Path.Combine(masa, Path.GetFileNameWithoutExtension(ad) + " (" + i + ")" + Path.GetExtension(ad));
            File.WriteAllBytes(yol, veri);
            return Path.GetFileName(yol);
        }

        public static string Tarih(string iso) => iso != null && iso.Length >= 10 ? iso.Substring(8, 2) + "." + iso.Substring(5, 2) + "." + iso.Substring(0, 4) : "";
        public static string KisaZaman(string s)
        {
            DateTime d;
            if (!DateTime.TryParseExact(s, "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out d)) return s;
            if (d.Date == DateTime.Today) return "bugün " + d.ToString("HH:mm");
            if (d.Date == DateTime.Today.AddDays(-1)) return "dün " + d.ToString("HH:mm");
            return d.ToString(d.Year == DateTime.Today.Year ? "d MMM" : "d MMM yyyy", Tr);
        }

        /// <summary>"gg.aa.yyyy" → "yyyy-MM-dd" (boşsa boş; hatalıysa null)</summary>
        public static string IsoTarih(string s)
        {
            s = (s ?? "").Trim();
            if (s == "") return "";
            DateTime d;
            var t = Arayuz.SaatTarih.Tarih(s); // "13122026", "13/12/26" gibi yazımlar da
            return t != null && DateTime.TryParseExact(t, "dd.MM.yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) ? d.ToString("yyyy-MM-dd") : null;
        }

        public static string Katla(string s) => Rapor.RaporOkuyucu.Katla((s ?? "").ToUpper(Tr));
    }

    /// <summary>İnce ilerleme çubuğu; toplam bilinmiyorsa kayan parça.</summary>
    class InceCubuk : Control
    {
        public float Oran = -1; // -1: belirsiz
        float kay;
        readonly Timer t = new Timer { Interval = 30 };
        public InceCubuk()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Height = Tema.S(4);
            t.Tick += (s, e) => { kay = (kay + 0.012f) % 1.4f; Invalidate(); };
        }
        protected override void OnVisibleChanged(EventArgs e) { base.OnVisibleChanged(e); t.Enabled = Visible; }
        protected override void Dispose(bool d) { if (d) t.Dispose(); base.Dispose(d); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            float h = Height;
            using (var p = Tema.Yuvarlak(new RectangleF(0, 0, Width, h), h / 2)) using (var b = new SolidBrush(Renk.Hover)) g.FillPath(b, p);
            RectangleF r;
            if (Oran >= 0) r = new RectangleF(0, 0, Math.Max(h, Width * Math.Min(1, Oran)), h);
            else { float bw = Width * 0.3f; r = new RectangleF(Width * kay - bw, 0, bw, h); }
            g.SetClip(new RectangleF(0, 0, Width, h));
            using (var p = Tema.Yuvarlak(r, h / 2)) using (var b = new SolidBrush(Renk.Mavi)) g.FillPath(b, p);
        }
    }


    /// <summary>"Sem Raporlar" penceresinin üst şeridi: başlık, yanında kısa bilgi, sağda arama (çocuk denetim). Yönetim panelinde ana pencerenin şeridi kullanılır.</summary>
    class RaporUst : CamPanel
    {
        public string Baslik = "Raporlar"; string alt = "";
        public string Alt { get => alt; set { if (alt != value) { alt = value; Invalidate(); } } }
        /// <summary>Yazının bitmesi gereken yer (aramanın solu).</summary>
        public int Sinir = int.MaxValue;
        public RaporUst()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Boy = Tema.S(Olcu.AracCubugu + 4); Kaydir = Tema.S(4);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var fb = Tema.YaziKalin(Tema.Pt.Baslik); var fa = Tema.Yazi(Tema.Pt.Ikincil + 0.4f);
            float x = Tema.S(20), bw = Tema.Olc(g, Baslik, fb), son = Math.Min(Width, Sinir) - Tema.S(12);
            Tema.YaziCiz(g, Baslik, fb, Renk.Yazi, new RectangleF(x, 0, bw + Tema.S(4), Height));
            x += bw + Tema.S(12);
            if (son - x > Tema.S(60)) Tema.YaziCiz(g, alt, fa, Renk.Yazi2, new RectangleF(x, 0, son - x, Height));
            Tema.Ayrac(g, 0, Width, Height - 1);
        }
    }

    // ================================================================== Ortak görünüm (panel sayfası ve Raporlar penceresi)
    /// <summary>
    /// Solda süzgeç sekmeleri, liste ve durum satırı; sağda seçili raporun ayrıntısı. Sekmeler tek satırdır: sığmayanlar "Diğer" menüsüne,
    /// seyrek işlemler (içe aktarma, öğrenci listesi, aylık liste, klasör, ayarlar) sağdaki "…" menüsüne girer.
    /// </summary>
    class RaporGorunumu : Panel
    {
        readonly Func<IRaporKanal> kanalBul;
        readonly bool panelde;
        readonly Action ayarlar;
        readonly Action<string, int> kaydet;
        IRaporKanal kanal; RDurum d; string sonImza = "", sonHata = "";
        DateTime sonIyi; bool bayat; // bağlantı koptu: ekranda son alınan liste duruyor
        readonly RaporUst ust;
        readonly RaporDenetci denetci;
        readonly RaporAlt alt;
        readonly InceCubuk cubuk;
        readonly Buton dahaBtn, kurBtn, altEylem;
        readonly Giris ara;
        readonly List<Hap> haplar = new List<Hap>(); readonly Hap diger; readonly List<Hap> tasan = new List<Hap>();
        readonly HashSet<Hap> gizli = new HashSet<Hap>();
        readonly Panel ogrBar; readonly Label ogrAd, ogrAlt; readonly Buton pvBtn; string pvOgrenci = "", pvAnahtar; string ogrenciTc = ""; // öğrenci geçmişi görünümü
        readonly Buton geriAl; string geriAlId = "";
        readonly TabloBaslik tbas;
        readonly RaporTablosu tablo;
        readonly Timer zaman = new Timer { Interval = 15000 }, bilgiZaman = new Timer { Interval = 4000 }, araZaman = new Timer { Interval = 180 }, secimZaman = new Timer { Interval = 220 };
        string filtre = "tumu", sureTur = "", eksikTur = "";
        // İkinci satır: süresi yaklaşanlarda tür, eksik raporlarda eksik olan
        readonly Segmentli sureSec, eksikSec;
        static readonly (string kod, string ad)[] SureTurleri = { ("", "Tümü"), ("RAM", "RAM"), ("ÇÖZGER", "ÇÖZGER") };
        static readonly (string kod, string ad)[] EksikTurleri = { ("", "Tümü"), ("RAM", "RAM"), ("ÇÖZGER", "ÇÖZGER"), ("ikisi", "İkisi de"), ("eski", "Süresi dolmuş"), ("benzer", "Benzeri var") };
        bool aliniyor, klasorVar;
        readonly Ipucu ipucu = new Ipucu();
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>Kurulmamış/kapalı durumda gösterilecek açıklama (panelde rapor bilgisayarının adı).</summary>
        public Func<(string baslik, string alt, bool kur)> KanalYokMetni;
        public Func<string> KurYazisi = () => "Kur";
        /// <summary>Arşiv kurulu mu: kuruluysa bağlantı kopunca son liste ekranda kalır.</summary>
        public Func<bool> Kurulu = () => true;
        /// <summary>Arama kutusu: panelde ana pencerenin üst şeridine konur.</summary>
        public Giris AraKutusu => ara;
        /// <summary>Üst şeritteki kısa bilgi ("20 rapor, 16 öğrenci").</summary>
        public string BaslikBilgi { get; private set; } = "";
        public event Action BaslikDegisti;
        /// <summary>(TC, ad) → Polis Vakfı'ndaki öğrenci adı; yoksa "".</summary>
        public Func<string, string, string> PolisBul;
        public Action<string> PolisAc;

        public RaporGorunumu(Func<IRaporKanal> kanalBul, bool panelde, Action ayarlar, Action<string, int> kaydet)
        {
            this.kanalBul = kanalBul; this.panelde = panelde; this.ayarlar = ayarlar; this.kaydet = kaydet;
            BackColor = Renk.Zemin;
            ust = new RaporUst();
            cubuk = new InceCubuk { Visible = false };
            ara = new Giris { Ara = true, Kisayol = "Ctrl F", Ipucu = "Ad, TC ya da rapor no", Size = Tema.S(250, 30) };
            ara.TextChanged += (s, e) => { araZaman.Stop(); araZaman.Start(); };
            araZaman.Tick += (s, e) => AramayiUygula();
            ara.Kutu.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down) { AramayiUygula(); if (tablo.Items.Count > 0) { tablo.Focus(); if (tablo.SelectedIndex < 0) tablo.SelectedIndex = 0; } e.Handled = true; }
                if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AramayiUygula(); if (tablo.Items.Count > 0) { if (tablo.SelectedIndex < 0) tablo.SelectedIndex = 0; VarsayilanIs(tablo.Secili); } }
                if (e.KeyCode == Keys.Escape && ara.Text != "") { e.SuppressKeyPress = e.Handled = true; ara.Text = ""; AramayiUygula(); }
            };

            foreach (var (kod, ad) in new[] { ("tumu", "Tümü"), ("kontrol", "Bakılacak"), ("sure", "Süresi yaklaşan"), ("ram", "RAM"), ("cozger", "ÇÖZGER"), ("yok", "Eksik raporlar"), ("adres", "Veli bilgisi eksik"), ("eski", "Eskiler"), ("atlanan", "Atlanan dosyalar") })
            {
                var h = new Hap(ad) { Tag = kod, Secili = kod == filtre };
                if (kod == "kontrol") h.Vurgu = Renk.Turuncu;
                h.Click += (s, e) => SekmeSec((string)((Hap)s).Tag);
                haplar.Add(h);
                if (kod == "kontrol" || kod == "yok" || kod == "adres" || kod == "atlanan") gizli.Add(h);
            }
            diger = new Hap("Diğer") { Ok = true, Visible = false }; diger.Boyutla();
            diger.Click += (s, e) =>
            {
                var m = new AcilirMenu();
                foreach (var h in tasan) { var kod = (string)h.Tag; m.Ekle(h.Text + (kod == "atlanan" ? "…" : ""), h.Secili ? Ik.Tik : "", () => SekmeSec(kod), false, h.Sayi); }
                MenuAc(m, diger);
            };
            dahaBtn = new Buton("", Ik.Secenekler, ButonTuru.Sade) { Size = Tema.S(32, 30), AccessibleName = "Diğer işlemler" };
            ipucu.SetToolTip(dahaBtn, "İçe aktar, öğrenci listesi, ayarlar");
            dahaBtn.Click += (s, e) => MenuAc(IslemMenusu(), dahaBtn);
            sureSec = new Segmentli(SureTurleri.Select(t => (t.ad, "")).ToArray()) { Visible = false, AccessibleName = "Rapor türü" };
            sureSec.Degisti += (s, e) => { sureTur = SureTurleri[sureSec.Secili].kod; Listele(); };
            eksikSec = new Segmentli(EksikTurleri.Select(t => (t.ad, "")).ToArray()) { Visible = false, AccessibleName = "Eksik olan rapor" };
            eksikSec.Degisti += (s, e) => { eksikTur = EksikTurleri[eksikSec.Secili].kod; Listele(); };
            altEylem = new Buton("Öğrenci listesi…", "", ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk), Visible = false };
            altEylem.Click += (s, e) => { if (filtre == "sure") AylikListe(); else ListeYapistir(); };
            kurBtn = new Buton("Kur", Ik.Ekle, ButonTuru.Birincil) { Visible = false };
            kurBtn.Click += (s, e) => ayarlar?.Invoke();
            geriAl = new Buton("Geri al", "", ButonTuru.Sade) { Height = Tema.S(Olcu.ButonKucuk), Visible = false };
            geriAl.Click += (s, e) => YokSayGeriAl();
            geriAlZaman.Tick += (s, e) => { geriAlZaman.Stop(); geriAl.Visible = false; Diz(); };

            // Öğrenci geçmişi: sekmelerin yerinde "‹ Tüm raporlar", öğrencinin adı ve kaç raporu olduğu
            ogrBar = new Panel { BackColor = Renk.Zemin, Height = Tema.S(Olcu.Buton), Visible = false };
            var geriBtn = new Buton("Tüm raporlar", Ik.Sol, ButonTuru.Ikincil) { Location = new Point(0, 0), Height = Tema.S(30) };
            geriBtn.Click += (s, e) => OgrenciKapat();
            ogrAd = Yazi.Etiket("", Tema.Pt.Govde, true, Renk.Yazi, false); ogrAd.AutoEllipsis = true;
            ogrAlt = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); ogrAlt.AutoEllipsis = true;
            ogrAd.TextAlign = ogrAlt.TextAlign = ContentAlignment.MiddleLeft;
            pvBtn = new Buton("Polis Vakfı", Ik.Belge, ButonTuru.Ikincil) { Height = Tema.S(30), Visible = false };
            pvBtn.Click += (s, e) => PolisAc?.Invoke(pvOgrenci);
            ogrBar.Controls.AddRange(new Control[] { geriBtn, ogrAd, ogrAlt, pvBtn });
            ogrBar.Layout += (s, e) =>
            {
                int sag = ogrBar.Width - (pvOgrenci != "" ? pvBtn.Width + Tema.S(8) : 0);
                pvBtn.Location = new Point(ogrBar.Width - pvBtn.Width, 0);
                int bos = sag - geriBtn.Right - Tema.S(16);
                ogrAd.SetBounds(geriBtn.Right + Tema.S(14), 0, Math.Min(Math.Max(Tema.S(60), bos * 6 / 10), TextRenderer.MeasureText(ogrAd.Text, ogrAd.Font).Width + Tema.S(4)), Tema.S(30));
                ogrAlt.SetBounds(ogrAd.Right + Tema.S(8), 0, Math.Max(0, sag - ogrAd.Right - Tema.S(8)), Tema.S(30));
            };

            tbas = new TabloBaslik();
            tbas.Tikla += BaslikTikla;
            tablo = new RaporTablosu();
            tablo.DoubleClick += (s, e) => { if (tablo.Secili != null && !tablo.SonTikKopya) VarsayilanIs(tablo.Secili); };
            Action<RKayit, string> kopya = (k, alan) => { if (alan == "tc") Kopyala(k.Tc, "TC kopyalandı: " + k.Tc); else Kopyala(k.No, "Rapor no kopyalandı: " + k.No); };
            tablo.Kopya += kopya;
            tablo.Ogrenci += OgrenciAc;
            tablo.SelectedIndexChanged += (s, e) => { if (!listeleniyor) DenetciGoster(); };
            denetci = new RaporDenetci();
            // Gizli önizleme formunda AutoScrollPosition için panel önceden oluşturulmalı.
            if (OnizlemeDurum != null) denetci.Kutu.CreateControl();
            denetci.Kopya += kopya;
            denetci.VeliIste += VeliAl; denetci.VeliDuzenle += VeliDuzenle;
            denetci.VeliKopya += (alan, deger) => Kopyala(deger, alan + " kopyalandı");
            denetci.Ac += k => Ac(k, k.Durum == "kontrol"); denetci.Yazdir += Yazdir; denetci.Kaydet += Kaydet; denetci.Kontrol += KontrolEt; denetci.Eslestir += Eslestir; denetci.Incelendi += Incelendi;
            denetci.Gecmis += OgrenciAc;
            denetci.Sec += k =>
            {
                if (SatirSec(k.Id)) return;
                OgrenciAc(k); // listede görünmüyorsa (ör. eski rapor) öğrencinin bütün raporları açılır
                SatirSec(k.Id);
            };
            secimZaman.Tick += (s, e) => { secimZaman.Stop(); FotoYukle(); denetci.VeliSor(); };
            tablo.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && tablo.Secili != null) { e.Handled = true; VarsayilanIs(tablo.Secili); }
                if (e.KeyCode == Keys.Escape && ogrenciTc != "") { e.Handled = true; OgrenciKapat(); }
                if ((e.KeyCode == Keys.Apps || e.KeyCode == Keys.F10 && e.Shift) && tablo.Secili != null)
                {
                    e.Handled = true; var r = tablo.GetItemRectangle(tablo.SelectedIndex);
                    var m = SatirMenusu(tablo.Secili); m.IlkiSec(); m.NoktadaGoster(FindForm(), tablo.PointToScreen(new Point(Tema.S(24), r.Bottom)));
                }
            };
            tablo.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right && tablo.Secili != null) SatirMenusu(tablo.Secili).ImlecteGoster(FindForm()); };
            alt = new RaporAlt();
            bilgiZaman.Tick += (s, e) => { bilgiZaman.Stop(); alt.Mesaj(""); };

            if (!panelde) { ust.Controls.Add(ara); Controls.Add(ust); }
            foreach (var h in haplar) Controls.Add(h);
            Controls.AddRange(new Control[] { diger, dahaBtn, ogrBar, sureSec, eksikSec, altEylem, tbas, InceKaydirma.Sar(tablo), kurBtn, denetci.Kutu, cubuk, geriAl, alt });
            RaporIstemci.GeciciTemizle();
            Resize += (s, e) => Diz();
            zaman.Tick += (s, e) => { if (!Gorunurluk.Gizli(this)) Al(); }; // pencere simge durumundayken sorulmaz
            HandleCreated += (s, e) => { Diz(); Al(); zaman.Start(); };
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { ipucu.Dispose(); zaman.Dispose(); bilgiZaman.Dispose(); araZaman.Dispose(); secimZaman.Dispose(); geriAlZaman.Dispose(); ara.Dispose(); RaporIstemci.GeciciTemizle(); }
            base.Dispose(disposing);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys k) => AraKisayolu(k) || base.ProcessCmdKey(ref msg, k);
        /// <summary>Ctrl+F / Ctrl+K arama kutusuna gider; pencere de bu yolu kullanır.</summary>
        public bool AraKisayolu(Keys k)
        {
            if (k != (Keys.Control | Keys.F) && k != (Keys.Control | Keys.K)) return false;
            ara.Focus(); ara.Kutu.SelectAll(); return true;
        }

        void AramayiUygula()
        {
            araZaman.Stop();
            if (ogrenciTc != "" && ara.Text.Trim() != "") ogrenciTc = "";
            Listele();
        }

        static void MenuAc(AcilirMenu m, Control c) { m.IlkiSec(); m.NoktadaGoster(c.FindForm(), c.PointToScreen(new Point(0, c.Height + Tema.S(4)))); }

        void SekmeSec(string kod)
        {
            if (kod == "atlanan") { AtlananlariAc(); return; }
            filtre = kod;
            foreach (var x in haplar) x.Secili = (string)x.Tag == kod;
            if (kod == "adres") VeliEksikAl();
            Listele();
        }

        /// <summary>Seyrek kullanılan işlemler.</summary>
        AcilirMenu IslemMenusu()
        {
            var m = new AcilirMenu();
            if (d != null)
            {
                if (d.Yonetir) m.Ekle("Klasörden içe aktar…", Ik.KlasorAc, () => IceAktar(false)).Ekle("ZIP dosyasından içe aktar…", Ik.Indir, () => IceAktar(true)).Ayrac();
                m.Ekle("Yenileme listesini yazdır", Ik.Yazdir, AylikListe);
                if (d.Yonetir) m.Ekle("Öğrenci listesi…", Ik.Kisiler, ListeYapistir);
                int n = d.Atlananlar.Count(x => !x.YokSay);
                if (d.Yonetir && d.Atlananlar.Count > 0) m.Ekle("Atlanan dosyalar…", Ik.Belge, AtlananlariAc, false, n > 0 ? n.ToString() : "");
                if (klasorVar) m.Ayrac().Ekle("Arşiv klasörünü aç", Ik.Klasor, KlasoruAc);
            }
            if (panelde) m.Ayrac().Ekle("Rapor arşivi ayarları…", Ik.Ayar, () => ayarlar?.Invoke());
            return m;
        }

        void Diz()
        {
            int w = Width, h = Height; if (w <= 0 || h <= 0) return;
            bool bos = d == null, ogr = ogrenciTc != "";
            int ustH = panelde ? 0 : Tema.S(Olcu.AracCubugu), altH = bos ? 0 : Tema.S(36);
            if (!panelde)
            {
                ust.SetBounds(0, 0, w, ustH);
                int sag = w - Math.Max(SagBosluk, Tema.S(16)), aw = Math.Max(Tema.S(160), Math.Min(Tema.S(250), (sag - Tema.S(120)) / 2));
                ara.SetBounds(sag - aw, (ustH - Tema.S(30)) / 2, aw, Tema.S(30)); ust.Sinir = ara.Left; ust.Invalidate();
            }
            // Sağda ayrıntı paneli (dar pencerede ve liste yokken gizlenir)
            bool dg = !bos && w >= Tema.S(760);
            int dw = dg ? Tema.S(Olcu.Denetci) : 0, lw = w - dw, pay = Tema.S(16);
            Gorunsun(denetci.Kutu, dg); if (dg) denetci.Kutu.SetBounds(w - dw, ustH, dw, h - ustH);

            // Sekmeler: tek satır; sığmayanlar "Diğer" menüsünde
            int y = ustH + Tema.S(10), hh = Tema.S(30), x = pay, sinir = lw - pay;
            Gorunsun(dahaBtn, !bos); dahaBtn.Location = new Point(sinir - dahaBtn.Width, y); sinir -= dahaBtn.Width + Tema.S(6);
            tasan.Clear();
            var acik = haplar.Where(p => !gizli.Contains(p)).ToList();
            if (bos || ogr) { foreach (var p in haplar) Gorunsun(p, false); Gorunsun(diger, false); }
            else
            {
                foreach (var p in haplar) if (gizli.Contains(p)) Gorunsun(p, false);
                bool hepsi = acik.Sum(p => p.Width + Tema.S(2)) <= sinir - x;
                int yer = hepsi ? sinir : sinir - Tema.S(150);
                foreach (var p in acik)
                {
                    if (tasan.Count == 0 && x + p.Width <= yer) { p.Location = new Point(x, y); x += p.Width + Tema.S(2); Gorunsun(p, true); }
                    else { tasan.Add(p); Gorunsun(p, false); }
                }
                var secili = tasan.FirstOrDefault(p => p.Secili);
                string dt = secili?.Text ?? "Diğer", ds = secili?.Sayi ?? "";
                if (diger.Text != dt || diger.Sayi != ds) { diger.Text = dt; diger.Sayi = ds; diger.Boyutla(); }
                diger.Secili = secili != null; diger.Location = new Point(x, y); Gorunsun(diger, tasan.Count > 0);
            }
            Gorunsun(ogrBar, ogr && !bos); ogrBar.SetBounds(pay, y, Math.Max(0, sinir - pay), hh);
            y += bos ? 0 : hh + Tema.S(6);

            // İkinci satır: tür seçimi ve o görünümün işlemi
            bool sure = !bos && !ogr && filtre == "sure", eksik = !bos && !ogr && filtre == "yok";
            bool secVar = sure || eksik && d.Ogrenciler.Count > 0, eylemVar = sure || eksik && d.Yonetir;
            Gorunsun(sureSec, sure); Gorunsun(eksikSec, eksik && d.Ogrenciler.Count > 0);
            if (secVar || eylemVar)
            {
                var em = sure ? "Yenileme listesini yazdır" : "Öğrenci listesi…";
                if (altEylem.Text != em) { altEylem.Text = em; altEylem.Ikon = sure ? Ik.Yazdir : ""; altEylem.BoyutAyarla(); altEylem.Height = Tema.S(Olcu.ButonKucuk); }
                var sec = sure ? sureSec : eksikSec; int gen = lw - pay * 2;
                if (secVar)
                {
                    var adlar = sure ? SureTurleri.Select(t => t.ad).ToArray() : EksikTurleri.Select(t => t.ad).ToArray();
                    var sayili = adlar.Select((a, i) => a + " " + (sure ? sureSay[i] : eksikSay[i])).ToArray();
                    // Yer daralınca önce sayılar, sonra düğme ("…" menüsünde de vardır) kalkar
                    sec.Yazilar(sayili);
                    if (sec.Width + Tema.S(12) + altEylem.Width > gen) sec.Yazilar(adlar);
                    if (sec.Width + Tema.S(12) + altEylem.Width > gen) eylemVar = false;
                    sec.Location = new Point(pay, y);
                }
                altEylem.Location = new Point(secVar ? lw - pay - altEylem.Width : pay, y);
                y += Tema.S(Olcu.ButonKucuk + 4);
            }
            Gorunsun(altEylem, eylemVar);

            Gorunsun(tbas, !bos);
            tbas.SetBounds(pay, y, lw - pay * 2, Tema.S(30)); if (!bos) y += Tema.S(30);
            var kutu = tablo.Parent;
            int satir = tablo.ItemHeight, yuk = h - altH - y;
            kutu.SetBounds(pay, y, lw - pay - Tema.S(4), bos ? Math.Max(satir, yuk) : Math.Max(satir, yuk / satir * satir)); // son satır yarım kalmasın
            Gorunsun(alt, !bos); alt.SetBounds(0, h - altH, lw, altH);
            cubuk.SetBounds(0, h - altH - Tema.S(3), lw, Tema.S(3));
            bool ga = Tema.KendiGorunur(geriAl);
            alt.SagPay = ga ? geriAl.Width + Tema.S(8) : 0;
            if (ga) { geriAl.Location = new Point(Math.Min(Tema.S(12) + alt.SolGenislik, lw - geriAl.Width - Tema.S(8)), h - altH + (altH - geriAl.Height) / 2 + 1); geriAl.BringToFront(); }
            kurBtn.Location = new Point((lw - kurBtn.Width) / 2, kutu.Top + Math.Max(Tema.S(24), (int)(kutu.Height * 0.36f) - Tema.S(56)) + Tema.S(44 + 12 + 22 + 52));
            Invalidate();
        }

        static void Gorunsun(Control c, bool g) { if (Tema.KendiGorunur(c) != g) c.Visible = g; }

        /// <summary>Pencerede üst satırdan tutup taşıma.</summary>
        public void UstTasi(Action tasi) => ust.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) tasi(); };
        /// <summary>Pencerede sağ üstte pencere düğmelerine bırakılan yer.</summary>
        public int SagBosluk = 0;

        bool SatirSec(string id)
        {
            for (int i = 0; i < tablo.Items.Count; i++) if (((RKayit)tablo.Items[i]).Id == id) { tablo.SelectedIndex = i; return true; }
            return false;
        }

        void DenetciGoster()
        {
            var k = tablo.Secili;
            IEnumerable<RKayit> gecmis = null;
            if (k != null && d != null && !k.ListeSatiri && k.Durum != "kontrol")
            {
                var anahtar = OgrenciAnahtari(k);
                gecmis = d.Kayitlar.Where(x => x.Durum != "kontrol" && OgrenciAnahtari(x) == anahtar).OrderByDescending(x => x.Tarih).ThenByDescending(x => x.Eklendi);
            }
            denetci.Goster(k, gecmis, d != null && d.Yonetir, filtre == "adres" && ogrenciTc == "", ogrenciTc != "");
            if ((filtre == "adres" || ogrenciTc != "") && k != null) denetci.VeliAc();
            // Oklarla gezerken her satır için ağa sorulmasın: seçim durulunca
            if (OnizlemeDurum == null) { secimZaman.Stop(); secimZaman.Start(); }
        }

        /// <summary>Öğrenci fotoğrafları (anahtar: rapor kimlikleri); null = raporlarında fotoğraf yok. Pencere açıkken bir kez sorulur.</summary>
        readonly Dictionary<string, Image> fotolar = new Dictionary<string, Image>();
        readonly HashSet<string> fotoSoruluyor = new HashSet<string>();

        void FotoYukle()
        {
            var a = denetci.FotoAnahtar; var kn = kanal;
            if (a == "" || kn == null) return;
            if (fotolar.TryGetValue(a, out var img)) { denetci.FotoAyarla(a, img); return; }
            if (!fotoSoruluyor.Add(a)) return;
            Task.Run(() =>
            {
                Image sonuc = null; bool cevap = false;
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_FOTO") { ["ids"] = a }, 30000);
                    cevap = c.Tamam;
                    if (c.Tamam && c.Veri != null && c.Veri.Length > 0)
                        using (var ms = new MemoryStream(c.Veri)) using (var i = Image.FromStream(ms)) sonuc = new Bitmap(i);
                }
                catch { }
                Ui(() =>
                {
                    fotoSoruluyor.Remove(a);
                    if (cevap) fotolar[a] = sonuc; // hata olursa saklanmaz, sonraki seçimde yeniden sorulur
                    denetci.FotoAyarla(a, sonuc);
                });
            });
        }

        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        public void Al()
        {
            if (OnizlemeDurum != null) { kanal = kanalBul() ?? new OnizlemeKanali(); d = OnizlemeDurum; sonIyi = DateTime.Now; UstCiz(); sonImza = d.Imza; Listele(); return; }
            if (aliniyor) return; aliniyor = true;
            kanal = kanalBul();
            var k = kanal;
            if (d == null) { UstCiz(); BosYaz(); }
            Task.Run(() =>
            {
                RDurum yeni = null; string hata = ""; bool ret = false;
                try { if (k != null) yeni = RaporIstemci.Durum(k); }
                catch (RaporRet ex) { hata = ex.Message; ret = !ex.Baglanti; }
                catch (Exception ex) { hata = ex.Message; }
                Ui(() => { aliniyor = false; DurumGeldi(yeni, hata, ret); });
            });
        }

        /// <summary>
        /// Yeni durum ekrana işlenir. Yalnız bağlantı koptuysa son alınan liste kalır ve alt satırda söylenir; izin kaldırıldıysa liste boşalır.
        /// </summary>
        void DurumGeldi(RDurum yeni, string hata, bool ret)
        {
            bool koru = yeni == null && d != null && !ret && Kurulu();
            bayat = koru; sonHata = hata;
            if (!koru)
            {
                if (d?.Yonetir == true && yeni?.Yonetir != true)
                {
                    veliOnbellek.Clear(); veliEksik.Clear(); veliEksikVar = false;
                    veliEksikSorgu++; veliEksikSoruluyor = false; duzenlenecek = null;
                }
                d = yeni; sonIyi = DateTime.Now;
            }
            UstCiz();
            zaman.Interval = d != null && !bayat && d.Asama != "" ? 2000 : 15000;
            var imza = d == null ? "yok" + hata : d.Yetki + "#" + d.Imza;
            if (imza != sonImza) { sonImza = imza; Listele(); }
            if (filtre == "adres" && !bayat) VeliEksikAl();
        }

        public void Yenile() { sonImza = ""; Al(); }
        /// <summary>Başka bir arşive geçildi: eski liste gösterilmez.</summary>
        public void BastanAl() { d = null; bayat = false; sonHata = ""; Listele(); Yenile(); }

        void UstCiz()
        {
            Gorunsun(cubuk, false);
            // Arşiv klasörü yalnız rapor bilgisayarının kendisinde açılır (ağ paylaşımı yok)
            klasorVar = panelde && d != null && kanal is PanelKanali pk0 && pk0.Host.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
            var guncel = d?.Kayitlar.Where(k => k.Durum == "guncel").ToList();
            var bilgi = d == null ? "" : guncel.Count + " rapor, " + guncel.Select(OgrenciAnahtari).Distinct().Count() + " öğrenci";
            if (bilgi != BaslikBilgi) { BaslikBilgi = bilgi; ust.Alt = bilgi; BaslikDegisti?.Invoke(); }
            if (d == null) { Diz(); return; }
            int arsiv = d.Kayitlar.Count(k => k.Durum == "guncel" || k.Durum == "eski");
            string Saat(string s) { var z = RaporIstemci.KisaZaman(s); return z.StartsWith("bugün ") ? z.Substring(6) : z; }
            string yedek = !panelde ? "" : d.YedekAd == "" ? "Yedek bilgisayarı seçilmedi" : d.YedekHata != "" ? "Yedek sorunu: " + d.YedekHata : "Yedek: " + d.YedekAd + (d.SonYedek != "" ? ", " + RaporIstemci.KisaZaman(d.SonYedek) : "");
            string tam = (d.Grup != "" ? "Grup: " + d.Grup + "\n" : "") + "Arşivde " + arsiv + " rapor" + (yedek != "" ? "\n" + yedek : "");
            if (bayat)
                alt.Durum((kanal == null ? KanalYokMetni?.Invoke().baslik ?? "Rapor bilgisayarı kapalı" : "Bağlantı yok") + ", " + sonIyi.ToString("HH:mm") + " listesi gösteriliyor", Renk.Turuncu, Renk.TuruncuKoyu, sonHata != "" ? sonHata : tam);
            else if (d.Yedekten != "")
                alt.Durum("Rapor bilgisayarı kapalı: yedekten gösteriliyor (" + RaporIstemci.KisaZaman(d.Yedekten) + "), yalnız açma ve yazdırma", Renk.Turuncu, Renk.TuruncuKoyu, tam);
            else if (d.Asama != "")
            {
                alt.Durum(d.Asama + (d.Toplam > 0 ? ", " + d.Ilerleme + " / " + d.Toplam : d.Ilerleme > 0 ? ", " + d.Ilerleme + " mesaj" : "") + "…", Renk.Mavi, Renk.Yazi2, tam + (d.Atlanan > 0 ? "\nRapor olmayan " + d.Atlanan + " dosya atlandı" : ""));
                cubuk.Oran = d.Toplam > 0 ? (float)d.Ilerleme / d.Toplam : -1; Gorunsun(cubuk, true); cubuk.BringToFront(); cubuk.Invalidate();
            }
            else if (d.Hata != "") alt.Durum("Bağlantı sorunu: " + d.Hata, Renk.Hata, Renk.HataKoyu, d.Hata + "\n" + tam);
            else if (!d.Acik) alt.Durum(panelde ? "Rapor arşivi kapalı. Ayarlardan Telegram'a giriş yapıp grup seçin." : "Rapor arşivi kapalı. Yönetim panelinden açılabilir.", Renk.Yazi3, Renk.Yazi2, tam);
            else if (!d.Bagli) alt.Durum("Telegram'a bağlanıyor…", Renk.Yazi3, Renk.Yazi2, tam);
            else if (panelde && d.YedekHata != "") alt.Durum(yedek, Renk.Turuncu, Renk.TuruncuKoyu, tam);
            else alt.Durum("Telegram'a bağlı" + (d.SonKontrol != "" ? ", son kontrol " + Saat(d.SonKontrol) : "") + (panelde && d.YedekAd == "" ? ", yedek bilgisayarı seçilmedi" : ""), Renk.Yesil, Renk.Yazi2, tam);
            Diz();
        }

        /// <summary>Liste yokken ortadaki yazı ve (kurulum gerekiyorsa) düğme.</summary>
        void BosYaz()
        {
            bool kur = false;
            if (kanal == null)
            {
                var (b, a, k) = KanalYokMetni?.Invoke() ?? ("Rapor bilgisayarına ulaşılamadı", "", false);
                tablo.BosBaslik = b; tablo.BosAlt = a; kur = k;
                if (kur) { var y = KurYazisi(); if (kurBtn.Text != y) { kurBtn.Text = y; kurBtn.Ikon = y == "Kur" ? Ik.Ekle : Ik.Yenile; } kurBtn.BoyutAyarla(); }
            }
            else if (sonHata == "") { tablo.BosBaslik = "Raporlar alınıyor…"; tablo.BosAlt = ""; }
            else { tablo.BosBaslik = "Raporlar alınamadı"; tablo.BosAlt = sonHata + (sonHata.EndsWith(".") ? "" : ".") + " Kendiliğinden yeniden denenir."; }
            Gorunsun(kurBtn, kur); if (kur) kurBtn.BringToFront();
            tablo.Invalidate();
        }

        // ------------------------------------------------------------------ Liste
        bool listeleniyor; string listeAnahtari = "";
        readonly int[] sureSay = new int[3], eksikSay = new int[6];
        RDurum eksikD; List<RKayit> eksikler = new List<RKayit>();

        static bool Yenilenecek(RKayit k) => k.YenisiGelmedi || k.Durum == "guncel" && (k.GunKaldi <= 90 || k.SureBilinmiyor);

        void Listele()
        {
            var secili = tablo.Secili?.Id; int seciliSira = tablo.SelectedIndex, tepe = tablo.TopIndex;
            if (d == null)
            {
                tablo.Items.Clear(); listeAnahtari = ""; BosYaz(); Diz(); DenetciGoster(); return;
            }
            Gorunsun(kurBtn, false);
            // Eksik raporlar bütün arşivi taradığı için yalnız yeni durum gelince hesaplanır (aramada her harfte değil)
            if (!ReferenceEquals(eksikD, d)) { eksikler = RaporuOlmayanlar(); eksikD = d; }
            foreach (var k in d.Kayitlar) k.VeliNeden = veliEksik.TryGetValue(k.Id, out var vn) ? vn : "";
            var guncel = d.Kayitlar.Where(k => k.Durum == "guncel").ToList(); RKayit.Isaretle(d.Kayitlar);
            for (int i = 0; i < sureSay.Length; i++) sureSay[i] = d.Kayitlar.Count(k => Yenilenecek(k) && (SureTurleri[i].kod == "" || k.Tur == SureTurleri[i].kod));
            for (int i = 0; i < eksikSay.Length; i++) eksikSay[i] = eksikler.Count(k => EksikUyar(k, EksikTurleri[i].kod));

            // Sekmeler: hangileri görünür, yanlarındaki sayı
            foreach (var h in haplar)
            {
                bool goster = true; string sayi = ""; int n;
                switch ((string)h.Tag)
                {
                    case "tumu": sayi = d.Kayitlar.Count(k => k.Durum == "guncel" || k.Durum == "kontrol" && d.Yonetir).ToString(); break;
                    case "kontrol": n = d.Kayitlar.Count(Kontrolde); goster = d.Yonetir && (n > 0 || filtre == "kontrol"); sayi = n.ToString(); break;
                    case "sure": sayi = sureSay[0].ToString(); break;
                    case "ram": sayi = guncel.Count(k => k.Tur == "RAM").ToString(); break;
                    case "cozger": sayi = guncel.Count(k => k.Tur == "ÇÖZGER").ToString(); break;
                    case "yok": goster = d.Yonetir; sayi = d.Ogrenciler.Count > 0 ? eksikler.Count.ToString() : ""; break;
                    case "adres": goster = d.Yonetir; sayi = veliEksikVar ? veliEksik.Count.ToString() : ""; break;
                    case "atlanan": n = d.Atlananlar.Count(x => !x.YokSay); goster = d.Yonetir && n > 0; sayi = n.ToString(); break;
                }
                if (goster) gizli.Remove(h); else gizli.Add(h);
                if (!goster && (string)h.Tag == filtre) { filtre = "tumu"; foreach (var x in haplar) x.Secili = (string)x.Tag == "tumu"; }
                if (h.Sayi != sayi) { h.Sayi = sayi; h.Boyutla(); h.Invalidate(); }
            }

            var q = RaporIstemci.Katla(ara.Text.Trim());
            bool ogr = ogrenciTc != "";
            tablo.ProfilAcik = ogr;
            var duzen = ogr ? RaporDuzeni.Rapor : filtre == "yok" ? RaporDuzeni.Eksik : filtre == "adres" ? RaporDuzeni.Veli : RaporDuzeni.Rapor;
            if (tbas.Duzen != duzen) { tbas.Duzen = tablo.Duzen = duzen; if (!RaporSutun.Sec(duzen).Any(s => s.kod == tbas.SiraSutun)) { tbas.SiraSutun = -1; tbas.SiraTers = false; } }
            int kendi = ogr ? -1 : filtre == "sure" ? RaporSutun.Bitis : filtre == "yok" || filtre == "adres" ? RaporSutun.Ad : -1;
            if (tbas.KendiSirasi != kendi) { tbas.KendiSirasi = kendi; tbas.Invalidate(); }

            IEnumerable<RKayit> l;
            var ada = StringComparer.Create(Tr, true);
            if (ogr) l = d.Kayitlar.Where(k => k.Durum != "kontrol" && OgrenciAnahtari(k) == ogrenciTc).OrderByDescending(k => k.Tarih).ThenByDescending(k => k.Eklendi); // öğrencinin bütün raporları, en yenisi üstte
            else
            {
                // Arama her şeyde (eskiler dahil); aramasız görünümde eskiler yalnız "Eskiler"de
                l = filtre == "yok" ? eksikler.Where(k => EksikUyar(k, eksikTur)) : d.Kayitlar;
                if (q != "") l = l.Where(k => RaporIstemci.Katla(k.Ad).Contains(q) || (k.Tc != "" && k.Tc.StartsWith(q)) || (k.No != "" && RaporIstemci.Katla(k.No).Contains(q)));
                switch (filtre)
                {
                    case "yok": l = l.OrderBy(k => k.Ad, ada); break;
                    // Raporu olup adresi / telefonu bilinmeyen öğrenciler: elle girilecekler
                    case "adres": l = l.Where(k => veliEksik.ContainsKey(k.Id)).OrderBy(k => k.Ad, ada); break;
                    case "cozger": l = l.Where(k => k.Tur == "ÇÖZGER" && (q != "" || k.Durum != "eski")); break;
                    case "ram": l = l.Where(k => k.Tur == "RAM" && (q != "" || k.Durum != "eski")); break;
                    // Yenileme: dolmuş, 90 gün içinde dolacak ve süresi bilinmeyen güncel raporlar
                    case "sure": l = l.Where(k => Yenilenecek(k) && (sureTur == "" || k.Tur == sureTur)).OrderBy(k => k.SureBilinmiyor ? 1 : 0).ThenBy(k => k.GunKaldi); break;
                    case "eski": l = l.Where(k => k.Durum == "eski"); break;
                    case "kontrol": l = l.Where(Kontrolde); break;
                    default: l = l.Where(k => q != "" || k.Durum != "eski"); break;
                }
                if (tbas.SiraSutun >= 0) l = Sirala(l, tbas.SiraSutun, tbas.SiraTers);
                else if (kendi < 0) l = l.OrderBy(k => k.Durum == "kontrol" && d.Yonetir ? 0 : 1).ThenByDescending(k => k.Eklendi);
            }
            var liste = l.ToList();
            var (bb, ba) = BosMetni(q != "" && !ogr);
            tablo.BosBaslik = bb; tablo.BosAlt = ba;

            // Aynı görünüm yenileniyorsa kaydırma yeri ve seçim korunur; seçili satır listeden çıktıysa sıradaki seçilir
            var anahtar = filtre + "|" + ogrenciTc + "|" + q + "|" + sureTur + "|" + eksikTur + "|" + tbas.SiraSutun + tbas.SiraTers;
            bool ayniGorunum = anahtar == listeAnahtari; listeAnahtari = anahtar;
            listeleniyor = true;
            tablo.BeginUpdate();
            tablo.Items.Clear();
            foreach (var k in liste) tablo.Items.Add(k);
            if (secili != null)
            {
                int i = liste.FindIndex(k => k.Id == secili);
                if (i < 0 && ayniGorunum && liste.Count > 0) i = Math.Min(seciliSira, liste.Count - 1);
                if (i >= 0) tablo.SelectedIndex = i;
            }
            if (ayniGorunum && liste.Count > 0) tablo.TopIndex = Math.Min(tepe, liste.Count - 1);
            tablo.EndUpdate(); listeleniyor = false; tablo.Invalidate();

            if (ogr)
            {
                var ilk = liste.FirstOrDefault();
                ogrAd.Text = ilk?.Ad ?? "";
                ogrAlt.Text = string.Join(", ", new[] { "RAM", "ÇÖZGER" }.Select(t => (t, n: liste.Count(k => k.Tur == t))).Where(z => z.n > 0).Select(z => z.n + " " + z.t)) + " raporu" + (ilk != null && ilk.Tc != "" && !ilk.Tc.StartsWith("AD:") ? ", TC " + ilk.Tc : "");
                // Aynı öğrencinin Polis Vakfı kaydı varsa oraya geçiş (yalnız yönetim panelinde)
                var pvYeni = ilk == null ? null : ilk.Tc + "|" + ilk.Ad;
                if (pvYeni != pvAnahtar) { pvAnahtar = pvYeni; pvOgrenci = PolisBul != null && ilk != null ? PolisBul(ilk.Tc, ilk.Ad) : ""; }
                pvBtn.Visible = pvOgrenci != "";
                ogrBar.PerformLayout();
            }
            if (!ogr) pvAnahtar = null; // profil yeniden açılınca yeniden bakılır
            alt.Sag = ogr ? "En yenisi üstte" : filtre == "sure"
                ? "Süresi dolan " + d.Kayitlar.Count(k => k.YenisiGelmedi || k.Durum == "guncel" && k.GunKaldi < 0) + ", 30 gün içinde " + guncel.Count(k => k.GunKaldi >= 0 && k.GunKaldi <= 30) + ", 90 gün içinde " + guncel.Count(k => k.GunKaldi > 30 && k.GunKaldi <= 90)
                : filtre == "yok" ? (d.Ogrenciler.Count == 0 ? "" : EksikOzeti(eksikler))
                : filtre == "adres" ? "Adres ve telefon tamamlanınca listeden çıkar"
                : filtre == "kontrol" ? "Çift tık kontrol penceresini açar" : q != "" ? liste.Count + " sonuç" : "Ada tıklayınca profil, çift tık raporu açar";
            Diz(); DenetciGoster();
        }

        (string baslik, string alt) BosMetni(bool arama)
        {
            if (arama) return ("Bulunamadı", "Bu ada, TC'ye ya da rapor numarasına uyan rapor yok.");
            switch (filtre)
            {
                case "sure": return ("Yenilenecek rapor yok", "90 gün içinde süresi dolacak, süresi dolup yenisi gelmeyen ya da süresi okunamayan raporlar burada görünür.");
                case "kontrol": return ("Bakılacak rapor kalmadı", "Bilgileri okunamayan raporlar burada görünür.");
                case "eski": return ("Eski rapor yok", "Süresi dolan ya da yenisi gelen raporlar burada saklanır.");
                case "adres": return veliEksikVar ? ("Veli bilgisi eksik öğrenci yok", "Güncel RAM raporunda adresi ya da telefonu eksik olanlar burada görünür.") : ("Alınıyor…", "");
                case "yok": return d.Ogrenciler.Count == 0 ? ("Öğrenci listesi yok", "e-Okul ya da MEBBİS listesini \"Öğrenci listesi\" ile yapıştırın. RAM ya da ÇÖZGER raporu eksik olanlar burada görünür.") : ("Eksik rapor yok", "Listedeki her öğrencinin geçerli RAM ve ÇÖZGER raporu var.");
            }
            return d.GecmisBitti ? ("Henüz rapor yok", "Gruba atılan ÇÖZGER ve RAM raporları burada görünür.") : ("Eski raporlar hazırlanıyor", "Gruptaki eski mesajlar taranıyor. Bulunan raporlar birazdan burada görünür.");
        }

        /// <summary>Başlığa tıklanınca: yeni sütun artan, aynı sütun azalan, üçüncü tık varsayılan sıraya (en yeni gelen üstte) döner.</summary>
        void BaslikTikla(int c)
        {
            if (tbas.SiraSutun != c) { tbas.SiraSutun = c; tbas.SiraTers = false; }
            else if (!tbas.SiraTers) tbas.SiraTers = true;
            else { tbas.SiraSutun = -1; tbas.SiraTers = false; }
            tbas.Invalidate(); Listele();
        }

        /// <summary>Sütuna göre sıralar (Türkçe harf sırası); boş değerler yön ne olursa olsun sonda, eşitlikte en yeni gelen önce.</summary>
        static IEnumerable<RKayit> Sirala(IEnumerable<RKayit> l, int sutun, bool ters)
        {
            var cmp = StringComparer.Create(Tr, true);
            string Metin(RKayit k)
            {
                switch (sutun)
                {
                    case RaporSutun.Ad: return k.Ad; case RaporSutun.Tur: return k.TurTam; case RaporSutun.No: return k.Tur == "RAM" ? k.No ?? "" : "";
                    case RaporSutun.Eksik: return k.Eksik; case RaporSutun.Egitim: return k.Egitim ?? ""; case RaporSutun.Benzer: return k.Benzer?.Ad ?? ""; case RaporSutun.Veli: return k.VeliNeden;
                }
                return "";
            }
            bool sayisal = sutun == RaporSutun.Bitis || sutun == RaporSutun.Durum;
            long Gun(RKayit k) => sutun == RaporSutun.Durum ? RaporTablosu.DurumSirasi(k) : k.Surekli ? long.MaxValue - 1 : k.SonGun is DateTime b ? b.Ticks : long.MaxValue;
            bool Bos(RKayit k) => sayisal ? Gun(k) == long.MaxValue : Metin(k) == "";
            var dolu = l.Where(k => !Bos(k)); var bos = l.Where(Bos);
            IOrderedEnumerable<RKayit> o;
            if (sayisal) o = ters ? dolu.OrderByDescending(Gun) : dolu.OrderBy(Gun);
            else o = ters ? dolu.OrderByDescending(Metin, cmp) : dolu.OrderBy(Metin, cmp);
            return o.ThenByDescending(k => k.Eklendi).Concat(bos.OrderByDescending(k => k.Eklendi));
        }

        /// <summary>Kontrol bekleyen ya da arşivlenmiş ama incelenmesi gereken (süre bilinmiyor, listede yok…) rapor.</summary>
        static bool Kontrolde(RKayit k) => k.Durum == "kontrol" || (k.Durum == "guncel" && k.Isaret != "");

        /// <summary>
        /// Öğrenci listesinde olup arşivde geçerli (güncel) RAM ya da ÇÖZGER raporu eksik olanlar. Alt: "ikisi" / "RAM" / "ÇÖZGER"
        /// (eksik olan). Süresi dolup Eskiler'e alınan rapor eksik sayılır; Neden'de "süresi dolmuş" notu olur.
        /// </summary>
        List<RKayit> RaporuOlmayanlar()
        {
            if (d == null || d.Ogrenciler.Count == 0) return new List<RKayit>();
            // Eşleşme TC ile; TC'si okunamamış (boş ya da "AD:" anahtarlı) raporlar öğrenci adıyla da eşleşir (Osman 1.9.10).
            // Kontrol bekleyen rapor gelmiş sayılır (eksik değil, onay bekliyor).
            var adIle = d.Kayitlar.Where(k => k.Ad != "" && (k.Tc == "" || k.Tc.StartsWith("AD:"))).ToLookup(k => RaporIstemci.Katla(k.Ad));
            var tcIle = d.Kayitlar.Where(k => k.Tc != "" && !k.Tc.StartsWith("AD:")).ToLookup(k => k.Tc);
            var l = new List<RKayit>();
            // Listedeki hiçbir öğrenciyle eşleşmeyen geçerli raporlar: eksik öğrenciye benzer ad / TC aranır
            var listeTc = new HashSet<string>(d.Ogrenciler.Select(o => o.tc));
            var listeAd = new HashSet<string>(d.Ogrenciler.Where(o => o.ad != "").Select(o => RaporIstemci.Katla(o.ad)));
            var sahipsiz = d.Kayitlar.Where(k => (k.Durum == "guncel" || k.Durum == "kontrol") && !listeTc.Contains(k.Tc) && !(k.Ad != "" && (k.Tc == "" || k.Tc.StartsWith("AD:")) && listeAd.Contains(RaporIstemci.Katla(k.Ad)))).ToList();
            foreach (var o in d.Ogrenciler)
            {
                var onun = tcIle[o.tc].Concat(o.ad != "" ? adIle[RaporIstemci.Katla(o.ad)] : Enumerable.Empty<RKayit>()).ToList();
                bool Var(string tur, string durum) => onun.Any(k => k.Tur == tur && k.Durum == durum);
                bool ram = Var("RAM", "guncel") || Var("RAM", "kontrol"), coz = Var("ÇÖZGER", "guncel") || Var("ÇÖZGER", "kontrol");
                if (ram && coz) continue;
                string eksik = !ram && !coz ? "ikisi" : !ram ? "RAM" : "ÇÖZGER";
                var eskiler = new[] { "RAM", "ÇÖZGER" }.Where(t => (t == "RAM" ? !ram : !coz) && Var(t, "eski")).ToList();
                l.Add(new RKayit
                {
                    Id = "liste:" + o.tc, Durum = "liste", Tur = "", Alt = "", Eksik = eksik, Ad = o.ad, Tc = o.tc, No = o.no, Tarih = "", Bitis = "", Dosya = "", Eklendi = "", Gonderen = "",
                    Neden = eskiler.Count > 0 ? string.Join(" ve ", eskiler) + " raporunun süresi dolmuş (Eskiler'de)" : "", Metin = "", Egitim = o.egitim,
                    Benzer = RaporIstemci.BenzerRapor(o.tc, o.ad, sahipsiz.Where(k => k.Tur == "RAM" ? !ram : k.Tur == "ÇÖZGER" ? !coz : false)),
                });
            }
            return l;
        }

        /// <summary>Toplamı tutan özet: listedeki öğrenci = raporu olan + eksik (her tür için); listede olmayanların raporları ayrı.</summary>
        string EksikOzeti(List<RKayit> yoklar)
        {
            int n = d.Ogrenciler.Count;
            int ramYok = yoklar.Count(k => k.Eksik != "ÇÖZGER"), cozYok = yoklar.Count(k => k.Eksik != "RAM");
            var listeTc = new HashSet<string>(d.Ogrenciler.Select(o => o.tc));
            var listeAd = new HashSet<string>(d.Ogrenciler.Where(o => o.ad != "").Select(o => RaporIstemci.Katla(o.ad)));
            int disarida = d.Kayitlar.Count(k => k.Durum == "guncel" && !listeTc.Contains(k.Tc) && !(k.Ad != "" && listeAd.Contains(RaporIstemci.Katla(k.Ad))));
            return n + " öğrenci, RAM eksik " + ramYok + ", ÇÖZGER eksik " + cozYok + (disarida > 0 ? ", listede olmayan " + disarida + " rapor" : "");
        }

        /// <summary>Eksik satırı seçili alt filtreye uyar mı: "" tümü, "eski" süresi dolmuş (Eskiler'de), diğerleri eksik tür.</summary>
        static bool EksikUyar(RKayit k, string tur) => tur == "" || (tur == "eski" ? k.Neden != "" : tur == "benzer" ? k.Benzer != null : k.Eksik == tur || (tur != "ikisi" && k.Eksik == "ikisi"));

        void IceAktar(bool zip)
        {
            var kn = kanal;
            if (kn == null || d == null || !d.Yonetir) return;
            string yol;
            if (zip)
            {
                using (var sec = new OpenFileDialog { Filter = "ZIP dosyaları (*.zip)|*.zip" })
                {
                    if (sec.ShowDialog(FindForm()) != DialogResult.OK) return;
                    yol = sec.FileName;
                }
            }
            else
            {
                using (var sec = new KlasorSecici { Description = "PDF klasörünü seçin. Alt klasörler de taranır.", ShowNewFolderButton = false })
                {
                    if (sec.ShowDialog(FindForm()) != DialogResult.OK) return;
                    yol = sec.SelectedPath;
                }
            }

            const string baslik = "Eski raporları içe aktar";
            string ozetMetni = "";
            using (var f = new RaporAktarimForm(baslik))
            {
                f.Shown += async (s, e) =>
                {
                    try { ozetMetni = await Task.Run(() => PdfleriAktar(kn, yol, zip, f.Iptal.Token, (sira, toplam, metin) => f.BeginInvoke(new Action(() => f.Ilerle(sira, toplam, metin))))); }
                    catch (Exception ex) { ozetMetni = "Aktarım tamamlanamadı. " + ex.Message; }
                    f.Bitir();
                };
                f.ShowDialog(FindForm());
            }
            Yenile();
            MesajKutusu.Bilgi(FindForm(), baslik, ozetMetni);
        }

        static string PdfleriAktar(IRaporKanal kn, string yol, bool zip, CancellationToken iptal, Action<int, int, string> bildir)
        {
            const int sinir = 20 * 1024 * 1024;
            int islenen = 0, eklenen = 0, vardi = 0, kontrol = 0, atlanan = 0, hata = 0, buyuk = 0;
            string ilkHata = "";
            // ZIP açık kalır, yalnız sıradaki PDF belleğe alınır.
            using (var arsiv = zip ? ZipFile.OpenRead(yol) : null)
            {
                var dosyalar = new List<(string ad, long boyut, Func<Stream> ac)>();
                if (zip)
                {
                    foreach (var g in arsiv.Entries)
                    {
                        if (iptal.IsCancellationRequested) break;
                        if (g.Name.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase)) dosyalar.Add((g.Name, g.Length, g.Open));
                    }
                }
                else
                {
                    foreach (var dosya in new DirectoryInfo(yol).EnumerateFiles("*.pdf", SearchOption.AllDirectories))
                    {
                        if (iptal.IsCancellationRequested) break;
                        if (dosya.Extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)) dosyalar.Add((dosya.Name, dosya.Length, dosya.OpenRead));
                    }
                }
                // Yalnız sıfır olmayan sonuçlar yazılır
                string Sayilar() => string.Join(", ", new[] { (eklenen, "eklendi"), (vardi, "zaten vardı"), (kontrol, "bakılacak"), (hata, "okunamadı"), (atlanan, "rapor değil"), (buyuk, "20 MB'tan büyük") }
                    .Where(x => x.Item1 > 0).Select(x => x.Item1 + " " + x.Item2));

                foreach (var dosya in dosyalar)
                {
                    if (iptal.IsCancellationRequested) break;
                    bildir(islenen + 1, dosyalar.Count, Sayilar());
                    if (dosya.boyut > sinir) { buyuk++; islenen++; continue; }
                    try
                    {
                        var veri = new byte[(int)dosya.boyut];
                        using (var akis = dosya.ac())
                        {
                            int n = 0;
                            while (n < veri.Length)
                            {
                                int okunan = akis.Read(veri, n, veri.Length - n);
                                if (okunan == 0) throw new EndOfStreamException("PDF eksik.");
                                n += okunan;
                            }
                            if (akis.ReadByte() != -1) throw new InvalidDataException("PDF boyutu değişti.");
                        }
                        if (iptal.IsCancellationRequested) break;
                        var c = kn.Gonder(new Mesaj("RAPOR_ICE_AKTAR") { ["ad"] = dosya.ad, ["kullanici"] = Environment.UserName, Veri = veri }, 120000);
                        switch (c["sonuc"])
                        {
                            case "eklendi": eklenen++; break;
                            case "vardi": vardi++; break;
                            case "kontrol": kontrol++; break;
                            case "atlandi": atlanan++; break;
                            default: throw new InvalidDataException(c["aciklama"]);
                        }
                    }
                    catch (Exception ex)
                    {
                        hata++;
                        if (ilkHata == "") ilkHata = "\r\nİlk hata (" + dosya.ad + ") " + ex.Message;
                    }
                    islenen++;
                }
                return (iptal.IsCancellationRequested ? "İçe aktarma durduruldu." : dosyalar.Count == 0 ? "PDF bulunamadı." : "İçe aktarma tamamlandı.") +
                    (islenen > 0 ? "\r\n" + islenen + " dosyaya bakıldı: " + Sayilar() + "." : "") + ilkHata;
            }
        }

        internal static string EksikMetin(RKayit k) => (k.Eksik == "ikisi" ? "RAM ve ÇÖZGER raporu yok" : k.Eksik + " raporu yok") +
            (k.Benzer != null ? " · arşivde benzer: " + k.Benzer.Ad + " (" + k.Benzer.Tur + ")" : "") + (k.Neden != "" ? " · " + k.Neden : "");

        /// <summary>Öğrenci listesini yapıştırma penceresi (panelde ve "Yönet" izinli bilgisayarlarda; Osman 1.9.8).</summary>
        void ListeYapistir()
        {
            var kn = kanal; if (kn == null || d == null) return;
            using (var f = new OgrenciListesiForm(kn, d.ListeSayisi, d.ListeZaman))
            {
                f.ShowDialog(FindForm());
                if (f.Sonuc != "") { Bilgi(f.Sonuc); kaydet?.Invoke("Raporlar: öğrenci listesi güncellendi", 1); Yenile(); }
            }
        }

        static string OgrenciAnahtari(RKayit k) => k.Tc != "" ? k.Tc : "AD:" + RaporIstemci.Katla(k.Ad);

        void OgrenciAc(RKayit k)
        {
            ogrenciTc = OgrenciAnahtari(k);
            Listele(); SatirSec(k.Id);
            tablo.Focus();
        }

        void OgrenciKapat() { ogrenciTc = ""; Listele(); tablo.Focus(); }

        /// <summary>Son işlemin sonucu alttaki satırda kısa süre yazar; hata daha uzun kalır.</summary>
        void Bilgi(string s, bool hata = false)
        {
            alt.Mesaj(s, hata); bilgiZaman.Stop(); bilgiZaman.Interval = hata ? 9000 : 4000; bilgiZaman.Start();
            if (Tema.KendiGorunur(geriAl)) Diz();
        }
        internal string OnizlemeAltYazi => alt.Yazan;

        /// <summary>Çift tık ve Enter: görünüme göre raporu açar, kontrol penceresini ya da veli bilgisini getirir.</summary>
        void VarsayilanIs(RKayit k) { if (k == null) return; if (filtre == "adres" && ogrenciTc == "") VeliDuzenle(k); else Ac(k); }

        AcilirMenu SatirMenusu(RKayit k)
        {
            var m = new AcilirMenu();
            bool yonetir = d != null && d.Yonetir; // yenileme başarısız olduysa d boş olabilir
            if (k.ListeSatiri)
            {
                if (k.Tc != "") m.Ekle("TC kimlik no kopyala", Ik.Kopyala, () => Kopyala(k.Tc, "TC kopyalandı: " + k.Tc));
                if (k.No != "") m.Ekle("Rapor no kopyala", Ik.Kopyala, () => Kopyala(k.No, "Rapor no kopyalandı: " + k.No));
                if (k.Benzer != null)
                {
                    m.Ayrac().Ekle("Benzer raporu aç (" + k.Benzer.Ad + ")", Ik.Goz, () => Ac(k.Benzer));
                    if (yonetir) m.Ekle("Bu öğrenciyle eşleştir", Ik.Tik, () => Eslestir(k));
                }
                return m;
            }
            if (k.Durum == "kontrol") { if (yonetir) m.Ekle("Kontrol et…", Ik.Duzenle, () => KontrolEt(k)); m.Ekle("Dosyayı aç", Ik.Goz, () => Ac(k, true)); }
            else
            {
                m.Ekle("Raporu aç", Ik.Goz, () => Ac(k)).Ekle("Yazdır…", Ik.Yazdir, () => Yazdir(k)).Ekle("Masaüstüne kaydet", Ik.Indir, () => Kaydet(k));
                if (ogrenciTc == "") m.Ekle("Öğrenci profili", Ik.Kisi, () => OgrenciAc(k));
                bool tcVar = k.Tc != "" && !k.Tc.StartsWith("AD:"), noVar = k.Tur == "RAM" && k.No != "";
                if (tcVar || noVar) m.Ayrac();
                if (tcVar) m.Ekle("TC kimlik no kopyala", Ik.Kopyala, () => Kopyala(k.Tc, "TC kopyalandı: " + k.Tc));
                if (noVar) m.Ekle("Rapor no kopyala", Ik.Kopyala, () => Kopyala(k.No, "Rapor no kopyalandı: " + k.No));
                if (yonetir && k.Isaret != "" && k.Durum == "guncel") m.Ayrac().Ekle("İncelendi olarak işaretle", Ik.Tik, () => Incelendi(k));
                if (yonetir && k.Durum != "kontrol" && k.Ad != "") m.Ayrac().Ekle("Veli bilgisi…", Ik.Kisi, () => VeliDuzenle(k));
                if (yonetir) m.Ayrac().Ekle("Raporu düzelt…", Ik.Duzenle, () => KontrolEt(k)).Ekle("Arşivden kaldır…", Ik.Sil, () => Kaldir(k), true);
            }
            return m;
        }

        void KanalYok() => Bilgi("Rapor bilgisayarına ulaşılamıyor; açılınca yeniden deneyin", true);
        void Kopyala(string s, string mesaj) { try { Clipboard.SetText(s); Bilgi(mesaj); } catch (Exception ex) { Bilgi("Kopyalanamadı: " + ex.Message, true); } }

        void Ac(RKayit k, bool dosya = false)
        {
            if (k.ListeSatiri) { Bilgi(k.Ad + ": " + EksikMetin(k)); return; }
            if (k.Durum == "kontrol" && !dosya) { if (d != null && d.Yonetir) KontrolEt(k); else Ac(k, true); return; }
            var kn = kanal; if (kn == null) { KanalYok(); return; }
            Bilgi("Açılıyor: " + k.Ad + "…");
            Task.Run(() =>
            {
                try { RaporIstemci.Ac(kn, k, k.Durum == "kontrol" ? "kontrol" : "ac"); Ui(() => Bilgi("Açıldı: " + k.Ad + ", " + k.Tur)); }
                catch (Exception ex) { Ui(() => Bilgi("Açılamadı: " + ex.Message, true)); }
            });
        }

        void Yazdir(RKayit k)
        {
            var kn = kanal; if (kn == null) { KanalYok(); return; }
            string yazici; try { yazici = Ajan.Yazdirici.YaziciBul(); } catch { yazici = "varsayılan yazıcı"; }
            if (MK.Sor(TopLevelControl ?? FindForm(), "Yazdırılsın mı?", k.Ad + ", " + k.TurTam + " raporu " + yazici + " yazıcısına gönderilir (sayfaya sığdırılarak).", "Yazdır") != true) return;
            Bilgi("Yazıcıya gönderiliyor: " + k.Ad + "…");
            Task.Run(() =>
            {
                string h;
                try { h = RaporIstemci.Yazdir(kn, k); } catch (Exception ex) { h = ex.Message; }
                Ui(() => Bilgi(h == null ? "Yazıcıya gönderildi: " + k.Ad + ", " + k.Tur : "Yazdırılamadı: " + h, h != null));
            });
        }

        void Kaydet(RKayit k)
        {
            var kn = kanal; if (kn == null) { KanalYok(); return; }
            Bilgi("Masaüstüne kaydediliyor: " + k.Ad + "…");
            Task.Run(() =>
            {
                try { var ad = RaporIstemci.MasaustuneKaydet(kn, k); Ui(() => Bilgi("Masaüstüne kaydedildi: " + ad)); }
                catch (Exception ex) { Ui(() => Bilgi("Kaydedilemedi: " + ex.Message, true)); }
            });
        }

        void KontrolEt(RKayit k)
        {
            if (kanal == null || d == null || !d.Yonetir) return;
            // Öğrenci listesindekiler de önerilir (hiç raporu olmayan öğrenci de çıksın; Osman 1.9.9); listedeki yazım önce gelir
            var adlar = d.Ogrenciler.Select(o => (o.ad, o.tc))
                .Concat(d.Kayitlar.Where(x => x.Durum == "guncel" || x.Durum == "eski").Select(x => (x.Ad, x.Tc)))
                .Where(x => !string.IsNullOrWhiteSpace(x.Item1)).Distinct().ToList();
            var bekleyen = tablo.Items.Cast<RKayit>().Where(x => x.Durum == "kontrol").ToList();
            int yer = bekleyen.FindIndex(x => x.Id == k.Id);
            var sonraki = k.Durum != "kontrol" || yer < 0 || bekleyen.Count < 2 ? null : bekleyen[(yer + 1) % bekleyen.Count];
            bool devam = false;
            using (var f = new RaporKontrolForm(kanal, k, adlar, sonraki != null))
                if (f.ShowDialog(TopLevelControl ?? FindForm()) == DialogResult.OK)
                {
                    kaydet?.Invoke(f.Sonuc, 1); Bilgi(f.Sonuc.Replace("Raporlar: ", ""));
                    // "Rapor değil" denildiyse kısa süre "Geri al" (dosya atlananlarda durur, kontrole geri alınır)
                    if (f.YokSayildi) { geriAlId = k.Id; geriAl.Visible = true; Diz(); geriAlZaman.Stop(); geriAlZaman.Start(); }
                    k.Durum = "guncel"; devam = f.Sonraki; // yeni durum gelene kadar yeniden önerilmesin
                    Yenile();
                }
            if (devam) { SatirSec(sonraki.Id); KontrolEt(sonraki); }
        }

        void Kaldir(RKayit k)
        {
            if (MK.Sor(TopLevelControl ?? FindForm(), "Arşivden kaldırılsın mı?", k.Ad + ", " + k.TurTam + " arşivden çıkarılır. Dosya, rapor bilgisayarında silinenler klasöründe saklanır.", "Kaldır", true) != true) return;
            var kn = kanal; if (kn == null) { KanalYok(); return; }
            Bilgi("Kaldırılıyor: " + k.Ad + "…");
            Task.Run(() =>
            {
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_KALDIR") { ["id"] = k.Id, ["kullanici"] = Environment.UserName }, 15000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    kaydet?.Invoke("Raporlar: " + k.Ad + ", " + k.Tur + " arşivden kaldırıldı", 0);
                    Ui(() => Bilgi("Arşivden kaldırıldı: " + k.Ad));
                }
                catch (Exception ex) { Ui(() => Bilgi("Kaldırılamadı: " + ex.Message, true)); }
                Ui(Yenile);
            });
        }

        readonly Timer geriAlZaman = new Timer { Interval = 15000 };

        void YokSayGeriAl()
        {
            var kn = kanal; var id = geriAlId; if (kn == null || id == "") return;
            geriAl.Visible = false; geriAlZaman.Stop(); Diz();
            Bilgi("Geri alınıyor…");
            Task.Run(() =>
            {
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_ATLANAN") { ["id"] = id, ["islem"] = "kontrol", ["kullanici"] = Environment.UserName }, 15000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    Ui(() => Bilgi("Geri alındı: dosya yeniden kontrol bekliyor"));
                }
                catch (Exception ex) { Ui(() => Bilgi("Geri alınamadı: " + ex.Message, true)); }
                Ui(Yenile);
            });
        }

        /// <summary>Eksik görünen öğrenciyle benzer raporu eşleştirir: raporun adı ve TC'si listedekiyle düzeltilir (dosya adı da), diğer bilgiler aynı kalır.</summary>
        void Eslestir(RKayit o)
        {
            var b = o.Benzer; var kn = kanal; if (b == null || kn == null) return;
            bool tcFark = b.Tc != "" && !b.Tc.StartsWith("AD:") && b.Tc != o.Tc;
            if (MK.Sor(FindForm(), "Bu rapor " + o.Ad + " ile eşleştirilsin mi?",
                    b.Ad + " · " + b.TurTam + (tcFark ? " · TC " + b.Tc : "") + " raporunun adı \"" + o.Ad + "\", TC'si " + o.Tc + " olarak düzeltilir. Tarihler ve rapor no aynı kalır; dosya adı da düzelir.", "Eşleştir") != true) return;
            Bilgi("Eşleştiriliyor…");
            Task.Run(() =>
            {
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_KARAR")
                    {
                        ["id"] = b.Id, ["islem"] = "kaydet", ["kullanici"] = Environment.UserName, ["tur"] = b.Tur, ["ad"] = o.Ad, ["tc"] = o.Tc,
                        ["alt"] = b.Tur == "RAM" ? b.Alt ?? "" : "", ["no"] = b.No ?? "", ["tarih"] = b.Tarih ?? "", ["bitis"] = b.Surekli ? "" : b.Bitis ?? "", ["surekli"] = b.Surekli ? "1" : "0",
                    }, 30000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    Ui(() => { Bilgi("Eşleştirildi: " + o.Ad + ", " + b.Tur); kaydet?.Invoke("Raporlar: " + b.Ad + " raporu listedeki " + o.Ad + " ile eşleştirildi", 1); });
                }
                catch (Exception ex) { Ui(() => Bilgi("Eşleştirilemedi: " + ex.Message, true)); }
                Ui(Yenile);
            });
        }

        // ------------------------------------------------------------------ Veli bilgisi (yalnız arşiv bilgisayarında durur; burada yalnız gösterilir)
        readonly Dictionary<string, (string ad, string tel, string adres, bool elle)> veliOnbellek = new Dictionary<string, (string, string, string, bool)>();
        readonly HashSet<string> veliSoruluyor = new HashSet<string>();

        void VeliAl(RKayit k)
        {
            var kn = kanal; if (kn == null || k == null || d?.Yonetir != true) return;
            string a = k.VeliAnahtari;
            if (veliOnbellek.TryGetValue(a, out var v)) { denetci.VeliAyarla(a, v.ad, v.tel, v.adres, v.elle, ""); return; }
            if (!veliSoruluyor.Add(a)) return;
            string tc = k.Tc, ad = k.Ad;
            Task.Run(() =>
            {
                string hata = ""; (string ad, string tel, string adres, bool elle) r = ("", "", "", false);
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_VELI") { ["tc"] = tc.StartsWith("AD:") ? "" : tc, ["ad"] = ad }, 15000);
                    if (!c.Tamam) hata = c["aciklama"].Contains("Bilinmeyen") ? "arşiv bilgisayarındaki Sem güncellenmeli" : c["aciklama"];
                    else r = (c["ad"], c["tel"], c["adres"], c["elle"] == "1");
                }
                catch (Exception ex) { hata = ex.Message; }
                Ui(() =>
                {
                    veliSoruluyor.Remove(a);
                    if (d?.Yonetir != true) return;
                    if (hata == "") veliOnbellek[a] = r; // hata olursa saklanmaz, yeniden açılınca sorulur
                    denetci.VeliAyarla(a, r.ad, r.tel, r.adres, r.elle, hata);
                    if (duzenlenecek?.VeliAnahtari == a)
                    {
                        var hedef = duzenlenecek;
                        duzenlenecek = null;
                        if (tablo.Secili?.Id != hedef.Id || tablo.Secili.VeliAnahtari != a) return;
                        if (hata == "") VeliDuzenle(tablo.Secili);
                        else Bilgi("Veli bilgisi alınamadı: " + hata, true);
                    }
                });
            });
        }

        readonly Dictionary<string, string> veliEksik = new Dictionary<string, string>(); bool veliEksikVar, veliEksikSoruluyor;
        int veliEksikSorgu;
        RKayit duzenlenecek;
        /// <summary>Adresi bilinmeyen öğrencilerin rapor kimlikleri (arşiv bilgisayarından).</summary>
        void VeliEksikAl(bool kayitSonrasi = false)
        {
            var kn = kanal; if (kn == null || d?.Yonetir != true || OnizlemeDurum != null || (veliEksikSoruluyor && !kayitSonrasi)) return;
            // Kayıttan önce başlamış sorgu geç dönerse eski listeyi geri getirmesin.
            int sorgu = ++veliEksikSorgu;
            veliEksikSoruluyor = true;
            Task.Run(() =>
            {
                string[] ids = null;
                try { var c = kn.Gonder(new Mesaj("RAPOR_VELI_EKSIK"), 20000); if (c.Tamam) ids = Encoding.UTF8.GetString(c.Veri ?? new byte[0]).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries); }
                catch { }
                Ui(() =>
                {
                    if (sorgu != veliEksikSorgu) return;
                    veliEksikSoruluyor = false;
                    if (d?.Yonetir != true) return;
                    if (ids == null) { if (filtre == "adres") Bilgi("Veli bilgisi eksik olanlar alınamadı", true); return; }
                    var yeni = new Dictionary<string, string>(); foreach (var i in ids) { var a = i.Split(new[] { '|' }, 2); yeni[a[0]] = a.Length > 1 ? a[1] : ""; }
                    if (veliEksikVar && yeni.Count == veliEksik.Count && yeni.All(x => veliEksik.TryGetValue(x.Key, out var v) && v == x.Value)) return; // değişmediyse liste yerinde durur
                    veliEksik.Clear(); foreach (var x in yeni) veliEksik[x.Key] = x.Value; veliEksikVar = true;
                    Listele();
                });
            });
        }

        void VeliDuzenle(RKayit k)
        {
            var kn = kanal; if (kn == null || k == null || d?.Yonetir != true) return;
            string a = k.VeliAnahtari;
            // Henüz alınmadıysa önce arşivden al (boş form açılıp üzerine yazılmasın)
            duzenlenecek = null;
            if (!veliOnbellek.TryGetValue(a, out var v)) { duzenlenecek = k; VeliAl(k); Bilgi("Veli bilgisi alınıyor…"); return; }
            bool adresModu = filtre == "adres";
            int sira = tablo.SelectedIndex;
            var sonraki = adresModu && sira >= 0 && sira + 1 < tablo.Items.Count ? (RKayit)tablo.Items[sira + 1] : null;
            string gec; bool tamam;
            // Raporu görerek yazmak için rapor solda: adres kontrolünde (RAM raporu) her zaman, diğer yerde de rapor dosyası varsa
            using (var f = new VeliForm(kn, k, v.ad ?? "", v.tel ?? "", v.adres ?? "", sonraki?.Ad ?? ""))
            {
                string tc = k.Tc.StartsWith("AD:") ? "" : k.Tc, ad = k.Ad;
                f.KaydetIs = (veli, tel, adres) =>
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_VELI_YAZ") { ["tc"] = tc, ["ad"] = ad, ["veli"] = veli, ["tel"] = tel, ["adres"] = adres, ["kullanici"] = Environment.UserName }, 15000);
                    return c.Tamam ? "" : c["aciklama"];
                };
                if (f.ShowDialog(TopLevelControl ?? FindForm()) != DialogResult.OK || d?.Yonetir != true) return;
                string tel2 = Sem.Mantik.Bicim.Telefon(f.Tel), adres2 = Sem.Mantik.Bicim.Adres(f.Adres);
                veliOnbellek[a] = (Rapor.RaporOkuyucu.AdDuzelt(f.VeliAd), tel2, adres2, true);
                Bilgi("Veli bilgisi kaydedildi: " + ad);
                denetci.VeliAyarla(a, veliOnbellek[a].ad, tel2, adres2, true, "");
                gec = f.Sonraki ? sonraki?.Id : null; tamam = f.Adres != "" && f.Tel != "";
            }
            VeliListesiniYenile(a, tamam, gec);
        }

        void VeliListesiniYenile(string anahtar, bool tamam, string sonrakiId)
        {
            // Başarılı kayıtta ağ yanıtını beklemeden sayacı ve satırı güncelle.
            // Düzenlenen rapor ile listelenen en yeni RAM raporu farklı olabilir.
            if (tamam && veliEksik.Count > 0)
            {
                int once = veliEksik.Count;
                foreach (var rapor in d.Kayitlar)
                    if (veliEksik.ContainsKey(rapor.Id) && rapor.VeliAnahtari == anahtar) veliEksik.Remove(rapor.Id);
                if (veliEksik.Count != once) Listele();
            }
            VeliEksikAl(kayitSonrasi: true);
            if (sonrakiId == null || filtre != "adres" || ogrenciTc != "") return;
            for (int i = 0; i < tablo.Items.Count; i++)
                if (((RKayit)tablo.Items[i]).Id == sonrakiId)
                {
                    tablo.SelectedIndex = i;
                    VeliDuzenle(tablo.Secili);
                    break;
                }
        }

        void Incelendi(RKayit k)
        {
            var kn = kanal; if (kn == null) { KanalYok(); return; }
            Bilgi("Kaydediliyor…");
            Task.Run(() =>
            {
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_KARAR") { ["id"] = k.Id, ["islem"] = "tamam", ["ad"] = k.Ad, ["kullanici"] = Environment.UserName }, 15000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    Ui(() => Bilgi("İncelendi: " + k.Ad + ", " + k.Tur));
                }
                catch (Exception ex) { Ui(() => Bilgi("Kaydedilemedi: " + ex.Message, true)); }
                Ui(Yenile);
            });
        }

        void AtlananlariAc()
        {
            if (kanal == null || d == null || !d.Yonetir) return;
            using (var f = new RaporAtlananForm(kanal, d, kaydet)) f.ShowDialog(TopLevelControl ?? FindForm());
            Yenile();
        }

        /// <summary>Yenileme listesi: süresi dolmuş, bu ay ve sonraki iki ay dolacak, süresi bilinmeyen raporlar; tarayıcıda yazdırılır.</summary>
        void AylikListe()
        {
            if (d == null) return;
            var guncel = d.Kayitlar.Where(k => (k.Durum == "guncel" || k.YenisiGelmedi) && !k.Surekli && (filtre != "sure" || sureTur == "" || k.Tur == sureTur)).ToList();
            var baslikEk = filtre == "sure" && sureTur != "" ? ", " + sureTur : "";
            var ayBasi = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            string H(string x) => System.Net.WebUtility.HtmlEncode(x ?? "");
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"tr\"><head><meta charset=\"utf-8\"><title>Rapor yenileme listesi</title><style>body{font-family:Segoe UI,Arial;font-size:12px;margin:24px}h1{font-size:18px}h2{font-size:14px;margin:18px 0 6px}" +
                      "table{border-collapse:collapse;width:100%}td,th{border:1px solid #bbb;padding:4px 6px;text-align:left}th{background:#eee}.k{color:#b00}</style></head><body>");
            sb.Append("<h1>Rapor yenileme listesi" + H(baslikEk) + "</h1><div>" + H(DateTime.Now.ToString("d MMMM yyyy HH:mm", Tr)) + "</div>");
            void Bolum(string baslik, IEnumerable<RKayit> l)
            {
                var x = l.OrderBy(k => k.SonGun ?? DateTime.MaxValue).ThenBy(k => k.Ad, StringComparer.Create(Tr, true)).ToList();
                if (x.Count == 0) return;
                sb.Append("<h2>" + H(baslik) + " (" + x.Count + ")</h2><table><tr><th>Ad soyad</th><th>Tür</th><th>Rapor tarihi</th><th>Bitiş / yenileme</th><th>Rapor no</th><th>TC</th><th>Eğitim türü</th></tr>");
                foreach (var k in x)
                    sb.Append("<tr><td>" + H(k.Ad) + "</td><td>" + H(k.TurTam) + "</td><td>" + H(RaporIstemci.Tarih(k.Tarih)) + "</td><td" + (k.GunKaldi < 0 ? " class=k" : "") + ">" +
                              H(k.SonGun?.ToString("dd.MM.yyyy") ?? "bilinmiyor") + "</td><td>" + H(k.Tur == "RAM" ? k.No : "") + "</td><td>" + H(k.Tc) + "</td><td>" + H(k.Egitim) + "</td></tr>");
                sb.Append("</table>");
            }
            Bolum("Süresi dolmuş", guncel.Where(k => k.SonGun < DateTime.Today));
            for (int i = 0; i < 3; i++)
            {
                var a = ayBasi.AddMonths(i);
                Bolum(a.ToString("MMMM yyyy", Tr) + " içinde dolacak", guncel.Where(k => k.SonGun >= DateTime.Today && k.SonGun >= a && k.SonGun < a.AddMonths(1)));
            }
            Bolum("Süresi bilinmeyen (raporu açıp bakın)", guncel.Where(k => k.SureBilinmiyor));
            sb.Append("<script>window.onload=function(){window.print();}</script></body></html>");
            try
            {
                var klasor = Path.Combine(Path.GetTempPath(), "Sem Raporlar");
                Directory.CreateDirectory(klasor);
                var yol = Path.Combine(klasor, "Yenileme listesi " + DateTime.Now.ToString("yyyy-MM-dd HHmm") + ".html");
                File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(true));
                Process.Start(new ProcessStartInfo(yol) { UseShellExecute = true });
                Bilgi("Yenileme listesi tarayıcıda açıldı");
            }
            catch (Exception ex) { Bilgi("Liste açılamadı: " + ex.Message, true); }
        }

        void KlasoruAc()
        {
            if (!(kanal is PanelKanali pk) || d == null) return;
            var yol = d.Klasor;
            try { Process.Start("explorer.exe", "\"" + yol + "\""); }
            catch (Exception ex) { MK.Bilgi(TopLevelControl ?? FindForm(), "Klasör açılamadı", yol + "\n" + ex.Message, true); }
        }

        public RDurum Durum => d;
        public IRaporKanal Kanal => kanal;

        /// <summary>Önizleme (Onizleme.cs): ağa sormadan bu sahte durum gösterilir.</summary>
        internal static RDurum OnizlemeDurum;
        class OnizlemeKanali : IRaporKanal { public Mesaj Gonder(Mesaj m, int zaman) => throw new Exception("önizleme"); public string Ad => "önizleme"; }
        internal void OnizlemeSec(string id, string filtreKod = null)
        {
            if (d == null) { Diz(); Al(); }
            if (filtreKod != null) { filtre = filtreKod; foreach (var x in haplar) x.Secili = (string)x.Tag == filtre; Listele(); }
            for (int i = 0; i < tablo.Items.Count; i++) if (((RKayit)tablo.Items[i]).Id == id) tablo.SelectedIndex = i;
            DenetciGoster();
        }
        internal void OnizlemeAdresEksik(params string[] ids)
        {
            if (d == null) { Diz(); Al(); }
            veliEksik.Clear(); foreach (var i in ids) { var a = i.Split(new[] { '|' }, 2); veliEksik[a[0]] = a.Length > 1 ? a[1] : ""; } veliEksikVar = true;
            filtre = "adres"; foreach (var x in haplar) x.Secili = (string)x.Tag == filtre; Listele();
        }
        internal RaporTablosu OnizlemeTablo => tablo;
        internal RaporDenetci OnizlemeDenetci => denetci;
        internal List<Hap> OnizlemeSekmeler => haplar.Where(h => Tema.KendiGorunur(h)).ToList();
        internal AcilirMenu OnizlemeIslemMenusu() => IslemMenusu();
        internal AcilirMenu OnizlemeSatirMenusu() => SatirMenusu(tablo.Secili);
        internal void OnizlemeDurumGeldi(RDurum yeni, string hata, bool ret) => DurumGeldi(yeni, hata, ret);
        internal void OnizlemeKanalYok() { kanal = null; UstCiz(); BosYaz(); Diz(); }
        internal void OnizlemeSira(int sutun, bool ters) { if (d == null) { Diz(); Al(); } tbas.SiraSutun = sutun; tbas.SiraTers = ters; tbas.Invalidate(); Listele(); }
        internal void OnizlemeVeli(string ad, string tel, string adres, bool elle = false)
        {
            var k = tablo.Secili; if (k == null) return;
            veliOnbellek[k.VeliAnahtari] = (ad, tel, adres, elle);
            denetci.VeliAc();
        }
        internal void OnizlemeFoto(Image img) => denetci.FotoAyarla(denetci.FotoAnahtar, img);
        internal void OnizlemeProfilAltaKaydir()
        {
            var panel = (Panel)denetci.Parent;
            panel.PerformLayout();
            panel.AutoScrollPosition = new Point(0, denetci.Height);
            if (denetci.Top >= 0 || denetci.Bottom != panel.ClientSize.Height)
                throw new InvalidOperationException("Profilin sonuna kaydırılamadı.");
        }
        internal void OnizlemeOgrenci(string id) { if (d == null) { Diz(); Al(); } var k = d.Kayitlar.First(x => x.Id == id); OgrenciAc(k); OnizlemeSec(id); }
    }

    // ================================================================== Panel sayfası (Merkez > Raporlar)
    class RaporlarForm : ModernForm
    {
        /// <summary>Öğrenci profilinden Polis Vakfı sayfasına geçiş (ana pencere bağlar).</summary>
        public Action<string> PolisAc;
        readonly RaporGorunumu gor;
        internal RaporGorunumu Gorunum => gor;
        public RaporlarForm(List<Pc> pcler, YonetimAyar ayarlar, Action<string, int> kaydet) : base("Raporlar", 880, 580)
        {
            SabitBoyut = true;
            RaporGorunumu g2 = null;
            gor = g2 = new RaporGorunumu(() =>
            {
                var h = RaporIstemci.Bul(pcler, ayarlar.RaporPc);
                if (h != null) return new PanelKanali(h);
                return ayarlar.RaporPc != "" && RaporIstemci.YedekPc(pcler, ayarlar) is Pc y ? new YedekKanali(y) : (IRaporKanal)null;
            }, true, () =>
            {
                var h = RaporIstemci.Bul(pcler, ayarlar.RaporPc); var onceki = ayarlar.RaporPc;
                using (var f = new RaporKurulumForm(pcler, ayarlar, h, g2.Durum, kaydet)) f.ShowDialog(Sahip);
                if (!string.Equals(onceki, ayarlar.RaporPc, StringComparison.OrdinalIgnoreCase)) g2.BastanAl(); else g2.Yenile();
            }, kaydet)
            {
                Dock = DockStyle.Fill,
                KanalYokMetni = () => ayarlar.RaporPc == ""
                    ? ("Rapor arşivi kurulmadı", "Telegram grubuna atılan raporları kendiliğinden klasörler.", true)
                    : RaporIstemci.YedekPc(pcler, ayarlar) is Pc y
                        ? ("Rapor bilgisayarı kapalı", (pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporPc, StringComparison.OrdinalIgnoreCase))?.Baslik ?? ayarlar.RaporPc) + " açılınca raporlar burada görünür. Arızalıysa arşiv " + y.Baslik + " bilgisayarındaki yedekten kurulabilir.", true)
                        : ("Rapor bilgisayarı kapalı", (pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporPc, StringComparison.OrdinalIgnoreCase))?.Baslik ?? ayarlar.RaporPc) + " açıldığında raporlar burada görünür. Bu arada gruba atılanlar kaybolmaz.", false),
                KurYazisi = () => ayarlar.RaporPc != "" ? "Yedekten kur" : "Kur",
                Kurulu = () => ayarlar.RaporPc != "",
                PolisBul = PolisVakfiForm.OgrenciAdi,
                PolisAc = ad => PolisAc?.Invoke(ad),
            };
            Icerik.Controls.Add(gor);
        }
        protected override bool ProcessCmdKey(ref Message m, Keys k) => gor.AraKisayolu(k) || base.ProcessCmdKey(ref m, k);
    }

    // ================================================================== "Sem Raporlar" penceresi (masaüstü kısayolu)
    /// <summary>İzin verilen bilgisayarlarda: arama, açma, kaydetme; "Yönet" izniyle onay, düzeltme, kaldırma. Yönetim paneline erişim yok.</summary>
    class RaporPenceresi : ModernForm
    {
        internal readonly RaporGorunumu Gorunum;
        public RaporPenceresi(EventWaitHandle goster, IRaporKanal kanal0 = null) : base(null, 960, 600)
        {
            SabitBoyut = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            Text = "Sem Raporlar"; MinimumSize = Tema.S(620, 420);
            var kanal = kanal0 ?? new PencereKanali();
            var gor = Gorunum = new RaporGorunumu(() => kanal, false, null, null)
            {
                Dock = DockStyle.Fill,
                KanalYokMetni = () => ("Rapor bilgisayarına ulaşılamadı", "", false),
            };
            // Başlık şeridi yok: görünüm kendi üst satırını (başlık, arama) çizer; sağ üstte küçült / kapat
            // İçerik üst köşelerdeki yayı örtmesin. Profilin kaydırma yüksekliği aynı kalır.
            int pay = Tema.S(4);
            CamBoyu = Tema.S(Olcu.AracCubugu + 4);
            Icerik.Anchor = AnchorStyles.None;
            Icerik.SetBounds(pay, pay, ClientSize.Width - 2 * pay, ClientSize.Height - Tema.S(14));
            Icerik.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            var kucult = new Buton("", Ik.Kucult, ButonTuru.Sade) { Size = Tema.S(28, 28), Anchor = AnchorStyles.Top | AnchorStyles.Right, TabStop = false };
            kucult.Click += (s, e) => WindowState = FormWindowState.Minimized;
            KapatDugmesi.Top = pay + (Tema.S(Olcu.AracCubugu) - KapatDugmesi.Height) / 2;
            kucult.Location = new Point(KapatDugmesi.Left - kucult.Width - Tema.S(4), KapatDugmesi.Top);
            Controls.Add(kucult); kucult.BringToFront();
            gor.SagBosluk = Icerik.Right - kucult.Left + Tema.S(12);
            gor.UstTasi(Tasi);
            Icerik.Controls.Add(gor);
            Shown += (s, e) => gor.AraKutusu.Focus();
            if (goster != null)
                new Thread(() => { try { while (goster.WaitOne()) BeginInvoke((Action)(() => { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); })); } catch { } }) { IsBackground = true }.Start();
        }

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != 0x84 || !IsHandleCreated) return; // WM_NCHITTEST: kenardan boyutlandırma
            long lp = m.LParam.ToInt64();
            m.Result = (IntPtr)Tema.KenarBul(this, new Point((short)(lp & 0xFFFF), (short)((lp >> 16) & 0xFFFF)), m.Result.ToInt32(), Tema.S(5));
        }
    }


    // ================================================================== Rapor sayfası (kontrol, veli, atlananlar)
    /// <summary>
    /// Raporun sayfaları, formun yanında (kontrol / atlanan dosyalar): açmadan okunur, bilgiler bakarak yazılır.
    /// Windows'un PDF çizicisiyle (Windows.Data.Pdf) en çok 6 sayfa, düşük çözünürlükte; tekerlekle kaydırılır, çift tıkla dosya açılır.
    /// </summary>
    class RaporOnizleme : Control
    {
        readonly List<Image> sayfalar = new List<Image>();
        string durum = "", ozet = ""; int yukleme;
        /// <summary>Dosya alınırken gösterilen ikinci satır.</summary>
        public string Bekleme = "Rapor bilgisayarından alınıyor";
        /// <summary>Gösterilecek dosya yok: boş zemin ve nedeni.</summary>
        public void Bos(string neden) { ++yukleme; Temizle(); ozet = ""; durum = neden; Invalidate(); }
        public event EventHandler Ac;
        public RaporOnizleme()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Renk.Alan; TabStop = false; AccessibleName = "Rapor sayfası";
        }

        /// <summary>Dosyayı arka planda alıp sayfalarını çizer. al: (ad, veri) döndürür; metin: dosya yoksa gösterilecek ilk satırlar.</summary>
        public void Yukle(Func<(string ad, byte[] veri)> al, string metin = "")
        {
            int bu = ++yukleme; Temizle(); ozet = metin ?? ""; durum = "Önizleme hazırlanıyor…"; Invalidate();
            if (al == null) { durum = ozet != "" ? "" : "Bu dosyanın kopyası saklanmamış"; Invalidate(); return; }
            Task.Run(() =>
            {
                List<Image> l = null; string h = "";
                try
                {
                    var (ad, veri) = al();
                    var dir = Path.Combine(Path.GetTempPath(), "Sem Raporlar"); Directory.CreateDirectory(dir);
                    var yol = Path.Combine(dir, "onizleme-" + Guid.NewGuid().ToString("N") + Path.GetExtension(ad ?? ".pdf"));
                    File.WriteAllBytes(yol, veri);
                    try
                    {
                        var uz = Path.GetExtension(yol).ToLowerInvariant();
                        if (uz == ".pdf") l = Ajan.Yazdirici.PdfSayfalari(yol, 2000, 6);
                        else using (var ms = new MemoryStream(veri)) using (var kaynak = Image.FromStream(ms)) l = new List<Image> { new Bitmap(kaynak) };
                    }
                    finally { try { File.Delete(yol); } catch { } }
                }
                catch (Exception e) { h = e.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (bu != yukleme || IsDisposed) { if (l != null) foreach (var i in l) i.Dispose(); return; }
                        if (l != null) sayfalar.AddRange(l);
                        durum = l == null || l.Count == 0 ? "Önizleme gösterilemedi" + (h != "" ? " (" + h + ")" : "") + ". Çift tıklayınca dosya açılır." : "";
                        Invalidate();
                    }));
                }
                catch { if (l != null) foreach (var i in l) i.Dispose(); }
            });
        }

        /// <summary>Önizleme (geliştirme) için hazır sayfa resmi.</summary>
        internal void Goster(Image sayfa) { Temizle(); sayfalar.Add(sayfa); durum = ""; Invalidate(); }
        internal void OnizlemeYakinlastir(float zz, float x, float y) { z = zz; vx = x; vy = y; Sinirla(); Invalidate(); }

        void Temizle() { foreach (var i in sayfalar) i.Dispose(); sayfalar.Clear(); z = 1f; vx = vy = 0; }
        protected override void Dispose(bool d) { if (d) Temizle(); base.Dispose(d); }

        // Yakınlaştırma (Osman 1.9.8): tekerlek imlecin olduğu yere yakınlaştırır / uzaklaştırır, basılı tutup sürükleyince kayar,
        // çift tık sığdırır (sığmışken dosyayı açar). İçerik koordinatı: genişliğe sığmış hali (z = 1); ekran = içerik * z - görünüm.
        float z = 1f, vx, vy; Point surukle; bool suruklen;
        float Toplam => sayfalar.Sum(i => (Width - Tema.S(24)) * i.Height / (float)i.Width + Tema.S(12)) + Tema.S(12);
        void Sinirla()
        {
            vx = Math.Max(0, Math.Min(vx, Math.Max(0, Width * z - Width)));
            vy = Math.Max(0, Math.Min(vy, Math.Max(0, Toplam * z - Height)));
        }
        protected override void OnMouseWheel(MouseEventArgs e)
        {
            if (sayfalar.Count == 0) return;
            float yeni = Math.Max(1f, Math.Min(6f, z * (e.Delta > 0 ? 1.25f : 0.8f)));
            if (Math.Abs(yeni - z) < 0.001f) { base.OnMouseWheel(e); return; }
            float cx = (e.X + vx) / z, cy = (e.Y + vy) / z; // imlecin altındaki nokta yerinde kalır
            z = yeni; vx = cx * z - e.X; vy = cy * z - e.Y; Sinirla(); Invalidate(); base.OnMouseWheel(e);
        }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            if (e.Button == MouseButtons.Left && sayfalar.Count > 0) { suruklen = true; surukle = e.Location; Cursor = Cursors.SizeAll; }
            base.OnMouseDown(e);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (suruklen) { vx -= e.X - surukle.X; vy -= e.Y - surukle.Y; surukle = e.Location; Sinirla(); Invalidate(); }
            else Cursor = sayfalar.Count > 0 ? Cursors.Hand : Cursors.Default;
            base.OnMouseMove(e);
        }
        protected override void OnMouseUp(MouseEventArgs e) { suruklen = false; Cursor = sayfalar.Count > 0 ? Cursors.Hand : Cursors.Default; base.OnMouseUp(e); }
        protected override void OnResize(EventArgs e) { Sinirla(); base.OnResize(e); }
        protected override void OnDoubleClick(EventArgs e)
        {
            if (z > 1.01f) { z = 1f; vx = vy = 0; Invalidate(); }
            else Ac?.Invoke(this, EventArgs.Empty);
            base.OnDoubleClick(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            using (var b = new SolidBrush(Renk.Alan)) g.FillRectangle(b, ClientRectangle);
            if (sayfalar.Count == 0)
            {
                if (ozet != "" && durum == "")
                {
                    var r = new RectangleF(Tema.S(20), Tema.S(20), Width - Tema.S(40), Height - Tema.S(40));
                    Tema.YaziCiz(g, "Dosyanın ilk satırları", Tema.YaziKalin(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(r.X, r.Y, r.Width, Tema.S(18)));
                    Tema.YaziCiz(g, ozet, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, new RectangleF(r.X, r.Y + Tema.S(26), r.Width, r.Height - Tema.S(26)), StringAlignment.Near, StringAlignment.Near, false);
                }
                else Tema.BosCiz(g, ClientRectangle, Ik.Belge, durum == "" ? "Önizleme yok" : durum.StartsWith("Önizleme hazırlanıyor") ? "Hazırlanıyor…" : "Önizleme yok", durum.StartsWith("Önizleme hazırlanıyor") ? Bekleme : durum);
                return;
            }
            float y = Tema.S(12), w = Width - Tema.S(24);
            g.InterpolationMode = z > 1.5f ? InterpolationMode.HighQualityBicubic : InterpolationMode.HighQualityBilinear;
            foreach (var i in sayfalar)
            {
                float h = w * i.Height / (float)i.Width;
                var r = new RectangleF(Tema.S(12) * z - vx, y * z - vy, w * z, h * z);
                if (r.Bottom > 0 && r.Y < Height)
                {
                    using (var p = new Pen(Color.FromArgb(28, 0, 0, 0))) g.DrawRectangle(p, r.X - 0.5f, r.Y - 0.5f, r.Width + 1, r.Height + 1);
                    g.DrawImage(i, r);
                }
                y += h + Tema.S(12);
            }
            // Yakınlaştırma oranı ve ipucu (sol altta küçük hap)
            var ip = z > 1.01f ? "%" + Math.Round(z * 100) + ", çift tık sığdırır" : "Tekerlek yakınlaştırır, sürükleyince kayar";
            var fi = Tema.Yazi(Tema.Pt.Ikincil);
            float iw = Tema.Olc(g, ip, fi) + Tema.S(16), ih = Tema.S(24);
            var ir = new RectangleF(Tema.S(10), Height - ih - Tema.S(10), iw, ih);
            Tema.Doldur(g, ir, Tema.S(4), Renk.Yuzey, Renk.CizgiKoyu);
            Tema.YaziCiz(g, ip, fi, Renk.Yazi2, ir, StringAlignment.Center);
            // İnce kaydırma göstergesi
            float top = Toplam * z;
            if (top > Height)
            {
                float oh = Math.Max(Tema.S(30), Height * Height / top), oy = (Height - oh) * vy / (top - Height);
                Tema.Doldur(g, new RectangleF(Width - Tema.S(6), oy + Tema.S(2), Tema.S(3), oh - Tema.S(4)), Tema.S(1.5f), Color.FromArgb(Renk.KoyuMu ? 150 : 90, Renk.KoyuMu ? Renk.Yazi2 : Color.Black));
            }
        }
    }

    // ================================================================== Kurulum ve ayarlar
    class RaporKurulumForm : ModernForm
    {
        readonly List<Pc> pcler; readonly YonetimAyar ayarlar; readonly Action<string, int> kaydet;
        Pc host; readonly RDurum d;
        readonly Panel govde;
        readonly Label adimYazi, durum;
        readonly Buton ileri, geri;
        Action ileriIs, geriIs;
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        public RaporKurulumForm(List<Pc> pcler, YonetimAyar ayarlar, Pc host, RDurum d, Action<string, int> kaydet) : base("Rapor arşivi", 480, 600)
        {
            SabitBoyut = true;
            this.pcler = pcler; this.ayarlar = ayarlar; this.host = host; this.d = d; this.kaydet = kaydet;
            int g = Icerik.Width;
            adimYazi = Yazi.Etiket("", Tema.Pt.Govde, true, Renk.Yazi); adimYazi.Location = new Point(0, 0);
            govde = new Panel { Location = new Point(0, Tema.S(28)), Size = new Size(g, Icerik.Height - Tema.S(28) - Tema.S(84)), BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.SetBounds(0, Icerik.Height - Tema.S(78), g, Tema.S(40)); durum.AutoEllipsis = true; durum.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            ileri = new Buton("İleri", "", ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
            geri = new Buton("Geri", Ik.Sol, ButonTuru.Sade) { Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
            ileri.Location = new Point(g - ileri.Width, Icerik.Height - ileri.Height); geri.Location = new Point(0, Icerik.Height - geri.Height);
            ileri.Click += (s, e) => ileriIs?.Invoke(); geri.Click += (s, e) => geriIs?.Invoke();
            Icerik.Controls.AddRange(new Control[] { adimYazi, govde, durum, ileri, geri });
            // Arşiv kuruluyken rapor bilgisayarına o an ulaşılamaması kurulumu asla baştan başlatmaz (yeni boş arşiv açılmasın)
            if (host == null && ayarlar.RaporPc != "" && RaporIstemci.YedekPc(pcler, ayarlar) != null) YedektenKurAdimi();
            else if (host == null && ayarlar.RaporPc != "") UlasilamiyorAdimi();
            else if (host != null && d == null) UlasilamiyorAdimi();
            else if (host != null && d.GirisVar && d.Acik) Yonet();
            else if (host != null) AnahtarAdimi();
            else BilgisayarAdimi();
        }

        void Ui(Action a) { try { if (!IsDisposed) BeginInvoke(a); } catch { } }
        string aktifAdim = "";
        /// <summary>Arşiv çalışıyor: adımlar tek tek ayar olarak açılır (sıra numarası yok, kaydedince kapanır).</summary>
        bool Kurulu => host != null && d != null && d.GirisVar && d.Acik;

        void Adim(string ust, string ileriYazi, Action ileriA, Action geriA, int sira = 0)
        {
            AltBaslik = sira > 0 && !Kurulu ? "Adım " + sira + " / 5" : "";
            foreach (Control c in govde.Controls.Cast<Control>().ToList()) { govde.Controls.Remove(c); c.Dispose(); }
            adimYazi.Text = ust; durum.Text = ""; durum.ForeColor = Renk.Yazi2; aktifAdim = ust;
            ileriIs = ileriA; geriIs = geriA;
            ileri.Visible = ileriA != null; ileri.Enabled = true;
            if (ileriA != null) { ileri.Text = ileriYazi; ileri.BoyutAyarla(); ileri.Width = Math.Max(ileri.Width, Tema.S(110)); ileri.Left = Icerik.Width - ileri.Width; }
            geri.Visible = geriA != null;
            // Düğmesi olmayan ayar listesi pencerenin altına kadar uzanır
            adimYazi.Visible = ust != "";
            int gu = ust == "" ? 0 : Tema.S(28); bool alt = ileriA != null || geriA != null;
            govde.SetBounds(0, gu, Icerik.Width, Icerik.Height - gu - (alt ? Tema.S(84) : 0));
            durum.Visible = alt || ust != "";
        }

        Label Metin(string s, ref int y, float boyut = Tema.Pt.Govde, Color? renk = null, int yuk = 0)
        {
            var l = Yazi.Etiket(s, boyut, false, renk ?? Renk.Yazi2, false);
            using (var gr = CreateGraphics()) yuk = yuk > 0 ? Tema.S(yuk) : (int)Math.Ceiling(gr.MeasureString(s, l.Font, govde.Width).Height) + Tema.S(6);
            l.SetBounds(0, y, govde.Width, yuk); govde.Controls.Add(l); y += yuk + Tema.S(6); return l;
        }

        Giris Kutu(string ipucu, ref int y, string metin = "", bool sifre = false)
        {
            var k = new Giris(sifre) { Ipucu = ipucu, Text = metin, Location = new Point(0, y), Width = govde.Width };
            govde.Controls.Add(k); y += Tema.S(52); return k;
        }

        /// <summary>Kaydırılan listeyi Sem'in ince kaydırma çubuğuyla gövdeye koyar (Windows'un kalın çubuğu görünmez).</summary>
        void Kaydirmali(Panel kutu)
        {
            var b = kutu.Bounds; var an = kutu.Anchor;
            kutu.Anchor = AnchorStyles.Top | AnchorStyles.Left;
            var dis = InceKaydirma.Sar(kutu);
            dis.Bounds = b; dis.Anchor = an;
            govde.Controls.Add(dis);
        }

        void Hata(string s) { durum.ForeColor = Renk.HataKoyu; durum.Text = s; ileri.Enabled = true; }
        void Bekle(string s) { durum.ForeColor = Renk.Yazi2; durum.Text = s; ileri.Enabled = false; }

        /// <summary>Komutu rapor bilgisayarına arka planda gönderir; sonucu arayüzde işler.</summary>
        void Gonder(Pc hedef, Mesaj m, int zaman, Action<Mesaj> tamam, Action olmadi = null)
        {
            Task.Run(() =>
            {
                Mesaj c = null; string h = ""; var adim = aktifAdim;
                try { c = Baglanti.Gonder(hedef.Ip, m, zaman); if (!c.Tamam) h = c["aciklama"].Contains("Bilinmeyen") ? hedef.Baslik + " bilgisayarındaki Sem güncellenmeli (1.9.0)." : c["aciklama"]; }
                catch (Exception ex) { h = ex.Message; }
                Ui(() => { if (adim != aktifAdim) return; /* kullanıcı başka adıma geçti */ if (h != "") { Hata(h); olmadi?.Invoke(); } else { ileri.Enabled = true; tamam(c); } });
            });
        }

        // ------------------------------------------------------------------ Yönet (kurulu)
        void Yonet()
        {
            Adim("", null, null, null);
            int y = 0;
            var kutu = new Panel { Location = new Point(0, 0), Size = new Size(govde.Width, govde.Height), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            void Bolum(string baslik)
            {
                if (y > 0) y += Tema.S(14);
                var b = Yazi.Bolum(baslik); b.Location = new Point(0, y); kutu.Controls.Add(b); y += Tema.S(22);
            }
            void Satir(string baslik, string alt, string ikon, Action a, Color? renk = null, string sag = "")
            {
                var s = new RaporSatiri(baslik, alt, sag) { Ikon = ikon, Nokta = renk ?? Color.Empty, Ok = true, Width = kutu.Width - Tema.S(18), Location = new Point(0, y) };
                s.Click += (o, e) => a(); kutu.Controls.Add(s); y += s.Height;
            }
            // Başka bilgisayarda durdurulmuş (daha önceki) arşiv varsa: ona geri dönülebilir (düzeltmeler orada)
            foreach (var (ep, n, son) in RaporIstemci.DurmusArsivler(pcler, host))
                Satir(ep.Baslik + " bilgisayarında eski arşiv var", n + " rapor, son eklenen " + RaporIstemci.KisaZaman(son) + ". Bu arşive geri dönülebilir.", Ik.Gecmis, () => GeriDonAdimi(ep), Renk.Turuncu);
            Bolum("Telegram");
            Satir("Hesap", d.Hesap != "" ? d.Hesap : "Giriş yapıldı", Ik.Kisi, AnahtarAdimi);
            Satir("Grup", d.Grup != "" ? d.Grup : "Seçilmedi", Ik.Kisiler, GrupAdimi, d.Grup == "" ? Renk.Turuncu : (Color?)null);
            Satir("Bağlantıyı kaldır", "Arşiv yerinde kalır, yeni raporlar alınmaz", Ik.Kopuk, Kaldir);
            Bolum("Erişim");
            int yon = ayarlar.RaporErisim.Count(x => x.Value == "yonet"), gor = ayarlar.RaporErisim.Count(x => x.Value == "gor");
            Satir("Kimler açabilir", yon + gor == 0 ? "Henüz hiçbir bilgisayar seçilmedi" : string.Join(", ", new[] { yon > 0 ? yon + " bilgisayar yönetir" : "", gor > 0 ? gor + " bilgisayar görüntüler" : "" }.Where(x => x != "")), Ik.Kilit, ErisimAdimi, yon + gor == 0 ? Renk.Turuncu : (Color?)null);
            Satir("Erişim kaydı", "Hangi raporu kim, ne zaman açtı, yazdırdı, kaydetti", Ik.Gecmis, ErisimKaydiAdimi);
            Bolum("Arşiv");
            Satir("Rapor bilgisayarı", host.Baslik + ", " + d.Klasor, Ik.Masaustu, TasimaAdimi);
            var yb = pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporYedek, StringComparison.OrdinalIgnoreCase));
            Satir("Yedek bilgisayarı", ayarlar.RaporYedek == "" ? "Seçilmedi, arşivin tek kopyası var" : (yb?.Baslik ?? ayarlar.RaporYedek) + (d.YedekHata != "" ? ": " + d.YedekHata : d.SonYedek != "" ? ", son yedek " + RaporIstemci.KisaZaman(d.SonYedek) : ", ilk yedek birkaç dakika içinde alınır"),
                Ik.Kopyala, YedekAdimi, ayarlar.RaporYedek == "" || d.YedekHata != "" ? Renk.Turuncu : (Color?)null);
            Satir("Öğrenci listesi", d.ListeSayisi > 0 ? d.ListeSayisi + " öğrenci, son güncelleme " + RaporIstemci.KisaZaman(d.ListeZaman) : "Yok. Eklenince raporu eksik öğrenciler görünür.", Ik.Liste, ListeAdimi);
            int atl = d.Atlananlar.Count(x => !x.YokSay);
            Satir("Atlanan dosyalar", atl > 0 ? "Bakılacak " + atl + " dosya var" : "Bakılacak dosya yok", Ik.Belge, () =>
            {
                using (var f = new RaporAtlananForm(new PanelKanali(host), d, kaydet)) f.ShowDialog(this);
            }, atl > 0 ? Renk.Turuncu : (Color?)null);
            int sorun = d.DenetimSorun.Count(x => x.id != "");
            Satir("Bütünlük denetimi", sorun > 0 ? sorun + " raporda sorun var, yedekten geri yüklenebilir" : d.SonDenetim == "" ? "Haftada bir, dosyalar yedekleriyle karşılaştırılır" : "Son denetim " + RaporIstemci.KisaZaman(d.SonDenetim) + ", sorun yok",
                Ik.TikDaire, DenetimAdimi, sorun > 0 ? Renk.Hata : (Color?)null);
        }

        // ------------------------------------------------------------------ Öğrenci listesi (yapıştır)
        void ListeAdimi()
        {
            OgrenciListesiGovdesi l = null;
            Adim("Öğrenci listesi", "Kaydet", () =>
            {
                if (!l.KisaListeOnayi(this)) return;
                l.Enabled = false; Bekle("Rapor bilgisayarına gönderiliyor…");
                Gonder(host, OgrenciListesiGovdesi.Mesaj(l.Metin), 60000, c =>
                {
                    kaydet?.Invoke("Raporlar: öğrenci listesi güncellendi (" + c["sayi"] + " öğrenci)", 1);
                    DialogResult = DialogResult.OK; Close();
                }, () => l.Enabled = true);
            }, Yonet);
            l = new OgrenciListesiGovdesi(d.ListeSayisi, d.ListeZaman) { Bounds = new Rectangle(0, 0, govde.Width, govde.Height), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            l.Yerlestir(); govde.Controls.Add(l);
            ileri.Enabled = false; l.Degisti += () => ileri.Enabled = l.Gecerli;
        }

        // ------------------------------------------------------------------ Erişim kaydı
        void ErisimKaydiAdimi()
        {
            Adim("Erişim kaydı", null, null, Yonet);
            int y = 0;
            var ara = new Giris { Ara = true, Ipucu = "Bilgisayar, kullanıcı, öğrenci ya da işlem", Location = new Point(0, y), Width = govde.Width };
            govde.Controls.Add(ara); y += Tema.S(40);
            string sure = "30";
            var haplar = new List<Hap>(); int x = 0;
            foreach (var (kod, ad) in new[] { ("1", "Bugün"), ("7", "7 gün"), ("30", "30 gün"), ("0", "Tümü"), ("grup", "Gruptan sorulanlar") })
            {
                var h = new Hap(ad) { Tag = kod, Secili = kod == sure, Location = new Point(x, y) };
                x += h.Width + Tema.S(2); haplar.Add(h); govde.Controls.Add(h);
            }
            y += Tema.S(38);
            var liste = new ListBox { BorderStyle = BorderStyle.None, BackColor = Renk.Zemin, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Tema.S(44), IntegralHeight = false, AccessibleName = "Erişim kaydı" };
            var tum = new List<string[]>();
            liste.DrawItem += (o, e) =>
            {
                if (e.Index < 0 || e.Index >= liste.Items.Count) return;
                var p = (string[])liste.Items[e.Index];
                var g = e.Graphics; Tema.Kaliteli(g);
                using (var z = new SolidBrush(Renk.Zemin)) g.FillRectangle(z, e.Bounds);
                var b = e.Bounds; bool sec = (e.State & DrawItemState.Selected) != 0;
                if (sec) Tema.SeciliSatir(g, b); else Tema.Ayrac(g, b.X + Tema.S(12), b.Right - Tema.S(12), b.Bottom - 1);
                float x0 = b.X + Tema.S(12), w0 = b.Width - Tema.S(30), zw = Tema.S(130); var fi = Tema.Yazi(Tema.Pt.Ikincil);
                var ilk = p[3] == "" ? "" : char.ToUpper(p[3][0], Tr) + p[3].Substring(1);
                Tema.YaziCiz(g, ilk + (p[4] != "" ? ": " + p[4] : ""), Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x0, b.Y + Tema.S(4), w0 - zw, Tema.S(19)));
                Tema.YaziCiz(g, p[0].Length >= 16 ? RaporIstemci.KisaZaman(p[0].Substring(0, 16)) : p[0], fi, Renk.Yazi2, new RectangleF(x0 + w0 - zw, b.Y + Tema.S(4), zw, Tema.S(19)), StringAlignment.Far);
                Tema.YaziCiz(g, p[1] + (p[2] != "" ? ", " + p[2] : ""), fi, Renk.Yazi2, new RectangleF(x0, b.Y + Tema.S(22), w0, Tema.S(18)));
            };
            var dis = InceKaydirma.Sar(liste); dis.SetBounds(0, y, govde.Width, govde.Height - y);
            dis.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            govde.Controls.Add(dis);
            void Suz()
            {
                var q = RaporIstemci.Katla(ara.Text.Trim());
                var sinir = sure == "0" || sure == "grup" ? "" : DateTime.Today.AddDays(1 - int.Parse(sure)).ToString("yyyy-MM-dd");
                var l = tum.Where(p => string.CompareOrdinal(p[0], sinir) >= 0 && (sure != "grup" || p[3].StartsWith("grup sorgusu"))
                                   && (q == "" || RaporIstemci.Katla(string.Join(" ", p)).Contains(q))).Reverse().ToList();
                liste.BeginUpdate(); liste.Items.Clear(); foreach (var p in l) liste.Items.Add(p); liste.EndUpdate();
                durum.ForeColor = Renk.Yazi2; durum.Text = l.Count + " kayıt" + (tum.Count > l.Count ? ", toplam " + tum.Count : "") + ". En yenisi üstte, kayıtlar silinemez.";
            }
            foreach (var h in haplar) h.Click += (o, e) => { sure = (string)((Hap)o).Tag; foreach (var z in haplar) { z.Secili = z == o; z.Invalidate(); } Suz(); };
            ara.TextChanged += (o, e) => Suz();
            Bekle("Erişim kaydı alınıyor…");
            Gonder(host, new Mesaj("RAPOR_ERISIM"), 30000, c =>
            {
                tum.Clear();
                foreach (var satir in Encoding.UTF8.GetString(c.Veri ?? new byte[0]).Split('\n'))
                { var p = satir.TrimEnd('\r').Split('|'); if (p.Length >= 5) tum.Add(p); }
                Suz();
            });
        }

        // ------------------------------------------------------------------ Bütünlük denetimi
        void DenetimAdimi() => DenetimCiz(d);

        void DenetimCiz(RDurum dd)
        {
            Adim("Bütünlük denetimi", "Şimdi denetle", () =>
            {
                Bekle("Denetim başlatılıyor…");
                Gonder(host, new Mesaj("RAPOR_DENETLE"), 15000, c => DenetimIzle(0));
            }, Yonet);
            int y = 0;
            Metin("Haftada bir, arşivdeki her dosya yedekleriyle karşılaştırılır. Bilgisayarı yormamak için yavaş çalışır.", ref y);
            var sorunlar = dd.DenetimSorun.Where(x => x.id != "").ToList();
            foreach (var u in dd.DenetimSorun.Where(x => x.id == "")) Metin(u.sorun, ref y, Tema.Pt.Govde, Renk.TuruncuKoyu);
            Metin(dd.SonDenetim == "" ? "Henüz denetlenmedi." : "Son denetim " + RaporIstemci.KisaZaman(dd.SonDenetim) + ": " + (sorunlar.Count == 0 ? "sorun yok" : sorunlar.Count + " raporda sorun var."), ref y, Tema.Pt.Govde, sorunlar.Count == 0 ? Renk.YesilKoyu : Renk.HataKoyu);
            if (sorunlar.Count == 0) return;
            var hepsi = new Buton("Hepsini yedekten geri yükle", Ik.Geri, ButonTuru.Ikincil) { Location = new Point(0, y) };
            hepsi.Click += (o, e) => Onar("", sorunlar.Count + " rapor");
            govde.Controls.Add(hepsi); y += hepsi.Height + Tema.S(8);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0;
            foreach (var (id, sorun) in sorunlar)
            {
                var k = dd.Kayitlar.FirstOrDefault(r => r.Id == id);
                var s = new RaporSatiri(k != null ? k.Ad + ", " + k.TurTam : "Rapor " + id, sorun, "Geri yükle") { Ikon = Ik.Belge, Nokta = Renk.Hata, Width = kutu.Width - Tema.S(18), Location = new Point(0, yy) };
                s.Click += (o, e) => Onar(id, k?.Ad ?? id);
                kutu.Controls.Add(s); yy += s.Height;
            }
        }

        void Onar(string id, string ad)
        {
            if (MK.Sor(this, "Yedekten geri yüklensin mi?", ad + ": arşivdeki dosya gizli yedekten (o da bozuksa yedek bilgisayarından) yeniden yazılır.", "Geri yükle") != true) return;
            Bekle("Geri yükleniyor…");
            Task.Run(() =>
            {
                string h = ""; Mesaj c = null; RDurum yeni = null;
                try { c = Baglanti.Gonder(host.Ip, new Mesaj("RAPOR_ONAR") { ["id"] = id, ["kullanici"] = Environment.UserName }, 300000); if (!c.Tamam) h = c["aciklama"]; } catch (Exception ex) { h = ex.Message; }
                try { yeni = RaporIstemci.Durum(new PanelKanali(host)); } catch { }
                Ui(() =>
                {
                    if (yeni != null) DenetimCiz(yeni);
                    if (h != "") Hata(h);
                    else { durum.ForeColor = Renk.YesilKoyu; durum.Text = c["sayi"] + " rapor yedekten geri yüklendi"; kaydet?.Invoke("Raporlar: " + c["sayi"] + " rapor yedekten geri yüklendi", 1); }
                });
            });
        }

        /// <summary>Denetim sürerken ilerleme gösterir (1,5 sn'de bir); son denetim zamanı değişince sonucu çizer.</summary>
        void DenetimIzle(int tur, string once = null)
        {
            once = once ?? d.SonDenetim ?? "";
            Task.Run(() =>
            {
                Thread.Sleep(1500);
                RDurum yeni = null; string h = "";
                try { yeni = RaporIstemci.Durum(new PanelKanali(host)); } catch (Exception ex) { h = ex.Message; }
                Ui(() =>
                {
                    if (IsDisposed || aktifAdim != "Bütünlük denetimi") return;
                    if (yeni == null) { Hata("Durum alınamadı: " + h); return; }
                    if (yeni.SonDenetim == once && tur < 400)
                    {
                        Bekle(yeni.Asama == "Bütünlük denetimi" && yeni.Toplam > 0 ? "Denetleniyor… " + yeni.Ilerleme + " / " + yeni.Toplam : "Denetim sırada (rapor bilgisayarı başka bir işi bitirince başlar)…");
                        DenetimIzle(tur + 1, once); return;
                    }
                    d.SonDenetim = yeni.SonDenetim; d.DenetimSorun = yeni.DenetimSorun;
                    DenetimCiz(yeni);
                    int n = yeni.DenetimSorun.Count(x => x.id != "");
                    durum.ForeColor = n == 0 ? Renk.YesilKoyu : Renk.HataKoyu; durum.Text = n == 0 ? "Denetim bitti: sorun yok" : "Denetim bitti: " + n + " raporda sorun var";
                });
            });
        }

        void Kaldir()
        {
            if (MK.Sor(this, "Bağlantı kaldırılsın mı?", "Sem, Telegram hesabından çıkış yapar ve yeni raporları almaz. Arşivdeki raporlar silinmez.", "Kaldır", true) != true) return;
            Bekle("Kaldırılıyor…");
            Gonder(host, new Mesaj("RAPOR_KAPAT") { ["cikis"] = "1" }, 30000, c => { kaydet?.Invoke("Raporlar: Telegram bağlantısı kaldırıldı", 0); DialogResult = DialogResult.OK; Close(); });
        }

        // ------------------------------------------------------------------ 1. Bilgisayar
        void BilgisayarAdimi()
        {
            Pc secili = null; var satirlar = new List<RaporSatiri>();
            Adim("Rapor bilgisayarı", "İleri", () =>
            {
                if (secili == null) { Hata("Bir bilgisayar seçin."); return; }
                // Seçilen bilgisayarda durmuş arşiv varsa: yeni kurulum değil, o arşive geri dönülür
                var (n0, _, _) = RaporIstemci.ArsivBilgisi(secili);
                if (n0 > 0) { GeriDonAdimi(secili); return; }
                // Başka bilgisayarda arşiv varken boş arşiv açmak: açıkça sorulur
                var baska = RaporIstemci.DurmusArsivler(pcler, null).FirstOrDefault();
                if (baska.pc != null && MK.Sor(this, "Yeni, boş bir arşiv açılsın mı?", baska.pc.Baslik + " bilgisayarında " + baska.n + " raporluk arşiv (düzeltmeleriyle) duruyor. " + secili.Baslik +
                        " seçilirse orada boş bir arşiv açılır ve raporlar Telegram'dan baştan alınır; düzeltmeler gelmez.\n\nEski arşivi kullanmak için listeden " + baska.pc.Baslik + " bilgisayarını seçin.", "Yine de boş arşiv aç", true) != true) return;
                host = secili; ayarlar.RaporPc = secili.Ad; ayarlar.Yaz();
                AnahtarAdimi();
            }, null, 1);
            int y = 0;
            Metin("Raporları Telegram'dan alıp arşivleyecek bilgisayarı seçin. Gün içinde en uzun açık kalan bilgisayar olsun; arşiv onun diskinde durur, diğerleri ağdan açar.", ref y);
            var acik = pcler.Where(p => p.Acik && p.SonDurum != null).OrderBy(p => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(p => p.Baslik).ToList();
            if (acik.Count == 0) { Metin("Açık bilgisayar bulunamadı. Bir bilgisayar açılınca bu pencereyi yeniden açın.", ref y, Tema.Pt.Govde, Renk.HataKoyu); ileri.Enabled = false; return; }
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0;
            foreach (var p in acik)
            {
                bool uygun = p.SonDurum.Alan.ContainsKey("rapor");
                var (an, ason, _) = RaporIstemci.ArsivBilgisi(p);
                var s = new RaporSatiri(p.Baslik + (p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? " (bu bilgisayar)" : ""),
                    !uygun ? "Sem " + p.SonDurum["surum"] + ", önce güncellenmeli" : an > 0 ? "Arşiv var: " + an + " rapor, son eklenen " + RaporIstemci.KisaZaman(ason) : p.Ip + ", Sem " + p.SonDurum["surum"], "")
                    { Ikon = p.Ikon, Enabled = uygun, Nokta = an > 0 ? Renk.YesilKoyu : Color.Empty, Width = kutu.Width - Tema.S(18), Location = new Point(0, yy) };
                s.Click += (o, e) =>
                {
                    secili = p; foreach (var x in satirlar) x.Secili = x == s;
                    durum.Text = ""; ileri.Enabled = true;
                };
                // Arşivi olan bilgisayar önceden seçili gelir
                if (uygun && (secili == null || (an > 0 && RaporIstemci.ArsivBilgisi(secili).n == 0))) { foreach (var x in satirlar) x.Secili = false; secili = p; s.Secili = true; }
                satirlar.Add(s); kutu.Controls.Add(s); yy += s.Height;
            }
            ileri.Enabled = secili != null;
        }

        // ------------------------------------------------------------------ Rapor bilgisayarına ulaşılamıyor
        /// <summary>Arşiv kuruluyken rapor bilgisayarı kapalı / cevap vermiyor: beklenir; baştan kurulum yalnız açık bir uyarıyla.</summary>
        void UlasilamiyorAdimi()
        {
            var ad = host?.Baslik ?? pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporPc, StringComparison.OrdinalIgnoreCase))?.Baslik ?? ayarlar.RaporPc;
            Adim("Rapor bilgisayarı", "Tamam", () => { DialogResult = DialogResult.Cancel; Close(); }, null);
            int y = 0;
            Metin(ad + " bilgisayarına şu an ulaşılamıyor (kapalı ya da açılıyor).", ref y, Tema.Pt.Govde, Renk.Yazi);
            Metin("Arşiv orada duruyor; açılınca kaldığı yerden devam eder. Bu arada gruba atılan raporlar kaybolmaz, açılınca alınır. Birkaç dakika sonra ayarları yeniden açın.", ref y);
            var bastan = new Buton("Başka bilgisayarda yeniden kur…", "", ButonTuru.Ikincil) { Location = new Point(0, y + Tema.S(8)) };
            bastan.Click += (o, e) =>
            {
                if (MK.Sor(this, "Arşiv baştan kurulsun mu?", ad + " bilgisayarındaki arşiv ve düzeltmeler yeni bilgisayara gelmez; raporlar Telegram'dan baştan alınır. Yalnız " + ad + " bozulduysa ve yedek yoksa kullanın.", "Baştan kur", true) != true) return;
                host = null; BilgisayarAdimi();
            };
            govde.Controls.Add(bastan);
        }

        // ------------------------------------------------------------------ Eski arşive geri dön
        /// <summary>Durdurulmuş arşive geri döner (yanlışlıkla başka bilgisayarda yeni arşiv açıldıysa). Telegram oturumu çalışan bilgisayardan alınır.</summary>
        void GeriDonAdimi(Pc eski)
        {
            var (n, son, _) = RaporIstemci.ArsivBilgisi(eski);
            var simdiki = host != null && !string.Equals(host.Ad, eski.Ad, StringComparison.OrdinalIgnoreCase) && d != null && d.Acik ? host : null;
            Adim("Eski arşive geri dön", "Geri dön", () =>
            {
                if (MK.Sor(this, eski.Baslik + " arşivine dönülsün mü?", eski.Baslik + " yeniden rapor bilgisayarı olur; " + n + " rapor düzeltmeleriyle olduğu gibi gelir." +
                        (simdiki != null ? " " + simdiki.Baslik + " bilgisayarındaki arşiv durdurulur (silinmez); Telegram girişi oradan alınır, yeniden giriş gerekmez." : " Ardından Telegram'a giriş yapılır."), "Geri dön") != true) return;
                Bekle("Başlatılıyor…");
                Action devam = () => Gonder(eski, new Mesaj("RAPOR_DEVAM") { ["kaynak"] = simdiki?.Ip ?? "" }, 30000, c =>
                {
                    ayarlar.RaporPc = eski.Ad; ayarlar.Yaz();
                    kaydet?.Invoke("Raporlar: " + eski.Baslik + " bilgisayarındaki arşive geri dönüldü (" + n + " rapor, düzeltmeler korundu)" + (simdiki != null ? "; " + simdiki.Baslik + " durduruldu" : ""), 1);
                    if (simdiki == null) { host = eski; durum.ForeColor = Renk.YesilKoyu; AnahtarAdimi(); return; }
                    DialogResult = DialogResult.OK; Close();
                });
                // Çalışan rapor bilgisayarı Telegram girişini yalnız panelin izin verdiği bilgisayara verir
                if (simdiki != null) Gonder(simdiki, new Mesaj("RAPOR_TASI_IZIN") { ["hedef"] = eski.Ad }, 15000, c0 => devam());
                else devam();
            }, simdiki != null ? (Action)Yonet : null);
            int y = 0;
            Metin(eski.Baslik + " bilgisayarında durdurulmuş bir arşiv var: " + n + " rapor, son eklenen " + RaporIstemci.KisaZaman(son) + ".", ref y, Tema.Pt.Govde, Renk.Yazi);
            Metin("Bu arşive dönülünce onaylar, düzeltmeler, kaldırılanlar ve klasörden aktarılanlar olduğu gibi gelir. Arada gruba atılan raporlar Telegram'dan alınır; onlara gruba yeniden yanıt yazılmaz.", ref y);
        }

        // ------------------------------------------------------------------ 2. Telegram anahtarı
        void AnahtarAdimi()
        {
            Giris id = null, hash = null;
            Adim("Telegram anahtarı", "İleri", () =>
            {
                int n;
                if (!int.TryParse(id.Text.Trim(), out n)) { id.Hatali = true; Hata("api_id yalnız rakamlardan oluşur."); id.Focus(); return; }
                if (hash.Text.Trim().Length != 32) { hash.Hatali = true; Hata("api_hash 32 karakterdir; tamamını kopyalayın."); hash.Focus(); return; }
                TelefonAdimi(id.Text.Trim(), hash.Text.Trim());
            }, host != null && d != null && d.GirisVar ? (Action)Yonet : BilgisayarAdimi, 2);
            int y = 0;
            Metin("Telegram, raporları okuyacak programlar için bir kerelik bir anahtar istiyor. 2 dakika sürer:", ref y, 9.75f, Renk.Yazi);
            Metin("1.  my.telegram.org adresine girin, okulun Telegram numarasını yazın. Kod Telegram uygulamasına gelir.\n" +
                  "2.  \"API development tools\"a tıklayın.\n" +
                  "3.  App title: Sem Ajan, Short name: semajan yazıp \"Create application\"a basın.\n" +
                  "4.  Çıkan App api_id ve App api_hash değerlerini aşağıya yapıştırın.", ref y);
            var ac = new Buton("my.telegram.org'u aç", Ik.Ac, ButonTuru.Ikincil) { Location = new Point(0, y) };
            ac.Click += (s, e) => { try { Process.Start(new ProcessStartInfo("https://my.telegram.org/apps") { UseShellExecute = true }); } catch { } };
            govde.Controls.Add(ac); y += Tema.S(54);
            Metin("App api_id", ref y, Tema.Pt.Ikincil, Renk.Yazi2, 18);
            id = Kutu("Ör. 1234567", ref y);
            Metin("App api_hash", ref y, Tema.Pt.Ikincil, Renk.Yazi2, 18);
            hash = Kutu("32 karakter", ref y);
        }

        // ------------------------------------------------------------------ 3. Giriş
        void TelefonAdimi(string apiId, string apiHash)
        {
            Giris tel = null, kod = null, sifre = null;
            string asama = "telefon";
            int y = 0;
            Adim("Telegram'a giriş", "Kod gönder", () => { }, AnahtarAdimi, 3);
            Metin("Okulun Telegram hesabının telefon numarasını yazın. Telegram uygulamasına bir giriş kodu gelecek.", ref y);
            tel = Kutu("+90 5xx xxx xx xx", ref y, "+90 ");
            var kodE = Metin("Telegram'a gelen kod", ref y, Tema.Pt.Ikincil, Renk.Yazi2, 20); kodE.Visible = false;
            kod = Kutu("5 haneli kod", ref y); kod.Visible = false;
            var sifreE = Metin("İki adımlı doğrulama şifresi (Telegram'da açıksa)", ref y, Tema.Pt.Ikincil, Renk.Yazi2, 20); sifreE.Visible = false;
            sifre = Kutu("Şifre", ref y, "", true); sifre.Visible = false;
            Action devam = null;
            devam = () =>
            {
                var m = new Mesaj("RAPOR_GIRIS");
                if (asama == "telefon")
                {
                    var t = new string(tel.Text.Where(c => char.IsDigit(c) || c == '+').ToArray());
                    if (t.Length < 11) { tel.Hatali = true; Hata("Telefon numarasını +90 ile başlayarak yazın."); tel.Focus(); return; }
                    m["adim"] = "telefon"; m["api_id"] = apiId; m["api_hash"] = apiHash; m["deger"] = t;
                    Bekle("Telegram'a bağlanılıyor…");
                }
                else if (asama == "kod") { if (kod.Text.Trim().Length < 4) { kod.Hatali = true; Hata("Kodu yazın."); kod.Focus(); return; } m["adim"] = "kod"; m["deger"] = kod.Text.Trim(); Bekle("Kod doğrulanıyor…"); }
                else { if (sifre.Text == "") { sifre.Hatali = true; Hata("Şifreyi yazın."); sifre.Focus(); return; } m["adim"] = "sifre"; m["deger"] = sifre.Text; Bekle("Şifre doğrulanıyor…"); }
                Gonder(host, m, 60000, c =>
                {
                    var s = c["sonraki"];
                    if (s == "kod") { asama = "kod"; kodE.Visible = kod.Visible = true; kod.Focus(); ileri.Text = "Doğrula"; durum.Text = "Kod Telegram uygulamasına gönderildi (SMS değil)."; }
                    else if (s == "sifre") { asama = "sifre"; sifreE.Visible = sifre.Visible = true; sifre.Focus(); ileri.Text = "Doğrula"; durum.Text = "Bu hesapta iki adımlı doğrulama açık."; }
                    else { kaydet?.Invoke("Raporlar: Telegram'a giriş yapıldı (" + c["hesap"] + ")", 1); GrupAdimi(); }
                });
            };
            ileriIs = devam; ileri.Visible = true;
            tel.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && ileri.Enabled) { e.SuppressKeyPress = true; devam(); } };
            kod.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && ileri.Enabled) { e.SuppressKeyPress = true; devam(); } };
            sifre.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && ileri.Enabled) { e.SuppressKeyPress = true; devam(); } };
        }

        // ------------------------------------------------------------------ 4. Grup
        void GrupAdimi()
        {
            long secili = 0; string seciliAd = "";
            Anahtar gecmis = null;
            bool kurulu = Kurulu;
            Adim("Telegram grubu", kurulu ? "Kaydet" : "İleri", () =>
            {
                if (secili == 0) { Hata("Raporların atıldığı grubu seçin."); return; }
                Bekle("Grup kaydediliyor…");
                Gonder(host, new Mesaj("RAPOR_GRUP") { ["id"] = secili.ToString(), ["ad"] = seciliAd, ["gecmis"] = gecmis.Acik ? "1" : "0" }, 60000, c =>
                {
                    kaydet?.Invoke("Raporlar: grup seçildi (" + seciliAd + ")" + (gecmis.Acik ? ", eski raporlar arşivleniyor" : ""), 1);
                    if (kurulu) { DialogResult = DialogResult.OK; Close(); } else ErisimAdimi();
                });
            }, kurulu ? (Action)Yonet : null, 4);
            int y = 0;
            Metin("Raporların atıldığı grubu seçin.", ref y, 9.75f, Renk.Yazi);
            gecmis = new Anahtar("Gruptaki eski raporları da arşivle", "Gruba bugüne kadar atılmış raporlar da klasörlenir. Eskilere yalnız beğeni (okunamayana göz) tepkisi konur, yanıt yazılmaz.")
            { Width = govde.Width, Location = new Point(0, govde.Height - Tema.S(64)), Acik = d == null || !d.Acik, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.Controls.Add(gecmis);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, gecmis.Top - y - Tema.S(8)), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            void Al()
            {
                foreach (Control c in kutu.Controls.Cast<Control>().ToList()) { kutu.Controls.Remove(c); c.Dispose(); }
                Bekle("Gruplar alınıyor…");
                Gonder(host, new Mesaj("RAPOR_GRUPLAR"), 60000, c =>
                {
                    durum.Text = "";
                    var satirlar = new List<RaporSatiri>(); int yy = 0;
                    foreach (var s0 in Encoding.UTF8.GetString(c.Veri).Split('\n').Where(x => x.Contains("|")))
                    {
                        var p = s0.Split(new[] { '|' }, 3); long id; long.TryParse(p[0], out id);
                        var s = new RaporSatiri(p[2], "", p[1] != "0" ? p[1] + " üye" : "") { Ikon = Ik.Kisiler, Width = govde.Width - Tema.S(18), Location = new Point(0, yy) };
                        s.Click += (o, e) => { secili = id; seciliAd = p[2]; foreach (var x in satirlar) x.Secili = x == s; ileri.Enabled = true; durum.Text = ""; };
                        if (d != null && d.Grup == p[2]) { s.Secili = true; secili = id; seciliAd = p[2]; }
                        satirlar.Add(s); kutu.Controls.Add(s); yy += s.Height;
                    }
                    ileri.Enabled = secili != 0;
                    if (satirlar.Count == 0) { Hata("Bu hesap hiçbir grupta değil. Hesabı rapor grubuna ekleyip yeniden deneyin."); Yeniden(); }
                }, Yeniden);
            }
            void Yeniden()
            {
                ileri.Enabled = false;
                var b = new Buton("Yeniden dene", Ik.Yenile, ButonTuru.Ikincil) { Location = new Point(0, Tema.S(4)) };
                b.Click += (o, e) => Al(); kutu.Controls.Add(b);
            }
            Al();
        }

        // ------------------------------------------------------------------ 5. Erişim (Sem Raporlar penceresi)
        void ErisimAdimi()
        {
            var secimler = new List<(Pc p, UcluSecim s)>();
            bool ilkKurulum = ayarlar.RaporErisim.Count == 0;
            Adim("Kimler açabilir", Kurulu ? "Kaydet" : "Bitir", () =>
            {
                ayarlar.RaporErisim.Clear();
                foreach (var (p, sc) in secimler) if (sc.Secim > 0) ayarlar.RaporErisim[p.Ad] = sc.Secim == 2 ? "yonet" : "gor";
                ayarlar.RaporPc = host.Ad; ayarlar.Yaz();
                var izin = ayarlar.RaporIzinMetni();
                Bekle("İzinler kaydediliyor…");
                // Önce rapor bilgisayarına izinler; sonra açık bilgisayarlara kısayol (kapalılar açılınca panel eşitler)
                Gonder(host, new Mesaj("RAPOR_IZINLER") { ["izinler"] = izin }, 15000, c =>
                {
                    foreach (var (p, sc) in secimler.Where(x => x.p.Acik))
                    {
                        var hedef = sc.Secim > 0 ? host.Ip + "|" + host.Ad + "|" + (sc.Secim == 2 ? "yonet" : "gor") : "";
                        var k_ = kaydet;
                        Task.Run(() =>
                        {
                            string h;
                            try { var c2 = Baglanti.Gonder(p.Ip, new Mesaj("RAPOR_KISAYOL") { ["hedef"] = hedef }, 8000); h = c2.Tamam ? "" : c2["aciklama"]; }
                            catch (Exception e) { h = e.Message; }
                            if (h != "") try { k_?.Invoke("Raporlar kısayolu " + p.Baslik + " bilgisayarına konamadı: " + h + " (panel birkaç dakikada yeniden dener)", 2); } catch { }
                        });
                    }
                    int n = secimler.Count(x => x.s.Secim > 0);
                    kaydet?.Invoke("Raporlar: " + n + " bilgisayara \"Raporlar\" erişimi verildi", 1);
                    DialogResult = DialogResult.OK; Close();
                });
            }, Kurulu ? (Action)Yonet : null, 5);
            int y = 0;
            Metin("Seçilen bilgisayarların masaüstüne \"Raporlar\" kısayolu konur. Açılan pencerede yalnız raporlar vardır; Sem Ajan paneline erişilmez.", ref y);
            Metin("Görüntüleyen arar, açar, yazdırır ve kaydeder. Yöneten ayrıca okunamayanları tamamlar, düzeltir ve kaldırır.", ref y);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0, sw = new UcluSecim("Yok", "Görüntüle", "Yönet").Width;
            foreach (var p in pcler.OrderBy(p => string.Equals(p.Ad, host.Ad, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik))
            {
                string seviye;
                bool buHost = string.Equals(p.Ad, host.Ad, StringComparison.OrdinalIgnoreCase);
                if (ilkKurulum) seviye = buHost || p.SonDurum?["yonetici"] == "1" ? "yonet" : "";
                else ayarlar.RaporErisim.TryGetValue(p.Ad, out seviye);
                var ad = new RaporSatiri(p.Baslik, string.Join(", ", new[] { buHost ? "Rapor bilgisayarı" : p.SonDurum?["yonetici"] == "1" ? "Yönetim paneli" : "", p.Acik ? "" : "Kapalı, açılınca uygulanır" }.Where(x => x != "")), "")
                { Ikon = p.Ikon, Width = kutu.Width - Tema.S(30) - sw - Tema.S(8), Location = new Point(0, yy), Cursor = Cursors.Default, TabStop = false };
                var sc = new UcluSecim("Yok", "Görüntüle", "Yönet") { AccessibleName = p.Baslik + " erişimi", Location = new Point(kutu.Width - Tema.S(30) - sw, yy + (ad.Height - Tema.S(28)) / 2), Secim = seviye == "yonet" ? 2 : seviye == "gor" ? 1 : 0 };
                kutu.Controls.Add(ad); kutu.Controls.Add(sc); secimler.Add((p, sc)); yy += ad.Height;
            }
        }

        // ------------------------------------------------------------------ Yedek bilgisayarı
        void YedekAdimi()
        {
            string secili = ayarlar.RaporYedek; var satirlar = new List<RaporSatiri>();
            Adim("Yedek bilgisayarı", "Kaydet", () =>
            {
                var yp = pcler.FirstOrDefault(p => string.Equals(p.Ad, secili, StringComparison.OrdinalIgnoreCase));
                if (yp != null && (yp.SonDurum == null || !yp.SonDurum.Alan.ContainsKey("rapor")) && yp.Acik) { Hata(yp.Baslik + " bilgisayarındaki Sem eski; önce güncelleyin."); return; }
                Bekle("Kaydediliyor…");
                Gonder(host, new Mesaj("RAPOR_YEDEK") { ["hedef"] = secili == "" ? "" : (yp?.Ip ?? "") + "|" + secili }, 15000, c =>
                {
                    ayarlar.RaporYedek = secili; ayarlar.Yaz();
                    kaydet?.Invoke(secili == "" ? "Raporlar: yedek bilgisayarı kaldırıldı" : "Raporlar: arşivin ikinci kopyası " + (yp?.Baslik ?? secili) + " bilgisayarında tutulacak", 1);
                    DialogResult = DialogResult.OK; Close();
                });
            }, Yonet);
            int y = 0;
            Metin("Arşivin ikinci kopyasını tutacak bilgisayarı seçin. Rapor bilgisayarı arızalanırsa arşiv bu kopyadan kurulur. Kopya gizli bir klasördedir; Telegram oturumu kopyalanmaz.", ref y);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0;
            void Ekle(string ad, string baslik, string alt, string ikon)
            {
                var s = new RaporSatiri(baslik, alt, "") { Ikon = ikon, Width = kutu.Width - Tema.S(18), Location = new Point(0, yy), Secili = ad == secili };
                s.Click += (o, e) => { secili = ad; foreach (var x in satirlar) x.Secili = x == s; durum.Text = ""; };
                satirlar.Add(s); kutu.Controls.Add(s); yy += s.Height;
            }
            Ekle("", "Yedek tutma", "Arşiv yalnız rapor bilgisayarında durur", Ik.Kapat);
            foreach (var p in pcler.Where(p => !string.Equals(p.Ad, host.Ad, StringComparison.OrdinalIgnoreCase)).OrderBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik))
                Ekle(p.Ad, p.Baslik, p.Acik ? p.Ip : "Kapalı, açılınca yedeklenir", p.Ikon);
        }

        /// <summary>Rapor bilgisayarı kapalı / arızalı: arşivi yedek bilgisayarında kurar (o bilgisayar rapor bilgisayarı olur).</summary>
        void YedektenKurAdimi()
        {
            var y = RaporIstemci.YedekPc(pcler, ayarlar);
            var eskiAd = pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporPc, StringComparison.OrdinalIgnoreCase))?.Baslik ?? ayarlar.RaporPc;
            Adim("Yedekten kur", "Yedekten kur", () =>
            {
                if (MK.Sor(this, "Arşiv yedekten kurulsun mu?", y.Baslik + " rapor bilgisayarı olur: raporlar ve izinler oraya geçer; ardından Telegram'a yeniden giriş yapılır (Raporlar > Ayarlar). " + eskiAd + " sonra açılırsa oradaki eski kopya kendiliğinden durdurulur.", "Yedekten kur") != true) return;
                Bekle("Başlatılıyor…");
                var eski = eskiAd;
                Gonder(y, new Mesaj("RAPOR_TASI_BASLA") { ["kaynak"] = "yedek" }, 30000, c =>
                {
                    ayarlar.RaporPc = y.Ad; ayarlar.RaporYedek = ""; ayarlar.Yaz();
                    kaydet?.Invoke("Raporlar: arşiv yedekten " + y.Baslik + " bilgisayarında kuruluyor (" + eski + " kapalıydı). Yeni bir yedek bilgisayarı seçin.", 2);
                    DialogResult = DialogResult.OK; Close();
                });
            }, null);
            int yy = 0;
            Metin(eskiAd + " bilgisayarına ulaşılamıyor. Kısa süreliğine kapalıysa beklemeniz yeterli; açılınca kaldığı yerden devam eder.", ref yy);
            Metin("Arızalıysa ya da uzun süre açılmayacaksa arşiv, " + y.Baslik + " bilgisayarındaki yedekten kurulabilir. Son yedekten sonra gelen raporlar kaybolmaz: Telegram'dan yeniden alınır.", ref yy);
            // Yedeğin ne zaman alındığı kendiliğinden sorulur; yedek yoksa kurulamaz
            Bekle(y.Baslik + " bilgisayarındaki yedeğe bakılıyor…");
            Gonder(y, new Mesaj("RAPOR_YEDEK_VAR"), 10000, c =>
            {
                if (c["var"] == "1") { durum.ForeColor = Renk.YesilKoyu; durum.Text = y.Baslik + " bilgisayarında yedek var, son yedek " + RaporIstemci.KisaZaman(c["zaman"]); }
                else { Hata(y.Baslik + " bilgisayarında henüz yedek yok; yedekten kurulamaz."); ileri.Enabled = false; }
            });
        }

        // ------------------------------------------------------------------ Başka bilgisayara taşıma
        void TasimaAdimi()
        {
            Pc secili = null; var satirlar = new List<RaporSatiri>();
            Adim("Rapor bilgisayarını değiştir", "Taşı", () =>
            {
                if (secili == null) { Hata("Yeni bilgisayarı seçin."); return; }
                var (hn, _, _) = RaporIstemci.ArsivBilgisi(secili);
                if (hn > 0)
                {
                    // Hedefte durmuş bir arşiv var: taşıma onun yerine geçer (önceki hâli hedefte ayrı klasörde saklanır)
                    int s = MK.Secim(this, secili.Baslik + " bilgisayarında arşiv var", secili.Baslik + " bilgisayarında " + hn + " raporluk eski bir arşiv duruyor. Ne yapılsın?",
                        (host.Baslik + " arşivini taşı", "Taşınan arşiv eskisinin yerine geçer; eskisi ayrı bir klasörde saklanır.", Ik.Gonder), ("Eski arşive geri dön", "Taşıma yapılmaz, " + secili.Baslik + " bilgisayarındaki arşiv kullanılır.", Ik.Gecmis));
                    if (s == 1) GeriDonAdimi(secili);
                    if (s != 0) return;
                }
                if (MK.Sor(this, "Arşiv taşınsın mı?", "Raporlar, yedekler ve Telegram oturumu " + host.Baslik + " bilgisayarından " + secili.Baslik + " bilgisayarına taşınır. İlerleme Raporlar sayfasında görünür. Tekrar giriş yapmanız gerekmez.", "Taşı") != true) return;
                Bekle("Taşıma başlatılıyor…");
                var eski = host; var yeni = secili;
                // Eski rapor bilgisayarı dosyalarını yalnız panelin izin verdiği yeni bilgisayara (1 saat içinde) verir
                Gonder(eski, new Mesaj("RAPOR_TASI_IZIN") { ["hedef"] = yeni.Ad }, 15000, c0 =>
                Gonder(yeni, new Mesaj("RAPOR_TASI_BASLA") { ["kaynak"] = eski.Ip }, 30000, c =>
                {
                    ayarlar.RaporPc = secili.Ad; ayarlar.Yaz();
                    kaydet?.Invoke("Raporlar: arşiv " + eski.Baslik + " bilgisayarından " + secili.Baslik + " bilgisayarına" + " taşınıyor", 0);
                    DialogResult = DialogResult.OK; Close();
                }));
            }, Yonet);
            int y = 0;
            Metin("Arşivin taşınacağı bilgisayarı seçin. Eski bilgisayardaki klasör silinmez, kopya olarak kalır.", ref y);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0;
            foreach (var p in pcler.Where(p => p.Acik && p.SonDurum != null && !string.Equals(p.Ad, host.Ad, StringComparison.OrdinalIgnoreCase)).OrderBy(p => p.Baslik))
            {
                bool uygun = p.SonDurum.Alan.ContainsKey("rapor");
                var s = new RaporSatiri(p.Baslik, uygun ? p.Ip : "Sem önce güncellenmeli", "") { Ikon = p.Ikon, Enabled = uygun, Width = kutu.Width - Tema.S(18), Location = new Point(0, yy) };
                s.Click += (o, e) => { secili = p; foreach (var x in satirlar) x.Secili = x == s; ileri.Enabled = true; durum.Text = ""; };
                satirlar.Add(s); kutu.Controls.Add(s); yy += s.Height;
            }
            ileri.Enabled = false;
            if (satirlar.Count == 0) Metin("Taşınabilecek başka açık bilgisayar yok.", ref y);
        }
    }

}
