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
        public string Grup = "", Hesap = "", Klasor = "", Makine = "", Paylasim = "", PaylasimDurum = "", Asama = "", Hata = "", SonKontrol = "", GirisAdimi = "", Yetki = "";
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

    /// <summary>Raporlar penceresi: istek yerel Sem hizmetine (SemAjanPaylas kanalı) gider, hizmet bu bilgisayarın adıyla iletir.</summary>
    class PencereKanali : IRaporKanal
    {
        public string Ad => "rapor bilgisayarı";
        public Mesaj Gonder(Mesaj m, int zaman)
        {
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
            if (!c.Tamam) throw new Exception(c["aciklama"].Contains("Bilinmeyen") ? k.Ad + " bilgisayarındaki Sem güncellenmeli." : c["aciklama"]);
            var metin = Encoding.UTF8.GetString(c.Veri);
            var j = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Deserialize<Dictionary<string, object>>(metin);
            string S(Dictionary<string, object> d, string a) => d.TryGetValue(a, out var v) && v != null ? Convert.ToString(v, CultureInfo.InvariantCulture) : "";
            bool B(Dictionary<string, object> d, string a) => d.TryGetValue(a, out var v) && v is bool b && b;
            int I(Dictionary<string, object> d, string a) { int n; return int.TryParse(S(d, a), out n) ? n : 0; }
            var r = new RDurum
            {
                Acik = B(j, "acik"), Bagli = B(j, "bagli"), GirisVar = B(j, "girisVar"), GecmisBitti = B(j, "gecmisBitti"),
                Grup = S(j, "grup"), Hesap = S(j, "hesap"), Klasor = S(j, "klasor"), Makine = S(j, "makine"), Paylasim = S(j, "paylasim"), PaylasimDurum = S(j, "paylasimDurum"),
                YedekAd = S(j, "yedekAd"), SonYedek = S(j, "sonYedek"), YedekHata = S(j, "yedekHata"),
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

    // ================================================================== Satır (rapor, grup, bilgisayar seçimi)
    /// <summary>Solda renkli nokta ya da simge, iki satır yazı, sağda soluk bilgi. Üzerine gelince açık zemin; seçilebilir.</summary>
    class RaporSatiri : Control
    {
        public Color Nokta = Color.Empty;
        public string Ikon = "", Alt = "", Sag = "", Sag2 = "";
        /// <summary>İsteğe bağlı 3. satır: dosyanın ilk satırları (atlananlarda açmadan ne olduğu görünsün). En çok 2 satır.</summary>
        public string Ozet { get => ozet; set { ozet = value ?? ""; Height = Tema.S(ozet == "" ? (Alt == "" ? 40 : 52) : 106); Invalidate(); } }
        string ozet = "";
        public Color SagRenk = Renk.Yazi3;
        public bool Secili;
        bool uzerinde;

        public RaporSatiri(string baslik, string alt = "", string sag = "")
        {
            Text = baslik; Alt = alt; Sag = sag;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand;
            Height = Tema.S(alt == "" ? 40 : 52);
        }

        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            if (Secili) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.VurguZemin);
            else if (uzerinde) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Hover);
            int x = Tema.S(12);
            if (Ikon != "")
            {
                var kare = new RectangleF(x, (Height - Tema.S(30)) / 2f, Tema.S(30), Tema.S(30));
                if (Nokta != Color.Empty) Tema.IkonKare(g, kare, Ikon, Nokta);
                else { Tema.Doldur(g, kare, Tema.S(8), Secili ? Color.White : Renk.Alan); Tema.Ikon(g, Ikon, kare, 15, Renk.Yazi2); }
                x += Tema.S(42);
            }
            else if (Nokta != Color.Empty)
            {
                float d = Tema.S(8);
                using (var b = new SolidBrush(Nokta)) g.FillEllipse(b, x, (Height - d) / 2f, d, d);
                x += Tema.S(22);
            }
            float sagG = 0;
            var fSag = Tema.Yazi(Tema.Pt.Ikincil);
            if (Sag != "" || Sag2 != "")
            {
                sagG = Math.Min(Width * 0.45f, Math.Max(Tema.Olc(g, Sag, fSag), Tema.Olc(g, Sag2, fSag)) + Tema.S(4));
                var sx = Width - Tema.S(14) - sagG;
                if (Sag2 == "") Tema.YaziCiz(g, Sag, fSag, SagRenk, new RectangleF(sx, 0, sagG, Height), StringAlignment.Far);
                else
                {
                    Tema.YaziCiz(g, Sag, Tema.YaziKalin(9f), SagRenk, new RectangleF(sx, Tema.S(8), sagG, Tema.S(18)), StringAlignment.Far);
                    Tema.YaziCiz(g, Sag2, fSag, Renk.Yazi3, new RectangleF(sx, Tema.S(27), sagG, Tema.S(18)), StringAlignment.Far);
                }
                sagG += Tema.S(16);
            }
            float w = Width - x - Tema.S(14) - sagG;
            if (ozet != "")
            {
                float yy = Tema.S(10);
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, yy, w, Tema.S(20))); yy += Tema.S(20);
                Tema.YaziCiz(g, Alt, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, yy, w, Tema.S(18))); yy += Tema.S(22);
                // Önizleme: ince kenarlı kutu içinde, gri, 2 satır
                var kut = new RectangleF(x, yy, w, Height - yy - Tema.S(8));
                Tema.Doldur(g, kut, Tema.S(6), Secili ? Color.White : Renk.Alan);
                var f = Tema.Yazi(Tema.Pt.Ikincil);
                using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                using (var b = new SolidBrush(Renk.Yazi2))
                    g.DrawString(ozet, f, b, RectangleF.Inflate(kut, -Tema.S(8), -Tema.S(4)), sf);
            }
            else if (Alt == "") Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, 0, w, Height));
            else
            {
                float orta = Height / 2f;
                Tema.YaziCiz(g, Text, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x, orta - Tema.S(19), w, Tema.S(20)));
                Tema.YaziCiz(g, Alt, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, orta + Tema.S(1), w, Tema.S(18)));
            }
        }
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


    // ================================================================== Tablo (B06: liste + sağda ayrıntı)
    /// <summary>Sütun yerleri (başlık ve satırlar aynı hesabı kullanır). TC ve rapor tarihi sağdaki ayrıntı panelinde.</summary>
    static class RaporSutun
    {
        public static readonly string[] Ad = { "Ad soyad", "Tür", "Bitiş", "Rapor no" };
        static readonly float[] Oran = { 0.42f, 0.21f, 0.22f, 0.15f }; // ad soyad ve tür geniş, tarih ve numara kısa
        public const int No = 3;
        public static RectangleF[] Bul(int genislik)
        {
            float x = Tema.S(14), w = genislik - Tema.S(24);
            var r = new RectangleF[Oran.Length];
            for (int i = 0; i < Oran.Length; i++) { r[i] = new RectangleF(x, 0, w * Oran[i] - Tema.S(10), 0); x += w * Oran[i]; }
            return r;
        }
    }

    class TabloBaslik : Control
    {
        /// <summary>Sıralanan sütun (-1: varsayılan, en yeni gelen üstte) ve yön.</summary>
        public int SiraSutun = -1; public bool SiraTers;
        /// <summary>Başlığa tıklanınca sütun numarası.</summary>
        public event Action<int> Tikla;
        int uzerinde = -1;
        public TabloBaslik()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Height = Tema.S(30);
        }
        int SutunBul(Point p)
        {
            var s = RaporSutun.Bul(Width);
            for (int i = 0; i < s.Length; i++) if (p.X >= s[i].X - Tema.S(6) && p.X < s[i].Right + Tema.S(4)) return i;
            return -1;
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = SutunBul(e.Location);
            if (i != uzerinde) { uzerinde = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Cursor = Cursors.Default; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = SutunBul(e.Location);
            if (e.Button == MouseButtons.Left && i >= 0) Tikla?.Invoke(i);
            base.OnMouseUp(e);
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var s = RaporSutun.Bul(Width);
            var f = Tema.Yazi(Tema.Pt.Ikincil);
            for (int i = 0; i < s.Length; i++)
            {
                bool aktif = i == SiraSutun;
                var renk = aktif ? Renk.Yazi : i == uzerinde ? Renk.Yazi2 : Renk.Yazi3;
                Tema.YaziCiz(g, RaporSutun.Ad[i], f, renk, new RectangleF(s[i].X, 0, s[i].Width, Height));
                if (!aktif) continue;
                // Küçük ok (vektör): yukarı = artan, aşağı = azalan
                float ax = s[i].X + Math.Min(s[i].Width - Tema.S(12), Tema.Olc(g, RaporSutun.Ad[i], f) + Tema.S(6)), ay = Height / 2f - Tema.S(1), d = Tema.S(3);
                using (var p = new Pen(renk, Math.Max(1.5f, Tema.S(1.5f))) { StartCap = System.Drawing.Drawing2D.LineCap.Round, EndCap = System.Drawing.Drawing2D.LineCap.Round, LineJoin = System.Drawing.Drawing2D.LineJoin.Round })
                {
                    if (SiraTers) g.DrawLines(p, new[] { new PointF(ax, ay - d / 2), new PointF(ax + d, ay + d / 2), new PointF(ax + d * 2, ay - d / 2) });
                    else g.DrawLines(p, new[] { new PointF(ax, ay + d / 2), new PointF(ax + d, ay - d / 2), new PointF(ax + d * 2, ay + d / 2) });
                }
            }
            Tema.Ayrac(g, 0, Width, Height - 1);
        }
    }

    /// <summary>Raporlar: bir satır bir rapor (44 px, iki satır). Seçili satır vurgu rengiyle dolar. Çift tık açar, sağ tık menü.</summary>
    class RaporTablosu : CizimListesi
    {
        int uzerindeSutun = -1;
        int uzerinde => Uzerinde;
        public string BosBaslik = "Rapor yok", BosAlt = "";
        /// <summary>Rapor no hücresine tıklanınca: (kayıt, "no"). Tek tıkla kopyalanır.</summary>
        public event Action<RKayit, string> Kopya;
        /// <summary>Öğrencinin adına tıklanınca: bütün raporları (öğrenci geçmişi).</summary>
        public event Action<RKayit> Ogrenci;
        public bool AdTiklanir = true; // öğrenci görünümünde ad tıklanmaz
        string kopyalandi = ""; // "id|alan": hücrede kısa süre "Kopyalandı" yazar
        readonly Timer kopyaZaman = new Timer { Interval = 1400 };

        /// <summary>Fare bu satırın tıklanabilir hücresinde mi: 0 = ad (öğrenci geçmişi), 3 = rapor no (RAM); değilse -1.</summary>
        int KopyaSutunu(int i, Point p)
        {
            if (i < 0 || i >= Items.Count) return -1;
            var k = (RKayit)Items[i]; var s = RaporSutun.Bul(Math.Min(Width, Parent?.Width ?? Width));
            var ust = GetItemRectangle(i).Y;
            if (AdTiklanir && k.Durum != "kontrol" && !k.ListeSatiri && k.Ad != "" && p.X >= s[0].X && p.Y - ust < Tema.S(24))
            {
                float w = TextRenderer.MeasureText(k.Ad, Tema.YaziKalin(Tema.Pt.Govde), new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
                if (p.X <= s[0].X + w + Tema.S(4)) return 0;
            }
            int c = RaporSutun.No;
            if (p.X >= s[c].X - Tema.S(6) && p.X <= s[c].Right) return k.Tur == "RAM" && k.No != "" ? c : -1;
            return -1;
        }
        public RaporTablosu()
        {
            ItemHeight = Tema.S(44);
            kopyaZaman.Tick += (s, e) => { kopyaZaman.Stop(); kopyalandi = ""; SatirYenile(kopyaSatir); };
        }
        protected override void Dispose(bool d) { if (d) { kopyaZaman.Dispose(); ipucu.Dispose(); } base.Dispose(d); }
        public RKayit Secili => SelectedIndex >= 0 ? (RKayit)Items[SelectedIndex] : null;

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = IndexFromPoint(e.Location);
            int c = KopyaSutunu(i, e.Location);
            if (c != uzerindeSutun && i == Uzerinde) { uzerindeSutun = c; SatirYenile(i); } else uzerindeSutun = c;
            var imlec = i >= 0 ? Cursors.Hand : Cursors.Default; if (Cursor != imlec) Cursor = imlec;
            IpucuGoster(SigmayanYazi(i, e.Location));
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { uzerindeSutun = -1; IpucuGoster(""); base.OnMouseLeave(e); }

        /// <summary>Satırın ikinci satırı (ad altındaki açıklama).</summary>
        public bool AdresGorunumu; // "Adres eksik" sekmesi: ikinci satırda neden yazar
        string AltYazi(RKayit k)
        {
            if (AdresGorunumu && k.VeliNeden != "") return "Kontrol: " + k.VeliNeden;
            bool eski = k.Durum == "eski", kontrol = k.Durum == "kontrol", incele = !kontrol && !eski && k.Isaret != "";
            return k.ListeSatiri ? RaporGorunumu.EksikMetin(k) + (k.Egitim != "" ? " · " + k.Egitim : "")
                    : kontrol ? "Kontrol bekliyor · " + k.Neden : incele ? "İncelenecek: " + k.Isaret : eski ? (!k.Surekli && k.SonGun != null && k.GunKaldi < 0 ? "Eski rapor (süresi doldu)" : "Eski rapor (daha yenisi var)")
                    : "Eklendi " + RaporIstemci.KisaZaman(k.Eklendi) + (k.Egitim != "" ? " · " + k.Egitim : "");
        }

        // Sığmayan ad / açıklama üzerine gelince tamamı (Osman 1.9.16)
        readonly ToolTip ipucu = new ToolTip { ShowAlways = true, InitialDelay = 300, AutoPopDelay = 30000 };
        string sonIpucu = "";
        void IpucuGoster(string t) { if (t == sonIpucu) return; sonIpucu = t; ipucu.SetToolTip(this, t); }
        string SigmayanYazi(int i, Point p)
        {
            if (i < 0 || i >= Items.Count) return "";
            var k = (RKayit)Items[i]; var s = RaporSutun.Bul(Math.Min(Width, Parent?.Width ?? Width));
            var b = GetItemRectangle(i);
            Func<string, Font, float, bool> sigmaz = (t, f, w) => t != "" && TextRenderer.MeasureText(t, f, new Size(int.MaxValue, int.MaxValue), TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width > w;
            if (p.X >= s[0].X && p.X < s[0].Right)
            {
                var ad = k.Ad != "" ? k.Ad : "Okunamayan dosya"; var alt = AltYazi(k);
                if (sigmaz(ad, Tema.YaziKalin(Tema.Pt.Govde), s[0].Width) || sigmaz(alt, Tema.Yazi(Tema.Pt.Ikincil), s[0].Width)) return ad + "\n" + alt;
            }
            else if (p.X >= s[1].X && p.X < s[1].Right && k.Alt != "") return sigmaz(k.Alt, Tema.Yazi(Tema.Pt.Ikincil), s[1].Width - Tema.S(70)) ? k.Alt : "";
            return "";
        }
        int kopyaSatir = -1;
        /// <summary>Kopyalanabilir hücreye çift tıklanınca rapor açılmasın.</summary>
        public bool SonTikKopya;
        protected override void OnMouseDown(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Right) { int i = IndexFromPoint(e.Location); if (i >= 0) SelectedIndex = i; }
            SonTikKopya = false;
            if (e.Button == MouseButtons.Left)
            {
                int i = IndexFromPoint(e.Location), c = KopyaSutunu(i, e.Location);
                if (c == 0) { SonTikKopya = true; Ogrenci?.Invoke((RKayit)Items[i]); }
                if (c > 0)
                {
                    var k = (RKayit)Items[i];
                    SonTikKopya = true; kopyalandi = k.Id + "|no"; kopyaSatir = i; kopyaZaman.Stop(); kopyaZaman.Start(); SatirYenile(i);
                    Kopya?.Invoke(k, "no");
                }
            }
            base.OnMouseDown(e);
        }

        protected override void BosCiz(Graphics g) { Tema.Kaliteli(g); Tema.BosCiz(g, ClientRectangle, Ik.Belge, BosBaslik, BosAlt); }

        /// <summary>Bitiş hücresi: tarih, rengi ve altındaki kısa not ("9 gün kaldı").</summary>
        public static (string tarih, string not, Color renk) BitisBilgisi(RKayit k)
        {
            int gun = k.GunKaldi; var son = k.SonGun;
            bool eski = k.Durum == "eski";
            string bit = k.Surekli ? "Süresiz" : son != null ? son.Value.ToString("dd.MM.yyyy") + (k.Bitis == "" ? " (yenileme)" : "") : k.SureBilinmiyor ? "Süre bilinmiyor" : "—";
            var renk = eski || k.Surekli ? Renk.Yazi3 : k.SureBilinmiyor ? Renk.TuruncuKoyu : gun < 0 ? Renk.Hata : gun <= 30 ? Renk.Turuncu : Renk.Yazi;
            string not = !eski && !k.Surekli && son != null && gun <= 30 ? (gun < 0 ? -gun + " gün önce doldu" : gun == 0 ? "bugün doluyor" : gun + " gün kaldı") : "";
            return (bit, not, renk);
        }

        /// <summary>Tür hapının rengi.</summary>
        public static Color TurRengi(RKayit k) =>
            k.Durum == "kontrol" || k.ListeSatiri ? Renk.Turuncu : k.Durum == "eski" ? Renk.Yazi3 : k.Tur == "RAM" ? Renk.Mavi : Renk.Yesil;

        // Satır önce belleğe çizilip tek seferde ekrana basılır: zemin → mavi → yazı sırası ekranda görünüp
        // seçili satır fare gezindikçe "dalgalanmasın" (Osman 1.9.8).
        protected override void OnDrawItem(DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= Items.Count) return;
            if (Mono) { SatirCiz(e); return; } // mono'nun BufferedGraphics'i satır konumunu kaydırıyor (yalnız önizleme aracı)
            using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds))
            {
                SatirCiz(new DrawItemEventArgs(bg.Graphics, e.Font, e.Bounds, e.Index, e.State, e.ForeColor, e.BackColor));
                bg.Render(e.Graphics);
            }
        }
        static readonly bool Mono = Type.GetType("Mono.Runtime") != null;
        void SatirCiz(DrawItemEventArgs e)
        {
            var k = (RKayit)Items[e.Index];
            var g = e.Graphics; Tema.Kaliteli(g);
            var b = e.Bounds;
            using (var z = new SolidBrush(Renk.Zemin)) g.FillRectangle(z, b);
            b.Width = Math.Min(b.Width, Parent?.Width ?? b.Width); // başlıkla aynı sütunlar
            bool sec = (e.State & DrawItemState.Selected) != 0;
            var sat = new RectangleF(b.X, b.Y + Tema.S(1), b.Width - Tema.S(12), b.Height - Tema.S(2)); // ince kaydırma çubuğunun (12 px) solunda biter: sağ köşeler de yuvarlak
            if (sec) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Renk.Mavi);
            else if (e.Index == uzerinde) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Renk.Hover);
            else if (e.Index % 2 == 0) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Color.FromArgb(0xF7, 0xF7, 0xF8));
            var s = RaporSutun.Bul(b.Width);
            bool eski = k.Durum == "eski", kontrol = k.Durum == "kontrol";
            var ana = sec ? Color.White : eski ? Renk.Yazi3 : Renk.Yazi;
            var ikinci = sec ? Renk.Karistir(Color.White, Renk.Mavi, 0.14) : Renk.Yazi2;
            float ust = b.Y + Tema.S(4), alt = b.Y + Tema.S(22), sh = Tema.S(18);

            bool adUstunde = e.Index == uzerinde && uzerindeSutun == 0 && !sec;
            var adAlan = new RectangleF(s[0].X, ust, s[0].Width, sh);
            var fAd = Tema.YaziKalin(Tema.Pt.Govde);
            Tema.YaziCiz(g, k.Ad != "" ? k.Ad : "Okunamayan dosya", fAd, adUstunde ? Renk.MaviKoyu : ana, adAlan);
            if (adUstunde)
            {
                float aw = Tema.Olc(g, k.Ad, fAd);
                using (var pen = new Pen(Renk.MaviKoyu)) g.DrawLine(pen, adAlan.X, adAlan.Bottom, adAlan.X + Math.Min(aw, adAlan.Width), adAlan.Bottom);
            }
            bool incele = !kontrol && !eski && k.Isaret != "";
            var altYazi = AltYazi(k);
            Tema.YaziCiz(g, altYazi, Tema.Yazi(Tema.Pt.Ikincil), sec ? ikinci : kontrol || incele ? Renk.TuruncuKoyu : Renk.Yazi2, new RectangleF(s[0].X, alt, s[0].Width, sh));

            // Tür: küçük renkli hap (seçili satırda beyaz zeminli)
            var tur = k.ListeSatiri ? RaporGorunumu.EksikHap(k) : k.Tur != "" ? k.Tur : "?";
            var renk = TurRengi(k);
            var f = Tema.YaziKalin(Tema.Pt.Etiket);
            float hy = b.Y + (b.Height - Tema.S(20)) / 2f;
            float tw;
            if (sec)
            {
                tw = Tema.Olc(g, tur, f) + Tema.S(16);
                var hap = new RectangleF(s[1].X, hy, tw, Tema.S(20));
                Tema.Doldur(g, hap, hap.Height / 2, Color.FromArgb(235, 255, 255, 255));
                Tema.YaziCiz(g, tur, f, Renk.Karistir(renk, Color.Black, 0.22), hap, StringAlignment.Center);
            }
            else tw = Tema.Hap(g, tur, s[1].X, hy, renk);
            if (k.Alt != "") Tema.YaziCiz(g, k.Alt, Tema.Yazi(Tema.Pt.Ikincil), sec ? ikinci : Renk.Yazi3, new RectangleF(s[1].X + tw + Tema.S(6), b.Y, s[1].Width - tw - Tema.S(6), b.Height));

            // Bitiş: dolmuşsa kırmızı, 30 gün içindeyse turuncu; altında kalan gün
            var (bit, not, bitRenk) = BitisBilgisi(k);
            if (sec) bitRenk = Color.White;
            var fGovde = Tema.Yazi(Tema.Pt.Govde);
            if (not != "")
            {
                Tema.YaziCiz(g, bit, fGovde, bitRenk, new RectangleF(s[2].X, ust, s[2].Width, sh));
                Tema.YaziCiz(g, not, Tema.Yazi(Tema.Pt.Ikincil), bitRenk, new RectangleF(s[2].X, alt, s[2].Width, sh));
            }
            else Tema.YaziCiz(g, bit, fGovde, bitRenk, new RectangleF(s[2].X, b.Y, s[2].Width, b.Height));

            // Rapor no yalnız RAM'de önemli (ÇÖZGER'de gösterilmez)
            KopyaHucresi(g, k, k.Tur == "RAM" && k.No != "" ? k.No : "", new RectangleF(s[3].X, b.Y, s[3].Width, b.Height), e.Index, sec ? Color.White : eski ? Renk.Yazi3 : Renk.Yazi2, sec);
        }

        /// <summary>Rapor no hücresi: üzerine gelince mavi ve kopya simgesi; tıklanınca kısa süre "Kopyalandı".</summary>
        void KopyaHucresi(Graphics g, RKayit k, string deger, RectangleF h, int satir, Color ana, bool sec)
        {
            var f = Tema.Yazi(Tema.Pt.Govde);
            if (deger == "") { Tema.YaziCiz(g, "—", f, sec ? ana : Renk.Yazi3, h); return; }
            if (kopyalandi == k.Id + "|no")
            {
                var yr = sec ? Color.White : Renk.YesilKoyu;
                Tema.Ikon(g, Ik.Tik, new RectangleF(h.X, h.Y, Tema.S(16), h.Height), 13, yr);
                Tema.YaziCiz(g, "Kopyalandı", Tema.YaziKalin(Tema.Pt.Ikincil), yr, new RectangleF(h.X + Tema.S(20), h.Y, h.Width - Tema.S(20), h.Height));
                return;
            }
            bool ust = satir == uzerinde && uzerindeSutun == RaporSutun.No;
            Tema.YaziCiz(g, deger, f, ust && !sec ? Renk.MaviKoyu : ana, h);
            if (satir == uzerinde)
            {
                float w = Tema.Olc(g, deger, f);
                if (w + Tema.S(22) < h.Width + Tema.S(8))
                    Tema.Ikon(g, Ik.Kopyala, new RectangleF(h.X + w + Tema.S(6), h.Y, Tema.S(16), h.Height), 13, sec ? Color.White : ust ? Renk.MaviKoyu : Renk.Yazi3);
            }
        }
    }

    /// <summary>Sekme gibi seçim (B06: "Tümü 10", "ÇÖZGER 4"...): seçili olan gri zeminli, sayı soluk; Vurgu verilirse (ör. kontrol bekleyen) o renkte.</summary>
    class Hap : Control
    {
        public bool Secili; bool uzerinde;
        public string Sayi = "", Ikon = "";
        public Color Vurgu = Color.Empty;
        public Hap(string metin)
        {
            Text = metin;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Height = Tema.S(Olcu.ButonKucuk + 2); Boyutla();
        }
        public void Boyutla()
        {
            using (var g = CreateGraphics())
                Width = (int)(Tema.Olc(g, Text, Tema.YaziKalin(Tema.Pt.Govde)) + (Sayi != "" ? Tema.Olc(g, Sayi, Tema.Yazi(Tema.Pt.Govde)) + Tema.S(6) : 0) + (Ikon != "" ? Tema.S(22) : 0)) + Tema.S(24);
        }
        protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var r = new RectangleF(0, 0, Width, Height);
            if (Secili) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Secili);
            else if (uzerinde) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Hover);
            var f = Tema.Yazi(Tema.Pt.Govde);
            var renk = Vurgu != Color.Empty ? Vurgu : Secili ? Renk.Yazi : Renk.Yazi2;
            float x = Tema.S(12);
            if (Ikon != "") { Tema.Ikon(g, Ikon, new RectangleF(x, 0, Tema.S(16), Height), 13, renk); x += Tema.S(22); }
            // Genişlik kalın yazıya göre ölçülür: seçilince yazı kalınlaşır, kesilmesin
            float w = Tema.Olc(g, Text, Tema.YaziKalin(Tema.Pt.Govde));
            Tema.YaziCiz(g, Text, Secili ? Tema.YaziKalin(Tema.Pt.Govde) : f, renk, new RectangleF(x, 0, w + Tema.S(4), Height));
            if (Sayi != "") Tema.YaziCiz(g, Sayi, f, Vurgu != Color.Empty ? Vurgu : Renk.Yazi3, new RectangleF(x + w + Tema.S(6), 0, Width - x - w, Height));
        }
    }

    /// <summary>
    /// Raporun ayrıntısı (B06 sağ panel): belge önizleme alanı, ad + tür, TC / rapor no (kopyala simgesiyle), tarih, bitiş, eklenme;
    /// Aç / Yazdır düğmeleri, öğrencinin bütün raporları. Kontrol bekleyen ya da incelenecek raporda turuncu bulgu kutusu.
    /// </summary>
    class RaporDenetci : Control
    {
        readonly Panel kaydirma = new Panel { AutoScroll = true, BackColor = Renk.Zemin };
        public readonly Panel Kutu;
        RKayit k; List<RKayit> gecmis = new List<RKayit>();
        bool yonetir;
        public readonly Buton AcBtn, YazdirBtn;
        public event Action<RKayit, string> Kopya;     // (kayıt, "tc" / "no")
        public event Action<RKayit> Sec, Ac, Yazdir, Kontrol, Eslestir;
        // Veli bilgisi (ikincil, kapalı gelir; yalnız "Yönet" izniyle): açılınca form arşiv bilgisayarından ister
        public event Action<RKayit> VeliIste, VeliDuzenle;
        public event Action<string, string> VeliKopya;   // (alan adı, değer)
        bool veliAcik, veliVar, veliElle; string veliAnahtar = "", veliAd = "", veliTel = "", veliAdres = "", veliHata = "";
        bool VeliGorunur => yonetir && k != null && !k.ListeSatiri && k.Durum != "kontrol" && k.Ad != "";
        /// <summary>Formun getirdiği veli bilgisi (anahtar o an seçili öğrenciye ait değilse yok sayılır).</summary>
        public void VeliAyarla(string anahtar, string ad, string tel, string adres, bool elle, string hata)
        {
            if (anahtar != veliAnahtar) return;
            veliVar = hata == ""; veliAd = ad; veliTel = tel; veliAdres = adres; veliElle = elle; veliHata = hata;
            Yerlestir();
        }
        readonly List<(RectangleF alan, Action tik)> tiklar = new List<(RectangleF, Action)>();
        int uzerinde = -1, dugmeH; string kopyalandi = "";
        readonly Timer kopyaZaman = new Timer { Interval = 1400 };
        // Öğrenci fotoğrafı (rapordan; RaporlarForm yükler). Bulanık kopya kutunun zemini olur.
        Image foto; Bitmap fotoZemin; string fotoAnahtar = "";
        /// <summary>Bu kaydın fotoğraf anahtarı (öğrencinin raporlarının kimlikleri, en yenisi önce); fotoğraf istenecek raporlar.</summary>
        public string FotoAnahtar => fotoAnahtar;

        /// <summary>Fotoğrafı gösterir (null: belge çizimi). Anahtar o an seçili öğrenciye ait değilse yok sayılır.</summary>
        public void FotoAyarla(string anahtar, Image img)
        {
            if (anahtar != fotoAnahtar || ReferenceEquals(img, foto)) return;
            foto = img; fotoZemin?.Dispose(); fotoZemin = null;
            if (img != null)
                try
                {
                    // Çok küçültüp geri büyütmek yumuşak bir bulanıklık verir (GDI+'ta bulanıklaştırma yok)
                    fotoZemin = new Bitmap(6, 6);
                    using (var g = Graphics.FromImage(fotoZemin)) { g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.DrawImage(img, new Rectangle(0, 0, 6, 6)); }
                }
                catch { fotoZemin = null; }
            Invalidate();
        }

        public RaporDenetci()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin;
            AcBtn = new Buton("Aç", Ik.Goz, ButonTuru.Birincil); YazdirBtn = new Buton("Yazdır", Ik.Yazdir, ButonTuru.Ikincil);
            AcBtn.Click += (s, e) =>
            {
                if (k == null) return;
                if (k.ListeSatiri) { if (k.Benzer == null) return; if (yonetir) Eslestir?.Invoke(k); else Ac?.Invoke(k.Benzer); return; }
                if (k.Durum == "kontrol" && yonetir) Kontrol?.Invoke(k); else Ac?.Invoke(k);
            };
            YazdirBtn.Click += (s, e) =>
            {
                if (k == null) return;
                if (k.ListeSatiri) { if (k.Benzer != null) { if (yonetir) Ac?.Invoke(k.Benzer); else Yazdir?.Invoke(k.Benzer); } return; }
                if (k.Durum == "kontrol") Ac?.Invoke(k); else Yazdir?.Invoke(k);
            };
            Controls.Add(AcBtn); Controls.Add(YazdirBtn);
            // Çizim ve düğmeler birlikte kayar. Tekerlek iletisi düğmelerden de üst panele ulaşır.
            kaydirma.Controls.Add(this);
            Kutu = InceKaydirma.Sar(kaydirma);
            Kutu.Resize += (s, e) => Yerlestir();
            kopyaZaman.Tick += (s, e) => { kopyaZaman.Stop(); kopyalandi = ""; Invalidate(); };
            Goster(null, null, false);
        }
        protected override void Dispose(bool d) { if (d) kopyaZaman.Dispose(); base.Dispose(d); }

        public RKayit Kayit => k;
        /// <summary>Veli bilgisi bölümünü açar (yoksa arşiv bilgisayarından ister).</summary>
        public void VeliAc() { veliAcik = true; if (VeliGorunur && !veliVar) VeliIste?.Invoke(k); Yerlestir(); }

        public void Goster(RKayit kayit, IEnumerable<RKayit> ogrenciRaporlari, bool yonetir)
        {
            k = kayit; this.yonetir = yonetir;
            gecmis = ogrenciRaporlari?.ToList() ?? new List<RKayit>();
            var fa = string.Join(",", gecmis.Where(x => x.Durum == "guncel" || x.Durum == "eski").Select(x => x.Id).Take(8));
            if (fa != fotoAnahtar) { fotoAnahtar = fa; foto = null; fotoZemin?.Dispose(); fotoZemin = null; }
            var va = k?.VeliAnahtari ?? "";
            if (va != veliAnahtar)
            {
                kaydirma.AutoScrollPosition = Point.Empty;
                veliAnahtar = va; veliVar = false; veliHata = ""; veliAd = veliTel = veliAdres = "";
                if (VeliGorunur && veliAcik) VeliIste?.Invoke(k);
            }
            bool kontrol = k?.Durum == "kontrol";
            bool liste = k != null && k.ListeSatiri;
            AcBtn.Text = liste ? (yonetir ? "Eşleştir" : "Raporu aç") : kontrol && yonetir ? "Kontrol et" : "Aç";
            AcBtn.Ikon = liste ? (yonetir ? Ik.Tik : Ik.Goz) : kontrol && yonetir ? Ik.Duzenle : Ik.Goz;
            YazdirBtn.Text = liste ? (yonetir ? "Raporu aç" : "Yazdır") : kontrol ? "Dosyayı aç" : "Yazdır"; YazdirBtn.Ikon = liste ? (yonetir ? Ik.Goz : Ik.Yazdir) : kontrol ? Ik.Ac : Ik.Yazdir;
            Yerlestir();
        }

        void Yerlestir()
        {
            // Sar, yerel çubuğu gizlemek için iç paneli genişletir. Görünen genişliği kullan.
            Width = Kutu.ClientSize.Width;
            Height = Math.Max(Kutu.ClientSize.Height, Duzen(null));
            tiklar.Clear(); uzerinde = -1;
            Kutu.Invalidate(true);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = tiklar.FindIndex(t => t.alan.Contains(e.Location));
            if (i != uzerinde) { uzerinde = i; Cursor = i >= 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseUp(MouseEventArgs e)
        {
            int i = tiklar.FindIndex(t => t.alan.Contains(e.Location));
            if (e.Button == MouseButtons.Left && i >= 0) tiklar[i].tik();
            base.OnMouseUp(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, 0, 0, Height);
            if (k == null) { Tema.BosCiz(g, ClientRectangle, Ik.Belge, "Rapor seçin", "Ayrıntılar ve öğrencinin bütün raporları burada görünür."); return; }
            Duzen(g);
        }

        /// <summary>
        /// Vesikalık: 4:5 oranında kırpılır (yatay fotoğrafta ortadan, dikeyde yüz üstte olduğu için üstten), kaynaktan en çok
        /// %25 büyütülür (bulanıklaşmasın; daha küçükse küçük gösterilir). Beyaz ince çerçeve, yumuşak gölge; zemin aynı
        /// fotoğrafın soluk, bulanık hâli.
        /// </summary>
        void FotoCiz(Graphics g, RectangleF kutu)
        {
            float r = Tema.S(Olcu.KartYaricap);
            using (var yol = Tema.Yuvarlak(kutu, r))
            {
                var eski = g.Clip; g.SetClip(yol, CombineMode.Intersect);
                if (fotoZemin != null)
                {
                    var im = g.InterpolationMode; var po = g.PixelOffsetMode;
                    g.InterpolationMode = InterpolationMode.HighQualityBilinear; g.PixelOffsetMode = PixelOffsetMode.Half;
                    using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(fotoZemin, Rectangle.Round(RectangleF.Inflate(kutu, kutu.Width * 0.1f, kutu.Height * 0.1f)), 0, 0, fotoZemin.Width, fotoZemin.Height, GraphicsUnit.Pixel, ia); }
                    g.InterpolationMode = im; g.PixelOffsetMode = po;
                    using (var b = new SolidBrush(Color.FromArgb(150, Renk.Alan))) g.FillRectangle(b, kutu);
                }
                else using (var b = new SolidBrush(Renk.Alan)) g.FillRectangle(b, kutu);
                g.Clip = eski;
            }
            // Kırpma (4:5)
            float sw = foto.Width, sh = foto.Height, kx = 0, ky = 0, kw = sw, kh = sh;
            if (sw / sh > 0.8f) { kw = sh * 0.8f; kx = (sw - kw) / 2f; } else { kh = sw / 0.8f; ky = (sh - kh) * 0.3f; }
            float hh = Math.Min(kutu.Height - Tema.S(44), kh * 1.25f), ww = hh * 0.8f;
            var alan = new RectangleF((float)Math.Round(kutu.X + (kutu.Width - ww) / 2f), (float)Math.Round(kutu.Y + (kutu.Height - hh) / 2f), (float)Math.Round(ww), (float)Math.Round(hh));
            float fr = Tema.S(10);
            for (int i = 3; i >= 1; i--) // yumuşak gölge
                using (var gy = Tema.Yuvarlak(new RectangleF(alan.X - i, alan.Y - i + Tema.S(3), alan.Width + i * 2, alan.Height + i * 2), fr + i))
                using (var b = new SolidBrush(Color.FromArgb(10, 20, 30, 50))) g.FillPath(b, gy);
            Tema.Doldur(g, RectangleF.Inflate(alan, Tema.S(2), Tema.S(2)), fr + Tema.S(2), Color.White);
            using (var yol = Tema.Yuvarlak(alan, fr))
            {
                var eski = g.Clip; g.SetClip(yol, CombineMode.Intersect);
                var im = g.InterpolationMode; var po = g.PixelOffsetMode;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic; g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                using (var ia = new ImageAttributes()) { ia.SetWrapMode(WrapMode.TileFlipXY); g.DrawImage(foto, Rectangle.Round(alan), kx, ky, kw, kh, GraphicsUnit.Pixel, ia); }
                g.InterpolationMode = im; g.PixelOffsetMode = po;
                g.Clip = eski;
                using (var p = new Pen(Color.FromArgb(36, 0, 0, 0))) g.DrawPath(p, yol);
            }
        }

        /// <summary>İçerik yüksekliğini döndürür. Düğmeler yalnız ölçüm sırasında yerleşir.</summary>
        int Duzen(Graphics g)
        {
            bool ciz = g != null;
            if (k == null) { AcBtn.Visible = YazdirBtn.Visible = false; return 0; }
            Graphics olc = g ?? CreateGraphics();
            try
            {
                if (ciz) tiklar.Clear();
                float pay = Tema.S(20), x = pay, w = Width - pay * 2, y = Tema.S(16);
                bool kontrol = k.Durum == "kontrol";

                // Belge önizleme alanı: öğrencinin fotoğrafı (rapordan), yoksa sayfa çizimi
                float oh = Tema.S(176);
                if (ciz && foto != null) FotoCiz(g, new RectangleF(x, y, w, oh));
                else if (ciz)
                {
                    var kutu = new RectangleF(x, y, w, oh);
                    Tema.Doldur(g, kutu, Tema.S(Olcu.KartYaricap), Renk.Alan);
                    float sh = oh - Tema.S(24), sw = sh * 0.74f;
                    var sayfa = new RectangleF(kutu.X + (kutu.Width - sw) / 2f, kutu.Y + Tema.S(12), sw, sh);
                    using (var gb = new SolidBrush(Color.FromArgb(14, 0, 0, 0))) g.FillRectangle(gb, sayfa.X + 1, sayfa.Y + 2, sayfa.Width, sayfa.Height);
                    Tema.Doldur(g, sayfa, Tema.S(2), Color.White, Renk.Cizgi);
                    float ly = sayfa.Y + Tema.S(14), lx = sayfa.X + Tema.S(12), lw = sayfa.Width - Tema.S(24);
                    Tema.Doldur(g, new RectangleF(lx, ly, lw * 0.45f, Tema.S(6)), Tema.S(2), Color.FromArgb(0xDA, 0xDA, 0xDE)); ly += Tema.S(18);
                    foreach (var o in new[] { 1f, 0.95f, 0.7f, 1f, 0.55f, 0.9f, 1f, 0.8f })
                    { Tema.Doldur(g, new RectangleF(lx, ly, lw * o, Tema.S(3)), Tema.S(1.5f), Color.FromArgb(0xE6, 0xE6, 0xEA)); ly += Tema.S(9); }
                }
                y += oh + Tema.S(18);

                // Ad + tür hapı
                var fAd = Tema.YaziKalin(Tema.Pt.Baslik);
                var tur = k.ListeSatiri ? RaporGorunumu.EksikHap(k) : k.Tur != "" ? k.Tur : "?";
                float hapW = Tema.Olc(olc, tur, Tema.YaziKalin(Tema.Pt.Etiket)) + Tema.S(16);
                float adW = Math.Min(Tema.Olc(olc, k.Ad != "" ? k.Ad : "Okunamayan dosya", fAd) + Tema.S(2), w - hapW - Tema.S(10));
                if (ciz)
                {
                    Tema.YaziCiz(g, k.Ad != "" ? k.Ad : "Okunamayan dosya", fAd, Renk.Yazi, new RectangleF(x, y, adW, Tema.S(24)));
                    Tema.Hap(g, tur, x + adW + Tema.S(8), y + Tema.S(2), RaporTablosu.TurRengi(k));
                }
                y += Tema.S(32);

                // Bulgu kutusu: kontrol bekliyor / incelenecek / süresi doldu
                string bb = "", ba = ""; Color br = Renk.Turuncu;
                var (bit, not, bitRenk) = RaporTablosu.BitisBilgisi(k);
                if (kontrol) { bb = "Kontrol bekliyor"; ba = k.Neden != "" ? k.Neden : "Bilgiler okunamadı; kontrol edip arşive alın."; }
                else if (k.ListeSatiri)
                {
                    bb = k.Eksik == "ikisi" ? "RAM ve ÇÖZGER raporu eksik" : k.Eksik + " raporu eksik"; ba = "Öğrenci listesinde var; arşivde geçerli " + (k.Eksik == "ikisi" ? "RAM ve ÇÖZGER raporu" : k.Eksik + " raporu") + " yok." + (k.Neden != "" ? " " + k.Neden + "." : ""); br = Renk.Turuncu;
                    if (k.Benzer != null)
                    {
                        var bt = k.Benzer.Tc != "" && !k.Benzer.Tc.StartsWith("AD:") ? k.Benzer.Tc : "okunamadı";
                        ba += "\nArşivde benzer bir " + k.Benzer.Tur + " raporu var: " + k.Benzer.Ad + " (TC " + bt + "). TC ya da ad yanlış okunmuş olabilir; aynı öğrenciyse eşleştirin.";
                    }
                }
                else if (k.Isaret != "" && k.Durum == "guncel") { bb = "İncelenecek"; ba = k.Isaret; }
                else if (k.Durum == "guncel" && !k.Surekli && k.GunKaldi < 0) { bb = "Süresi doldu"; ba = not + ". Birkaç dakika içinde Eskiler'e alınır; yenisi gruba atılınca arşive girer."; br = Renk.Hata; }
                if (bb != "")
                {
                    var fa = Tema.Yazi(Tema.Pt.Ikincil);
                    float th = (float)Math.Ceiling(olc.MeasureString(ba, fa, (int)(w - Tema.S(48))).Height);
                    float kh = Tema.S(14) + Tema.S(20) + th + Tema.S(12);
                    if (ciz)
                    {
                        var kutu = new RectangleF(x, y, w, kh);
                        Tema.Doldur(g, kutu, Tema.S(Olcu.KartYaricap), Renk.Ton(br, 0.10));
                        var koyu = Renk.Karistir(br, Color.Black, 0.25);
                        Tema.Ikon(g, br == Renk.Yazi3 ? Ik.Bilgi : Ik.Uyari, new RectangleF(x + Tema.S(12), y + Tema.S(12), Tema.S(18), Tema.S(20)), 16, koyu);
                        Tema.YaziCiz(g, bb, Tema.YaziKalin(Tema.Pt.Govde), koyu, new RectangleF(x + Tema.S(38), y + Tema.S(12), w - Tema.S(48), Tema.S(20)));
                        Tema.YaziCiz(g, ba, fa, koyu, new RectangleF(x + Tema.S(38), y + Tema.S(34), w - Tema.S(48), th + Tema.S(2)), StringAlignment.Near, StringAlignment.Near, false);
                    }
                    y += kh + Tema.S(14);
                }

                // Anahtar-değer satırları
                var fk = Tema.Yazi(Tema.Pt.Govde);
                float aw = Tema.S(96), rh = Tema.S(26);
                void Satir(string anahtar, string deger, Color? renk = null, string kopya = null)
                {
                    if (string.IsNullOrEmpty(deger)) return;
                    if (ciz)
                    {
                        Tema.YaziCiz(g, anahtar, fk, Renk.Yazi2, new RectangleF(x, y, aw, rh));
                        float dw = Math.Min(Tema.Olc(g, deger, fk) + Tema.S(2), w - aw - (kopya != null ? Tema.S(26) : 0));
                        Tema.YaziCiz(g, deger, fk, renk ?? Renk.Yazi, new RectangleF(x + aw, y, dw, rh));
                        if (kopya != null)
                        {
                            var ka = new RectangleF(x + aw + dw + Tema.S(4), y + (rh - Tema.S(22)) / 2f, Tema.S(22), Tema.S(22));
                            int i = tiklar.Count; var kk = k; var alan = kopya;
                            tiklar.Add((ka, () => { kopyalandi = kk.Id + "|" + alan; kopyaZaman.Stop(); kopyaZaman.Start(); Invalidate(); Kopya?.Invoke(kk, alan); }));
                            bool tamam = kopyalandi == k.Id + "|" + kopya;
                            if (i == uzerinde && !tamam) Tema.Doldur(g, ka, Tema.S(5), Renk.Hover);
                            Tema.Ikon(g, tamam ? Ik.Tik : Ik.Kopyala, ka, 13, tamam ? Renk.YesilKoyu : i == uzerinde ? Renk.Yazi : Renk.Yazi3);
                        }
                    }
                    y += rh;
                }
                bool tcVar = k.Tc != "" && !k.Tc.StartsWith("AD:");
                Satir("TC", tcVar ? k.Tc : kontrol ? "okunamadı" : "", tcVar ? (Color?)null : Renk.Yazi3, tcVar ? "tc" : null);
                Satir("Rapor no", k.No != "" && (k.Tur == "RAM" || k.ListeSatiri) ? k.No : "", null, k.No != "" ? "no" : null);
                if (!k.ListeSatiri)
                {
                    Satir("Rapor tarihi", k.Tarih != "" ? RaporIstemci.Tarih(k.Tarih) : "");
                    Satir("Bitiş", bit != "—" ? bit + (k.SonGun != null && k.GunKaldi >= 0 && not == "" && k.Durum == "guncel" ? " · " + k.GunKaldi + " gün" : not != "" ? " · " + not : "") : "", bitRenk == Renk.Yazi ? (Color?)null : bitRenk);
                    if (k.Alt != "") Satir("Alt tür", k.Alt);
                    Satir("Eklendi", k.Eklendi != "" ? Buyuk(RaporIstemci.KisaZaman(k.Eklendi)) + (k.Gonderen != "" ? " · " + k.Gonderen : "") : "");
                }
                Satir("Eğitim", k.Egitim);
                y += Tema.S(12);

                // Düğmeler
                bool dugme = !k.ListeSatiri || k.Benzer != null;
                // Düğmeler çizim sırasında yerleştirilmez (taşımak yeniden çizim tetikleyip takılmaya yol açıyordu)
                if (!ciz) { AcBtn.Visible = YazdirBtn.Visible = dugme; if (dugme) dugmeH = SaglikDenetci.IkiDugme(AcBtn, YazdirBtn, x, y, w); }
                if (dugme) y += dugmeH + Tema.S(22);

                // Veli bilgisi: ikincil, küçük; kapalı gelir. Satıra tıklayınca kopyalanır, kalem elle düzeltir.
                if (VeliGorunur)
                {
                    float hh = Tema.S(26);
                    if (ciz)
                    {
                        int hi = tiklar.Count; var kk = k;
                        tiklar.Add((new RectangleF(x, y, w - (veliAcik && veliVar ? Tema.S(28) : 0), hh), () =>
                        {
                            if (!veliAcik) VeliAc();
                            else { veliAcik = false; Yerlestir(); }
                        }));
                        var hr = hi == uzerinde ? Renk.Yazi2 : Renk.Yazi3;
                        Tema.Ikon(g, veliAcik ? Ik.AsagiOk : Ik.Sag, new RectangleF(x - Tema.S(2), y + (hh - Tema.S(16)) / 2f, Tema.S(16), Tema.S(16)), 12, hr);
                        Tema.YaziCiz(g, "Veli bilgisi", Tema.YaziKalin(Tema.Pt.Etiket), hr, new RectangleF(x + Tema.S(16), y, w - Tema.S(48), hh));
                        if (veliAcik && veliVar)
                        {
                            var pa = new RectangleF(x + w - Tema.S(22), y + (hh - Tema.S(22)) / 2f, Tema.S(22), Tema.S(22));
                            int pi = tiklar.Count; tiklar.Add((pa, () => VeliDuzenle?.Invoke(kk)));
                            if (pi == uzerinde) Tema.Doldur(g, pa, Tema.S(5), Renk.Hover);
                            Tema.Ikon(g, Ik.Duzenle, pa, 13, pi == uzerinde ? Renk.Yazi : Renk.Yazi3);
                        }
                    }
                    y += hh;
                    if (veliAcik)
                    {
                        var fv = Tema.Yazi(Tema.Pt.Ikincil);
                        float lw2 = Tema.S(60);
                        if (!veliVar)
                        {
                            if (ciz) Tema.YaziCiz(g, veliHata != "" ? "Alınamadı: " + veliHata : "Okunuyor…", fv, veliHata != "" ? Renk.HataKoyu : Renk.Yazi3, new RectangleF(x + Tema.S(16), y, w - Tema.S(16), Tema.S(22)));
                            y += Tema.S(24);
                        }
                        else
                        {
                            foreach (var (etiket, alan, deger) in new[] { ("Veli", "ad", veliAd), ("Telefon", "tel", veliTel), ("Adres", "adres", veliAdres) })
                            {
                                float vw = w - Tema.S(16) - lw2 - Tema.S(22);
                                float th = deger == "" ? Tema.S(18) : (float)Math.Ceiling(olc.MeasureString(deger, fv, (int)vw).Height);
                                float rh2 = Math.Max(Tema.S(22), th + Tema.S(6));
                                if (ciz)
                                {
                                    Tema.YaziCiz(g, etiket, fv, Renk.Yazi3, new RectangleF(x + Tema.S(16), y, lw2, Tema.S(22)));
                                    if (deger == "") Tema.YaziCiz(g, "—", fv, Renk.Yazi3, new RectangleF(x + Tema.S(16) + lw2, y, vw, Tema.S(22)));
                                    else
                                    {
                                        var ra = new RectangleF(x + Tema.S(16) + lw2 - Tema.S(4), y, vw + Tema.S(4), rh2);
                                        int ri = tiklar.Count; var d2 = deger; var e2 = etiket; var a2 = alan; var kk = k;
                                        tiklar.Add((ra, () => { kopyalandi = kk.Id + "|v:" + a2; kopyaZaman.Stop(); kopyaZaman.Start(); Invalidate(); VeliKopya?.Invoke(e2, d2); }));
                                        if (ri == uzerinde) Tema.Doldur(g, ra, Tema.S(5), Renk.Hover);
                                        Tema.YaziCiz(g, deger, fv, Renk.Yazi2, new RectangleF(x + Tema.S(16) + lw2, y + Tema.S(2), vw, th + Tema.S(2)), StringAlignment.Near, StringAlignment.Near, false);
                                        if (kopyalandi == k.Id + "|v:" + alan) Tema.Ikon(g, Ik.Tik, new RectangleF(x + w - Tema.S(20), y + Tema.S(2), Tema.S(18), Tema.S(18)), 13, Renk.YesilKoyu);
                                    }
                                }
                                y += rh2;
                            }
                            if (ciz && veliElle) Tema.YaziCiz(g, "Elle düzeltildi", Tema.Yazi(Tema.Pt.Etiket), Renk.Yazi3, new RectangleF(x + Tema.S(16), y, w - Tema.S(16), Tema.S(18)));
                            y += veliElle ? Tema.S(20) : Tema.S(4);
                        }
                    }
                    y += Tema.S(10);
                }

                // Öğrencinin raporları
                if (gecmis.Count > 0 && !kontrol)
                {
                    if (ciz) Tema.YaziCiz(g, "Öğrencinin raporları", Tema.YaziKalin(Tema.Pt.Etiket), Renk.Yazi3, new RectangleF(x, y, w, Tema.S(16)));
                    y += Tema.S(24);
                    float sh2 = Tema.S(34);
                    float listeH = gecmis.Count * sh2 + Tema.S(8);
                    if (ciz)
                    {
                        Tema.Doldur(g, new RectangleF(x, y, w, listeH), Tema.S(Olcu.KartYaricap), Renk.Alan);
                        float sy = y + Tema.S(4);
                        foreach (var r in gecmis)
                        {
                            var alan = new RectangleF(x + Tema.S(4), sy, w - Tema.S(8), sh2);
                            int i = tiklar.Count; var rr = r;
                            tiklar.Add((alan, () => Sec?.Invoke(rr)));
                            if (r.Id == k.Id) Tema.Doldur(g, alan, Tema.S(6), Color.White);
                            else if (i == uzerinde) Tema.Doldur(g, alan, Tema.S(6), Renk.HoverSaydam);
                            Tema.Hap(g, r.Tur != "" ? r.Tur : "?", alan.X + Tema.S(8), alan.Y + (sh2 - Tema.S(20)) / 2f, RaporTablosu.TurRengi(r));
                            string yil(string iso) => iso != null && iso.Length >= 4 ? iso.Substring(0, 4) : "";
                            var bas = yil(r.Tarih); var son = r.Surekli ? "süresiz" : r.SonGun?.Year.ToString() ?? "";
                            var aralik = bas != "" && son != "" ? bas + " – " + son : bas + son;
                            if (r.Durum == "eski") aralik += " · eski";
                            Tema.YaziCiz(g, aralik, Tema.Yazi(Tema.Pt.Ikincil + 0.4f), r.Durum == "eski" ? Renk.Yazi3 : Renk.Yazi2, new RectangleF(alan.X, alan.Y, alan.Width - Tema.S(10), sh2), StringAlignment.Far);
                            sy += sh2;
                        }
                    }
                    y += listeH;
                }
                return (int)Math.Ceiling(y + Tema.S(16));
            }
            finally { if (g == null) olc.Dispose(); }
        }

        static string Buyuk(string s) => s.Length > 0 ? char.ToUpper(s[0], new CultureInfo("tr-TR")) + s.Substring(1) : s;
    }

    /// <summary>Raporlar üst satırı: (pencerede) başlık, durum noktası, bağlantı durumu ve kısa bilgi; sağda arama ve düğmeler (çocuk denetimler).</summary>
    class RaporUst : Panel
    {
        public string Baslik = "", Durum = "", Alt = "";
        public Color Ton = Renk.Yazi;
        public int Pay, Sinir = int.MaxValue;
        public bool Cizgi;
        // Pencere önde değilken de görünsün; yalnız yazı sığmayınca (Osman 1.9.16)
        readonly ToolTip ipucu = new ToolTip { ShowAlways = true, InitialDelay = 250, AutoPopDelay = 30000 };
        string sonIpucu = "";
        public RaporUst()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin;
        }
        protected override void Dispose(bool d) { if (d) ipucu.Dispose(); base.Dispose(d); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            float x = Pay, h = Height - (Cizgi ? 0 : Tema.S(12)), son = Math.Min(Width, Sinir);
            if (Baslik != "")
            {
                var fb = Tema.YaziKalin(Tema.Pt.Baslik);
                float bw = Tema.Olc(g, Baslik, fb);
                Tema.YaziCiz(g, Baslik, fb, Renk.Yazi, new RectangleF(x, 0, bw + Tema.S(4), h));
                x += bw + Tema.S(14);
            }
            var nokta = Ton == Renk.YesilKoyu ? Renk.Yesil : Ton == Renk.MaviKoyu ? Renk.Mavi : Ton == Renk.HataKoyu ? Renk.Hata : Renk.Yazi3;
            Tema.Nokta(g, x + Tema.S(4), h / 2f, nokta);
            x += Tema.S(14);
            var f = Tema.Yazi(Tema.Pt.Ikincil + 0.4f);
            var metin = Durum + (Alt != "" ? " · " + Alt : "");
            Tema.YaziCiz(g, metin, f, Ton == Renk.HataKoyu ? Renk.HataKoyu : Renk.Yazi2, new RectangleF(x, 0, Math.Max(0, son - x), h));
            var tip = Tema.Olc(g, metin, f) > son - x ? Durum + (Alt != "" ? "\n" + Alt : "") : "";
            if (tip != sonIpucu) { sonIpucu = tip; ipucu.SetToolTip(this, tip); }
            if (Cizgi) Tema.Ayrac(g, 0, Width, Height - 1);
        }
    }

    // ================================================================== Ortak görünüm (panel sayfası ve Raporlar penceresi)
    class RaporGorunumu : Panel
    {
        readonly Func<IRaporKanal> kanalBul;
        readonly bool panelde;
        readonly Action ayarlar;
        readonly Action<string, int> kaydet;
        IRaporKanal kanal; RDurum d; string sonImza = "", sonHata = "";
        readonly RaporUst ust;
        readonly RaporDenetci denetci;
        readonly Label ozet, bilgi;
        readonly InceCubuk cubuk;
        readonly Buton klasorBtn, ayarBtn;
        readonly Giris ara;
        readonly List<Hap> haplar = new List<Hap>();
        readonly Panel ogrBar; readonly Label ogrAd, ogrAlt; string ogrenciTc = ""; // öğrenci geçmişi görünümü
        readonly Hap hapKontrol; bool kontrolGorunur; // görünürlük kendi bayrağıyla (Visible, pencere gizliyken false döner)
        readonly Hap hapYok, hapAdres, hapAktar, hapAtlanan, hapYazdir, geriAl; string geriAlId = "";
        readonly HashSet<Hap> gizli = new HashSet<Hap>();
        readonly TabloBaslik tbas;
        readonly RaporTablosu tablo;
        readonly System.Windows.Forms.Timer zaman = new System.Windows.Forms.Timer { Interval = 15000 }, bilgiZaman = new System.Windows.Forms.Timer { Interval = 4000 };
        string filtre = "tumu", sureTur = "";
        readonly List<Hap> sureHaplar = new List<Hap>();
        // Eksik raporlar görünümünde ikinci satır: Tümü / İkisi de eksik / RAM eksik / ÇÖZGER eksik + listeyi güncelle (Osman 1.9.8)
        readonly List<Hap> eksikHaplar = new List<Hap>(); Hap hapListe; string eksikTur = "";
        bool aliniyor, klasorVar;
        readonly ToolTip ipucu = new ToolTip();
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        /// <summary>Kurulmamış/kapalı durumda gösterilecek açıklama (panelde rapor bilgisayarının adı).</summary>
        public Func<(string baslik, string alt, bool kur)> KanalYokMetni;
        public Func<string> KurYazisi = () => "Kur";

        public RaporGorunumu(Func<IRaporKanal> kanalBul, bool panelde, Action ayarlar, Action<string, int> kaydet)
        {
            this.kanalBul = kanalBul; this.panelde = panelde; this.ayarlar = ayarlar; this.kaydet = kaydet;
            BackColor = Renk.Zemin;
            ust = new RaporUst { Baslik = panelde ? "" : "Raporlar", Durum = "Bağlanıyor…" };
            cubuk = new InceCubuk { Visible = false };
            klasorBtn = new Buton("", Ik.KlasorAc, ButonTuru.Sade) { Size = Tema.S(Olcu.Buton, Olcu.Buton) };
            ipucu.SetToolTip(klasorBtn, "Arşiv klasörünü aç");
            ayarBtn = new Buton("", Ik.Ayar, ButonTuru.Sade) { Size = Tema.S(Olcu.Buton, Olcu.Buton) };
            ipucu.SetToolTip(ayarBtn, "Rapor arşivi ayarları");
            ust.Controls.AddRange(new Control[] { klasorBtn, ayarBtn, cubuk });
            klasorBtn.Click += (s, e) => KlasoruAc();
            ayarBtn.Click += (s, e) => ayarlar?.Invoke();
            if (!panelde) ayarBtn.Visible = false;

            ara = new Giris { Ara = true, Ipucu = "Ad, TC ya da rapor no" };
            ara.TextChanged += (s, e) => { if (ogrenciTc != "") { ogrenciTc = ""; tablo.AdTiklanir = true; Diz(); } Listele(); };
            ara.Kutu.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Down && tablo.Items.Count > 0) { tablo.Focus(); if (tablo.SelectedIndex < 0) tablo.SelectedIndex = 0; e.Handled = true; }
                if (e.KeyCode == Keys.Enter && tablo.Items.Count > 0) { e.SuppressKeyPress = true; Ac((RKayit)tablo.Items[Math.Max(0, tablo.SelectedIndex)]); }
            };
            foreach (var (kod, ad) in new[] { ("tumu", "Tümü"), ("cozger", "ÇÖZGER"), ("ram", "RAM"), ("sure", "Süresi yaklaşan"), ("eski", "Eskiler") })
            {
                var h = new Hap(ad) { Tag = kod, Secili = kod == filtre };
                h.Click += (s, e) => { filtre = (string)((Hap)s).Tag; foreach (var x in haplar) { x.Secili = x == s; x.Invalidate(); } Listele(); };
                haplar.Add(h);
            }
            hapKontrol = new Hap("Kontrol bekleyen") { Tag = "kontrol", Vurgu = Renk.TuruncuKoyu };
            hapKontrol.Click += (s, e) => { filtre = "kontrol"; foreach (var x in haplar) { x.Secili = x == hapKontrol; x.Invalidate(); } Listele(); };
            haplar.Add(hapKontrol);
            // Öğrenci listesinde olup arşivde raporu olmayanlar (panelde, liste yapıştırıldıysa)
            hapYok = new Hap("Eksik raporlar") { Tag = "yok" };
            hapYok.Click += (s, e) => { filtre = "yok"; foreach (var x in haplar) { x.Secili = x == hapYok; x.Invalidate(); } Listele(); };
            haplar.Add(hapYok);
            hapAdres = new Hap("Adres eksik") { Tag = "adres" };
            hapAdres.Click += (s, e) => { filtre = "adres"; foreach (var x in haplar) { x.Secili = x == hapAdres; x.Invalidate(); } VeliEksikAl(); Listele(); };
            haplar.Add(hapAdres);
            // Atlananlar (rapor değil / okunamadı / büyük): ayrı pencerede gözden geçirilir
            hapAtlanan = new Hap("Atlananlar") { Tag = "atlanan" };
            hapAtlanan.Click += (s, e) => AtlananlariAc();
            haplar.Add(hapAtlanan);
            hapAktar = new Hap("Eski raporları içe aktar…") { Tag = "aktar" };
            hapAktar.Click += (s, e) =>
            {
                var m = new AcilirMenu();
                m.Ekle("Klasörden…", Ik.KlasorAc, () => IceAktar(false));
                m.Ekle("ZIP dosyasından…", Ik.KlasorAc, () => IceAktar(true));
                m.ImlecteGoster(FindForm());
            };
            haplar.Add(hapAktar); gizli.Add(hapAktar);
            // Yenileme görünümünde: aylık listeyi yazdır
            hapYazdir = new Hap("Aylık liste") { Tag = "yazdir", Ikon = Ik.Yazdir };
            hapYazdir.Click += (s, e) => AylikListe();
            haplar.Add(hapYazdir);
            gizli.Add(hapKontrol); gizli.Add(hapYok); gizli.Add(hapAdres); gizli.Add(hapAtlanan); gizli.Add(hapYazdir);
            // Süresi yaklaşan görünümünde ikinci satır: Tümü / RAM / ÇÖZGER
            foreach (var (kod, ad) in new[] { ("", "Tümü"), ("RAM", "RAM"), ("ÇÖZGER", "ÇÖZGER") })
            {
                var h = new Hap(ad) { Tag = "sure:" + kod };
                h.Click += (s, e) => { sureTur = ((string)((Hap)s).Tag).Substring(5); Listele(); };
                sureHaplar.Add(h); haplar.Insert(haplar.IndexOf(hapYazdir), h); gizli.Add(h); // ikinci satırda, "Aylık liste" ile
            }
            foreach (var (kod, ad) in new[] { ("", "Tümü"), ("RAM", "RAM eksik"), ("ÇÖZGER", "ÇÖZGER eksik"), ("ikisi", "İkisi de eksik"), ("eski", "Süresi dolmuş"), ("benzer", "Benzer rapor var") })
            {
                var h = new Hap(ad) { Tag = "eksik:" + kod };
                h.Click += (s, e) => { eksikTur = ((string)((Hap)s).Tag).Substring(6); Listele(); };
                eksikHaplar.Add(h); haplar.Add(h); gizli.Add(h);
            }
            hapListe = new Hap("Öğrenci listesi") { Tag = "liste", Ikon = Ik.Kopyala };
            hapListe.Click += (s, e) => ListeYapistir();
            haplar.Add(hapListe); gizli.Add(hapListe);
            geriAl = new Hap("Geri al") { Visible = false };
            geriAl.Click += (s, e) => YokSayGeriAl();
            geriAlZaman.Tick += (s, e) => { geriAlZaman.Stop(); geriAl.Visible = false; Diz(); };            // Öğrenci geçmişi: haplar yerine "← Tüm raporlar · Ad · TC · kaç rapor"
            ogrBar = new Panel { BackColor = Renk.Zemin, Height = Tema.S(Olcu.Buton) };
            var geriBtn = new Buton("Tüm raporlar", Ik.Sol, ButonTuru.Ikincil) { Location = new Point(0, 0) };
            geriBtn.Click += (s, e) => OgrenciKapat();
            ogrAd = Yazi.Etiket("", Tema.Pt.Govde, true, Renk.Yazi, false); ogrAd.AutoEllipsis = true;
            ogrAlt = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); ogrAlt.AutoEllipsis = true;
            ogrBar.Controls.AddRange(new Control[] { geriBtn, ogrAd, ogrAlt });
            ogrBar.Resize += (s, e) =>
            {
                ogrAd.SetBounds(geriBtn.Right + Tema.S(16), 0, Tema.S(260), ogrBar.Height);
                ogrAd.Width = Math.Min(Tema.S(300), TextRenderer.MeasureText(ogrAd.Text, ogrAd.Font).Width + Tema.S(6));
                ogrAlt.SetBounds(ogrAd.Right + Tema.S(8), 0, Math.Max(0, ogrBar.Width - ogrAd.Right - Tema.S(8)), ogrBar.Height);
                ogrAd.TextAlign = ogrAlt.TextAlign = ContentAlignment.MiddleLeft;
            };
            ozet = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi3, false); ozet.TextAlign = ContentAlignment.MiddleRight; ozet.AutoEllipsis = true;
            tbas = new TabloBaslik();
            tbas.Tikla += BaslikTikla;
            tablo = new RaporTablosu();
            tablo.DoubleClick += (s, e) => { var k = tablo.Secili; if (k != null && !tablo.SonTikKopya) { if (filtre == "adres") VeliDuzenle(k); else Ac(k); } };
            tablo.Ogrenci += k => OgrenciAc(k);
            Action<RKayit, string> kopya = (k, alan) => { if (alan == "tc") Kopyala(k.Tc, "TC kopyalandı: " + k.Tc + " (" + k.Ad + ")"); else Kopyala(k.No, "Rapor no kopyalandı: " + k.No + " (" + k.Ad + ")"); };
            tablo.Kopya += kopya;
            tablo.SelectedIndexChanged += (s, e) => DenetciGoster();
            denetci = new RaporDenetci();
            // Gizli önizleme formunda AutoScrollPosition için panel önceden oluşturulmalı.
            if (OnizlemeDurum != null) denetci.Kutu.CreateControl();
            denetci.Kopya += kopya;
            denetci.VeliIste += VeliAl; denetci.VeliDuzenle += VeliDuzenle;
            denetci.VeliKopya += (alan, deger) => Kopyala(deger, alan + " kopyalandı");
            denetci.Ac += k => Ac(k); denetci.Yazdir += k => Yazdir(k); denetci.Kontrol += k => KontrolEt(k); denetci.Eslestir += k => Eslestir(k);
            denetci.Sec += k =>
            {
                for (int i = 0; i < tablo.Items.Count; i++) if (((RKayit)tablo.Items[i]).Id == k.Id) { tablo.SelectedIndex = i; return; }
                OgrenciAc(k); // listede görünmüyorsa (ör. eski rapor) öğrencinin bütün raporları açılır
                for (int i = 0; i < tablo.Items.Count; i++) if (((RKayit)tablo.Items[i]).Id == k.Id) { tablo.SelectedIndex = i; return; }
            };
            tablo.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && tablo.Secili != null) Ac(tablo.Secili); if (e.KeyCode == Keys.Escape && ogrenciTc != "") OgrenciKapat(); };
            tablo.MouseUp += (s, e) => { if (e.Button == MouseButtons.Right && tablo.Secili != null) Menu(tablo.Secili); };
            bilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); bilgi.AutoEllipsis = true;
            bilgiZaman.Tick += (s, e) => { bilgiZaman.Stop(); bilgi.ForeColor = Renk.Yazi2; bilgi.Text = AltBilgi(); };

            ust.Controls.Add(ara);
            Controls.Add(ust); Controls.Add(denetci.Kutu); foreach (var h in haplar) Controls.Add(h); Controls.Add(ogrBar); Controls.Add(ozet); Controls.Add(tbas);
            Controls.Add(InceKaydirma.Sar(tablo)); Controls.Add(bilgi); Controls.Add(geriAl);
            RaporIstemci.GeciciTemizle();
            Resize += (s, e) => Diz();
            zaman.Tick += (s, e) => { if (!Gorunurluk.Gizli(this)) Al(); }; // pencere simge durumundayken sorulmaz
            HandleCreated += (s, e) => { Diz(); Al(); zaman.Start(); };
        }

        protected override void Dispose(bool disposing) { if (disposing) { ipucu.Dispose(); zaman.Dispose(); bilgiZaman.Dispose(); geriAlZaman.Dispose(); RaporIstemci.GeciciTemizle(); } base.Dispose(disposing); }

        /// <summary>B06 yerleşimi: üstte durum satırı (+ arama, klasör, ayar), altında solda sekmeler + tablo, sağda ayrıntı paneli.</summary>
        void Diz()
        {
            int w = Width, y = 0;
            int pay = panelde ? 0 : Tema.S(24), sagPay = panelde ? 0 : SagBosluk;
            int ustH = Tema.S(panelde ? 44 : Olcu.AracCubugu);
            ust.SetBounds(0, 0, w, ustH);
            ust.Pay = pay; ust.Cizgi = !panelde;
            int bx = w - (sagPay > 0 ? sagPay : pay), by = (ustH - Tema.S(Olcu.Buton)) / 2 - (panelde ? Tema.S(6) : 0);
            if (panelde) { if (ayarBtn.Text == "") ayarBtn.Size = Tema.S(Olcu.Buton, Olcu.Buton); bx -= ayarBtn.Width; ayarBtn.Location = new Point(bx, by); bx -= Tema.S(4); }
            if (klasorVar) { bx -= klasorBtn.Width; klasorBtn.Location = new Point(bx, by); bx -= Tema.S(8); } else klasorBtn.Location = new Point(-Tema.S(400), 0);
            int araW = Math.Max(Tema.S(160), Math.Min(Tema.S(panelde ? 196 : 260), (bx - pay) / 3));
            bx -= araW; ara.SetBounds(bx, by, araW, Tema.S(Olcu.Buton)); bx -= Tema.S(16);
            ust.Sinir = bx;
            cubuk.SetBounds(pay, ustH - Tema.S(panelde ? 8 : 4), Math.Max(0, w - pay * 2), Tema.S(3));
            ust.Invalidate();
            y = ustH;

            // Sağda ayrıntı paneli (dar pencerede gizlenir)
            bool dg = w >= Tema.S(820);
            int dw = dg ? Tema.S(Olcu.Denetci + 20) : 0;
            if (dg) denetci.Kutu.SetBounds(w - dw, y, dw, Height - y); else denetci.Kutu.SetBounds(-Tema.S(4000), y, Tema.S(300), Tema.S(100));
            int lx = pay, lw = w - dw - pay - (dg ? Tema.S(20) : pay);
            y += Tema.S(panelde ? 4 : 14);

            int x = lx;
            bool ogr = ogrenciTc != "";
            // Sığmayan sekmeler alt satıra iner (sağdaki ayrıntı panelinin altında kalmasın)
            foreach (var h in haplar)
            {
                if (ogr || gizli.Contains(h)) { h.Location = new Point(-Tema.S(2000), y); continue; }
                if ((sureHaplar.Count > 0 && h == sureHaplar[0]) || h == eksikHaplar[0]) { x = lx; y += Tema.S(36); }
                if (x > lx && x + h.Width > lx + lw) { x = lx; y += Tema.S(36); }
                h.Location = new Point(x, y); x += h.Width + Tema.S(4);
            }
            if (ogr) ogrBar.SetBounds(lx, y, lw, Tema.S(Olcu.Buton)); else ogrBar.SetBounds(-Tema.S(3000), y, lw, Tema.S(Olcu.Buton));
            y += Tema.S(42);
            tbas.SetBounds(lx, y, lw, Tema.S(30)); y += Tema.S(32);
            var kutu = tablo.Parent;
            int altH = Tema.S(40);
            // Alt bilgi çizgisi bir sonraki satırın yazısını kesmesin.
            int satir = tablo.ItemHeight;
            int listeH = Math.Max(satir, (Height - y - altH) / satir * satir);
            kutu.SetBounds(lx, y, lw, listeH);
            int ay = Height - altH;
            altCizgi = new Rectangle(lx, ay, lw, 1);
            int ozW = ozet.Text == "" ? 0 : Math.Min(lw / 2, TextRenderer.MeasureText(ozet.Text, ozet.Font).Width + Tema.S(8));
            ozet.SetBounds(lx + lw - ozW, ay + 1, ozW, altH - 1);
            bilgi.SetBounds(lx, ay + 1, lw - ozW - Tema.S(8) - (geriAl.Visible ? geriAl.Width + Tema.S(8) : 0), altH - 1);
            bilgi.TextAlign = ContentAlignment.MiddleLeft;
            geriAl.Location = new Point(bilgi.Right + Tema.S(8), ay + (altH - geriAl.Height) / 2);
            Invalidate();
        }

        Rectangle altCizgi;
        /// <summary>Pencerede üst satırdan tutup taşıma.</summary>
        public void UstTasi(Action tasi) => ust.MouseDown += (s, e) => { if (e.Button == MouseButtons.Left) tasi(); };
        /// <summary>Pencerede sağ üstte pencere düğmelerine bırakılan yer.</summary>
        public int SagBosluk = 0;

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            if (altCizgi.Width > 0) Tema.Ayrac(e.Graphics, altCizgi.X, altCizgi.Right, altCizgi.Y);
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
            denetci.Goster(k, gecmis, d != null && d.Yonetir);
            if (filtre == "adres" && k != null) denetci.VeliAc();
            if (OnizlemeDurum == null) FotoYukle();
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
            if (OnizlemeDurum != null) { kanal = kanalBul() ?? new OnizlemeKanali(); d = OnizlemeDurum; UstCiz(); sonImza = d.Imza; Listele(); return; }
            if (aliniyor) return; aliniyor = true;
            kanal = kanalBul();
            var k = kanal;
            Task.Run(() =>
            {
                RDurum yeni = null; string hata = "";
                try { if (k != null) yeni = RaporIstemci.Durum(k); }
                catch (Exception ex) { hata = ex.Message; }
                Ui(() =>
                {
                    aliniyor = false;
                    if (d?.Yonetir == true && yeni?.Yonetir != true)
                    {
                        veliOnbellek.Clear(); veliEksik.Clear(); veliEksikVar = false;
                        veliEksikSorgu++; veliEksikSoruluyor = false; duzenlenecek = null;
                    }
                    d = yeni; sonHata = hata;
                    UstCiz();
                    zaman.Interval = d != null && d.Asama != "" ? 2000 : 15000;
                    var imza = d == null ? "yok" + hata : d.Yetki + "#" + d.Imza;
                    if (imza != sonImza) { sonImza = imza; Listele(); }
                    if (filtre == "adres") VeliEksikAl();
                });
            });
        }

        public void Yenile() { sonImza = ""; Al(); }

        void UstCiz()
        {
            cubuk.Visible = false; ust.Ton = Renk.Yazi;
            // Arşiv klasörü yalnız rapor bilgisayarının kendisinde açılır (ağ paylaşımı yok)
            klasorVar = panelde && d != null && kanal is PanelKanali pk0 && pk0.Host.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
            if (kanal == null)
            {
                var (b, a, kur) = KanalYokMetni?.Invoke() ?? ("Rapor bilgisayarına ulaşılamadı", "", false);
                ust.Durum = b; ust.Alt = a;
                if (kur) { ayarBtn.Text = KurYazisi(); ayarBtn.Ikon = ayarBtn.Text == "Kur" ? Ik.Ekle : Ik.Yenile; ayarBtn.Tur = ButonTuru.Birincil; ayarBtn.BoyutAyarla(); }
                Diz(); return;
            }
            ayarBtn.Text = ""; ayarBtn.Ikon = Ik.Ayar; ayarBtn.Tur = ButonTuru.Sade; ayarBtn.Size = Tema.S(36, 36);
            if (d == null) { ust.Durum = "Rapor bilgisayarına ulaşılamadı"; ust.Alt = sonHata; Diz(); return; }
            int arsiv = d.Kayitlar.Count(k => k.Durum == "guncel" || k.Durum == "eski");
            if (d.Asama != "")
            {
                ust.Durum = d.Asama + (d.Toplam > 0 ? "  " + d.Ilerleme + " / " + d.Toplam : d.Ilerleme > 0 ? "  (" + d.Ilerleme + " mesaj)" : "") + "…";
                ust.Ton = Renk.MaviKoyu;
                ust.Alt = (d.Grup != "" ? d.Grup + " · " : "") + arsiv + " rapor arşivde" + (d.Atlanan > 0 ? " · rapor olmayan " + d.Atlanan + " dosya atlandı" : "");
                cubuk.Oran = d.Toplam > 0 ? (float)d.Ilerleme / d.Toplam : -1; cubuk.Visible = true; cubuk.Invalidate();
            }
            else if (d.Hata != "") { ust.Durum = "Bağlantı sorunu"; ust.Ton = Renk.HataKoyu; ust.Alt = d.Hata; }
            else if (!d.Acik) { ust.Durum = "Rapor arşivi kapalı"; ust.Alt = panelde ? "Ayarlardan Telegram'a giriş yapıp grup seçin." : "Yönetim panelinden açılabilir."; }
            else if (d.Bagli)
            {
                ust.Durum = "Telegram'a bağlı · " + d.Grup; ust.Ton = Renk.YesilKoyu;
                ust.Alt = (d.SonKontrol != "" ? "Son kontrol " + RaporIstemci.KisaZaman(d.SonKontrol) + " · " : "") + arsiv + " rapor arşivde" +
                           (panelde ? " · " + (d.YedekAd == "" ? "yedek bilgisayarı seçilmedi" : d.YedekHata != "" ? "yedek sorunu: " + d.YedekHata : "yedek " + d.YedekAd + (d.SonYedek != "" ? " (" + RaporIstemci.KisaZaman(d.SonYedek) + ")" : "")) : "");
            }
            else { ust.Durum = "Telegram'a bağlanıyor…"; ust.Alt = d.Grup; }
            Diz();
        }

        // ------------------------------------------------------------------ Liste
        void Listele()
        {
            var secili = tablo.Secili?.Id;
            tablo.BeginUpdate();
            tablo.Items.Clear();
            if (d == null)
            {
                tablo.BosBaslik = kanal == null && panelde ? "ÇÖZGER ve RAM raporları tek yerde" : "Raporlar alınamadı";
                tablo.BosAlt = kanal == null && panelde ? "Gruba atılan raporlar türüne göre ayrılır, aranır, süresi dolmadan hatırlatılır." : sonHata;
                tablo.EndUpdate(); ozet.Text = ""; bilgi.Text = ""; tablo.Invalidate(); return;
            }
            int kontrolSay = d.Kayitlar.Count(Kontrolde);
            var yoklar = RaporuOlmayanlar();
            int atlSay = d.Atlananlar.Count(x => !x.YokSay);
            bool degisti = false;
            void Goster(Hap h, bool goster, string sayi)
            {
                if (goster == !gizli.Contains(h) && (!goster || h.Sayi == sayi)) return;
                if (goster) { gizli.Remove(h); h.Sayi = sayi; h.Boyutla(); } else gizli.Add(h);
                if (!goster && (string)h.Tag == filtre) { filtre = "tumu"; foreach (var x in haplar) x.Secili = (string)x.Tag == "tumu"; }
                degisti = true;
            }
            kontrolGorunur = d.Yonetir && kontrolSay > 0;
            Goster(hapKontrol, kontrolGorunur, kontrolSay.ToString());
            Goster(hapYok, d.Yonetir, d.Ogrenciler.Count > 0 ? yoklar.Count.ToString() : "");
            Goster(hapAdres, d.Yonetir, veliEksikVar ? veliEksik.Count.ToString() : "");
            tablo.AdresGorunumu = filtre == "adres";
            foreach (var k in d.Kayitlar) k.VeliNeden = veliEksik.TryGetValue(k.Id, out var vn) ? vn : "";
            foreach (var h in eksikHaplar)
            {
                var tur = ((string)h.Tag).Substring(6);
                Goster(h, filtre == "yok" && d.Ogrenciler.Count > 0, yoklar.Count(k => EksikUyar(k, tur)).ToString());
                bool sec = tur == eksikTur;
                if (h.Secili != sec) { h.Secili = sec; h.Invalidate(); }
            }
            Goster(hapListe, filtre == "yok" && d.Yonetir, "");
            Goster(hapAktar, d.Yonetir, "");
            Goster(hapAtlanan, d.Yonetir && atlSay > 0, atlSay.ToString());
            Goster(hapYazdir, filtre == "sure", "");
            foreach (var h in sureHaplar)
            {
                var tur = ((string)h.Tag).Substring(5);
                var c = d.Kayitlar.Count(k => k.Durum == "guncel" && (k.GunKaldi <= 90 || k.SureBilinmiyor) && (tur == "" || k.Tur == tur));
                Goster(h, filtre == "sure", c.ToString());
                bool sec = tur == sureTur;
                if (h.Secili != sec) { h.Secili = sec; h.Invalidate(); }
            }
            // Sekmelerdeki sayılar
            var gun = d.Kayitlar.Where(k => k.Durum == "guncel").ToList();
            foreach (var h in haplar)
            {
                string n = null;
                switch ((string)h.Tag)
                {
                    case "tumu": n = d.Kayitlar.Count(k => k.Durum == "guncel" || (k.Durum == "kontrol" && d.Yonetir)).ToString(); break;
                    case "cozger": n = gun.Count(k => k.Tur == "ÇÖZGER").ToString(); break;
                    case "ram": n = gun.Count(k => k.Tur == "RAM").ToString(); break;
                    case "sure": { int c = gun.Count(k => k.GunKaldi <= 90 || k.SureBilinmiyor); n = c > 0 ? c.ToString() : ""; break; }
                }
                if (n != null && h.Sayi != n) { h.Sayi = n; h.Boyutla(); h.Invalidate(); degisti = true; }
            }
            if (degisti) Diz();

            var q = RaporIstemci.Katla(ara.Text.Trim());
            IEnumerable<RKayit> l = d.Kayitlar;
            if (ogrenciTc != "")
            {
                // Öğrenci geçmişi: o öğrencinin bütün raporları, en yeni rapor tarihi üstte (arama ve haplar devre dışı)
                var ol = d.Kayitlar.Where(k => k.Durum != "kontrol" && OgrenciAnahtari(k) == ogrenciTc).OrderByDescending(k => k.Tarih).ThenByDescending(k => k.Eklendi).ToList();
                foreach (var k in ol) tablo.Items.Add(k);
                tablo.BosBaslik = "Rapor yok"; tablo.BosAlt = "";
                if (secili != null) for (int i = 0; i < tablo.Items.Count; i++) if (((RKayit)tablo.Items[i]).Id == secili) { tablo.SelectedIndex = i; break; }
                tablo.EndUpdate(); tablo.Invalidate();
                var ilk = ol.FirstOrDefault();
                ogrAd.Text = ilk?.Ad ?? "";
                ogrAlt.Text = (ilk != null && ilk.Tc != "" && !ilk.Tc.StartsWith("AD:") ? "TC " + ilk.Tc + " · " : "") + string.Join(", ", new[] { "RAM", "ÇÖZGER" }.Select(t => (t, n: ol.Count(k => k.Tur == t))).Where(x => x.n > 0).Select(x => x.n + " " + x.t)) + " raporu";
                ogrBar.Width++; ogrBar.Width--; // yerleşimi yenile
                if (!bilgiZaman.Enabled) bilgi.Text = ol.Count + " rapor · en yenisi üstte · Çift tık: aç · Sağ tık: yazdır, kaydet";
                return;
            }
            // Arama her şeyde (eskiler dahil); aramasız görünümde eskiler yalnız "Eskiler"de
            if (filtre == "yok") l = yoklar.Where(k => EksikUyar(k, eksikTur));
            if (q != "") l = l.Where(k => RaporIstemci.Katla(k.Ad).Contains(q) || (k.Tc != "" && k.Tc.StartsWith(q)) || (k.No != "" && RaporIstemci.Katla(k.No).Contains(q)));
            switch (filtre)
            {
                case "yok": l = l.OrderBy(k => k.Ad, StringComparer.Create(Tr, true)); break;
                // Raporu olup adresi bilinmeyen öğrenciler (okunamadı / raporda yok): elle girilecekler
                case "adres": l = l.Where(k => veliEksik.ContainsKey(k.Id)).OrderBy(k => k.Ad, StringComparer.Create(Tr, true)); break;
                case "cozger": l = l.Where(k => k.Tur == "ÇÖZGER" && (q != "" || k.Durum != "eski")); break;
                case "ram": l = l.Where(k => k.Tur == "RAM" && (q != "" || k.Durum != "eski")); break;
                // Yenileme: dolmuş, 30 gün, 90 gün içinde dolacak ve süresi bilinmeyen güncel raporlar
                case "sure": l = l.Where(k => k.Durum == "guncel" && (k.GunKaldi <= 90 || k.SureBilinmiyor) && (sureTur == "" || k.Tur == sureTur)).OrderBy(k => k.SureBilinmiyor ? 1 : 0).ThenBy(k => k.GunKaldi); break;
                case "eski": l = l.Where(k => k.Durum == "eski"); break;
                case "kontrol": l = l.Where(Kontrolde); break;
                default: l = l.Where(k => q != "" || k.Durum != "eski"); break;
            }
            if (tbas.SiraSutun >= 0) l = Sirala(l, tbas.SiraSutun, tbas.SiraTers);
            else if (filtre != "sure" && filtre != "yok" && filtre != "adres") l = l.OrderBy(k => k.Durum == "kontrol" && d.Yonetir ? 0 : 1).ThenByDescending(k => k.Eklendi);
            var liste = l.ToList();
            foreach (var k in liste) tablo.Items.Add(k);
            tablo.BosBaslik = q != "" ? "Bulunamadı" : filtre == "sure" ? "Yenilenecek rapor yok" : filtre == "adres" ? (veliEksikVar ? "Kontrol edilecek öğrenci yok" : "Yükleniyor…") : filtre == "yok" ? (d.Ogrenciler.Count == 0 ? "Öğrenci listesi yok" : "Eksik rapor yok") : d.GecmisBitti ? "Henüz rapor yok" : "Eski raporlar hazırlanıyor";
            tablo.BosAlt = q != "" ? "Bu ada, TC'ye ya da rapor numarasına ait rapor yok." : filtre == "sure" ? "90 gün içinde süresi dolacak ya da süresi bilinmeyen rapor olunca burada görünür." : filtre == "adres" ? "Güncel RAM raporlarında kontrol bekleyen adres veya telefon burada görünür." : filtre == "yok" ? (d.Ogrenciler.Count == 0 ? "e-Okul / MEBBİS öğrenci listesini \"Öğrenci listesi\" ile yapıştırın; RAM ya da ÇÖZGER raporu eksik olanlar burada listelenir." : "Listedeki her öğrencinin geçerli RAM ve ÇÖZGER raporu var.") : d.GecmisBitti ? "Gruba atılan ÇÖZGER ve RAM raporları burada görünür." : "Gruptaki eski mesajlar taranıyor; bulunan raporlar birazdan burada.";
            if (secili != null) for (int i = 0; i < tablo.Items.Count; i++) if (((RKayit)tablo.Items[i]).Id == secili) { tablo.SelectedIndex = i; break; }
            tablo.EndUpdate(); tablo.Invalidate();

            var guncel = d.Kayitlar.Where(k => k.Durum == "guncel").ToList();
            int ogrenci = guncel.Select(k => k.Tc != "" ? k.Tc : RaporIstemci.Katla(k.Ad)).Distinct().Count();
            ozet.Text = filtre == "sure"
                ? "Dolmuş " + guncel.Count(k => k.GunKaldi < 0) + " · 30 gün " + guncel.Count(k => k.GunKaldi >= 0 && k.GunKaldi <= 30) + " · 90 gün " + guncel.Count(k => k.GunKaldi > 30 && k.GunKaldi <= 90) + " · süre bilinmiyor " + guncel.Count(k => k.SureBilinmiyor)
                : filtre == "yok" ? (d.Ogrenciler.Count == 0 ? "" : EksikOzeti(yoklar))
                : ogrenci + " öğrenci · " + guncel.Count(k => k.Tur == "ÇÖZGER") + " ÇÖZGER · " + guncel.Count(k => k.Tur == "RAM") + " RAM";
            if (!bilgiZaman.Enabled) bilgi.Text = filtre == "yok" ? liste.Count + " öğrenci · Sağ tık: TC / rapor no kopyala" : AltBilgi(liste.Count);
            Diz(); DenetciGoster();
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
            string Metin(RKayit k) => sutun == 0 ? k.Ad : sutun == 1 ? (k.ListeSatiri ? RaporGorunumu.EksikHap(k) : k.TurTam) : sutun == 3 ? (k.Tur == "RAM" || k.ListeSatiri ? k.No : "") : "";
            long Gun(RKayit k) => k.Surekli ? long.MaxValue - 1 : k.SonGun is DateTime b ? b.Ticks : long.MaxValue;
            bool Bos(RKayit k) => sutun == 2 ? Gun(k) == long.MaxValue : Metin(k) == "";
            var dolu = l.Where(k => !Bos(k)); var bos = l.Where(Bos);
            IOrderedEnumerable<RKayit> o;
            if (sutun == 2) o = ters ? dolu.OrderByDescending(Gun) : dolu.OrderBy(Gun);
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
            return n + " öğrenci · RAM " + (n - ramYok) + " var, " + ramYok + " eksik · ÇÖZGER " + (n - cozYok) + " var, " + cozYok + " eksik" +
                   (disarida > 0 ? " · listede olmayan " + disarida + " rapor" : "");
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
                using (var sec = new FolderBrowserDialog { Description = "PDF klasörünü seçin. Alt klasörler de taranır.", ShowNewFolderButton = false })
                {
                    if (sec.ShowDialog(FindForm()) != DialogResult.OK) return;
                    yol = sec.SelectedPath;
                }
            }

            const string baslik = "Eski raporları içe aktar";
            string ozetMetni = "";
            using (var f = new ModernForm(baslik, 616, 206))
            using (var iptal = new CancellationTokenSource())
            {
                var durum = Yazi.Etiket("PDF dosyaları aranıyor…", Tema.Pt.Govde, false, Renk.Yazi2, false);
                durum.SetBounds(0, 0, f.Icerik.Width, Tema.S(76));
                var dur = new Buton("Durdur", Ik.Sil, ButonTuru.Ikincil);
                dur.Location = new Point(f.Icerik.Width - dur.Width, f.Icerik.Height - dur.Height);
                f.Icerik.Controls.Add(durum); f.Icerik.Controls.Add(dur);
                bool bitti = false;
                void Durdur() { iptal.Cancel(); dur.Enabled = false; durum.Text = "Durduruluyor… Devam eden işlem tamamlanacak."; }
                dur.Click += (s, e) => Durdur();
                f.FormClosing += (s, e) => { if (!bitti) { e.Cancel = true; Durdur(); } };
                f.Shown += async (s, e) =>
                {
                    try
                    {
                        ozetMetni = await Task.Run(() => PdfleriAktar(kn, yol, zip, iptal.Token, metin =>
                            f.BeginInvoke(new Action(() => { if (!iptal.IsCancellationRequested) durum.Text = metin; }))));
                    }
                    catch (Exception ex) { ozetMetni = "Aktarım tamamlanamadı. " + ex.Message; }
                    bitti = true;
                    f.Close();
                };
                f.ShowDialog(FindForm());
            }
            Yenile();
            MesajKutusu.Bilgi(FindForm(), baslik, ozetMetni);
        }

        static string PdfleriAktar(IRaporKanal kn, string yol, bool zip, CancellationToken iptal, Action<string> bildir)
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
                string Sayilar(int sira) => sira + " / " + dosyalar.Count + " · eklendi " + eklenen + " · zaten vardı " + vardi +
                    " · kontrole düştü " + kontrol + " · okunamadı " + hata + " · rapor değil " + atlanan + " · 20 MB üstü " + buyuk;

                foreach (var dosya in dosyalar)
                {
                    if (iptal.IsCancellationRequested) break;
                    bildir("İçe aktarılıyor " + Sayilar(islenen + 1));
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
                    "\r\n" + Sayilar(islenen) + ilkHata;
            }
        }

        /// <summary>Eksik rapor satırının tür hapı ve açıklaması.</summary>
        internal static string EksikHap(RKayit k) => k.Eksik == "ikisi" ? "İkisi de yok" : k.Eksik + " yok";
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
            ogrenciTc = OgrenciAnahtari(k); tablo.AdTiklanir = false;
            ogrAd.Text = k.Ad;
            Diz(); Listele();
            tablo.Focus();
        }

        void OgrenciKapat() { ogrenciTc = ""; tablo.AdTiklanir = true; Diz(); Listele(); ara.Focus(); }

        string AltBilgi(int gosterilen = -1)
        {
            if (d == null) return "";
            if (gosterilen < 0) gosterilen = tablo.Items.Count;
            if (filtre == "adres" && ogrenciTc == "") return gosterilen + " öğrenci · Adres ve telefon tamamlanınca öğrenci listeden çıkar";
            var guncel = d.Kayitlar.Where(k => k.Durum == "guncel").ToList();
            int gecen = guncel.Count(k => k.GunKaldi < 0), yak = guncel.Count(k => k.GunKaldi >= 0 && k.GunKaldi <= 30);
            return gosterilen + " rapor" + (gecen > 0 ? " · " + gecen + " raporun süresi doldu" : "") + (yak > 0 ? " · " + yak + " tanesi 30 gün içinde doluyor" : "") + " · Çift tık: aç";
        }

        void Bilgi(string s, bool hata = false)
        {
            bilgi.ForeColor = hata ? Renk.HataKoyu : Renk.YesilKoyu; bilgi.Text = s;
            bilgiZaman.Stop(); bilgiZaman.Start();
        }

        void Menu(RKayit k)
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
                m.ImlecteGoster(FindForm()); return;
            }
            if (k.Durum == "kontrol") { if (yonetir) m.Ekle("Kontrol et…", Ik.Duzenle, () => KontrolEt(k)); m.Ekle("Dosyayı aç", Ik.Goz, () => Ac(k, true)); }
            else
            {
                m.Ekle("Aç", Ik.Goz, () => Ac(k)).Ekle("Yazdır", Ik.Yazdir, () => Yazdir(k)).Ekle("Masaüstüne kaydet", Ik.Indir, () => Kaydet(k));
                if (ogrenciTc == "") m.Ekle("Öğrencinin bütün raporları", Ik.Belge, () => OgrenciAc(k));
                bool tcVar = k.Tc != "" && !k.Tc.StartsWith("AD:"), noVar = k.Tur == "RAM" && k.No != "";
                if (tcVar || noVar) m.Ayrac();
                if (tcVar) m.Ekle("TC kimlik no kopyala", Ik.Kopyala, () => Kopyala(k.Tc, "TC kopyalandı: " + k.Tc));
                if (noVar) m.Ekle("Rapor no kopyala", Ik.Kopyala, () => Kopyala(k.No, "Rapor no kopyalandı: " + k.No));
                if (yonetir && k.Isaret != "" && k.Durum == "guncel") m.Ayrac().Ekle("İncelendi (" + k.Isaret + ")", Ik.Tik, () => Incelendi(k));
                if (yonetir) m.Ayrac().Ekle("Düzelt…", Ik.Duzenle, () => KontrolEt(k)).Ekle("Arşivden kaldır", Ik.Sil, () => Kaldir(k), true);
            }
            m.ImlecteGoster(FindForm());
        }

        void Kopyala(string s, string mesaj) { try { Clipboard.SetText(s); Bilgi(mesaj); } catch (Exception ex) { Bilgi("Kopyalanamadı: " + ex.Message, true); } }

        void Ac(RKayit k, bool dosya = false)
        {
            if (k.ListeSatiri) { Bilgi(k.Ad + ": " + EksikMetin(k)); return; }
            if (k.Durum == "kontrol" && !dosya) { if (d != null && d.Yonetir) KontrolEt(k); else Ac(k, true); return; }
            var kn = kanal; if (kn == null) return;
            Bilgi("Açılıyor: " + k.Ad + "…");
            Task.Run(() =>
            {
                try { RaporIstemci.Ac(kn, k, k.Durum == "kontrol" ? "kontrol" : "ac"); Ui(() => Bilgi("Açıldı: " + k.Ad + " · " + k.Tur)); }
                catch (Exception ex) { Ui(() => Bilgi("Açılamadı: " + ex.Message, true)); }
            });
        }

        void Yazdir(RKayit k)
        {
            var kn = kanal; if (kn == null) return;
            string yazici; try { yazici = Ajan.Yazdirici.YaziciBul(); } catch { yazici = "varsayılan yazıcı"; }
            if (MK.Sor(TopLevelControl ?? FindForm(), "Yazdırılsın mı?", k.Ad + " · " + k.TurTam + " raporu " + yazici + " yazıcısına gönderilir (sayfaya sığdırılarak).", "Yazdır") != true) return;
            Bilgi("Yazıcıya gönderiliyor: " + k.Ad + "…");
            Task.Run(() =>
            {
                string h;
                try { h = RaporIstemci.Yazdir(kn, k); } catch (Exception ex) { h = ex.Message; }
                Ui(() => Bilgi(h == null ? "Yazıcıya gönderildi: " + k.Ad + " · " + k.Tur : "Yazdırılamadı: " + h, h != null));
            });
        }

        void Kaydet(RKayit k)
        {
            var kn = kanal; if (kn == null) return;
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
            using (var f = new RaporKontrolForm(kanal, k, adlar))
                if (f.ShowDialog(TopLevelControl ?? FindForm()) == DialogResult.OK)
                {
                    kaydet?.Invoke(f.Sonuc, 1); Bilgi(f.Sonuc.Replace("Raporlar: ", ""));
                    // "Rapor değil" denildiyse kısa süre "Geri al" (dosya atlananlarda durur, kontrole geri alınır)
                    if (f.YokSayildi) { geriAlId = k.Id; geriAl.Visible = true; Diz(); geriAlZaman.Stop(); geriAlZaman.Start(); }
                    Yenile();
                }
        }

        void Kaldir(RKayit k)
        {
            if (MK.Sor(TopLevelControl ?? FindForm(), "Arşivden kaldırılsın mı?", k.Ad + " · " + k.TurTam + " arşivden çıkarılır. (Dosya Sem'in silinenler klasöründe saklanır.)", "Kaldır", true) != true) return;
            var kn = kanal;
            Task.Run(() =>
            {
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_KALDIR") { ["id"] = k.Id, ["kullanici"] = Environment.UserName }, 15000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    kaydet?.Invoke("Raporlar: " + k.Ad + " · " + k.Tur + " arşivden kaldırıldı", 0);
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
                    Ui(() => { Bilgi("Eşleştirildi: " + o.Ad + " · " + b.Tur); kaydet?.Invoke("Raporlar: " + b.Ad + " raporu listedeki " + o.Ad + " ile eşleştirildi", 1); });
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
                    if (ids == null) { if (filtre == "adres") Bilgi("Adres eksik listesi yenilenemedi", true); return; }
                    veliEksik.Clear(); foreach (var i in ids) { var a = i.Split(new[] { '|' }, 2); veliEksik[a[0]] = a.Length > 1 ? a[1] : ""; } veliEksikVar = true;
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
            // Raporu görerek yazmak için rapor solda: adres kontrolünde (RAM raporu) her zaman, diğer yerde de rapor dosyası varsa
            using (var f = new VeliForm(kn, k, v.ad ?? "", v.tel ?? "", v.adres ?? "", sonraki?.Ad ?? ""))
            {
                if (f.ShowDialog(TopLevelControl ?? FindForm()) != DialogResult.OK) return;
                Bilgi("Veli bilgisi kaydediliyor…");
                string tc = k.Tc.StartsWith("AD:") ? "" : k.Tc, ad = k.Ad, vad = f.VeliAd, tel = f.Tel, adres = f.Adres; bool git = f.Sonraki;
                Task.Run(() =>
                {
                    try
                    {
                        var c = kn.Gonder(new Mesaj("RAPOR_VELI_YAZ") { ["tc"] = tc, ["ad"] = ad, ["veli"] = vad, ["tel"] = tel, ["adres"] = adres, ["kullanici"] = Environment.UserName }, 15000);
                        if (!c.Tamam) throw new Exception(c["aciklama"]);
                        Ui(() =>
                        {
                            if (d?.Yonetir != true) return;
                            veliOnbellek[a] = (Rapor.RaporOkuyucu.AdDuzelt(vad), tel, adres, true);
                            Bilgi("Veli bilgisi kaydedildi: " + ad);
                            denetci.VeliAyarla(a, veliOnbellek[a].ad, tel, adres, true, "");
                            VeliListesiniYenile(a, adres != "" && tel != "", git ? sonraki?.Id : null);
                        });
                    }
                    catch (Exception ex) { Ui(() => Bilgi("Kaydedilemedi: " + ex.Message, true)); }
                });
            }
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
            var kn = kanal; if (kn == null) return;
            Bilgi("Kaydediliyor…");
            Task.Run(() =>
            {
                try
                {
                    var c = kn.Gonder(new Mesaj("RAPOR_KARAR") { ["id"] = k.Id, ["islem"] = "tamam", ["ad"] = k.Ad, ["kullanici"] = Environment.UserName }, 15000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    Ui(() => Bilgi("İncelendi: " + k.Ad + " · " + k.Tur));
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
            var guncel = d.Kayitlar.Where(k => k.Durum == "guncel" && !k.Surekli).ToList();
            var ayBasi = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
            string H(string x) => System.Net.WebUtility.HtmlEncode(x ?? "");
            var sb = new StringBuilder();
            sb.Append("<!DOCTYPE html><html lang=\"tr\"><head><meta charset=\"utf-8\"><title>Rapor yenileme listesi</title><style>body{font-family:Segoe UI,Arial;font-size:12px;margin:24px}h1{font-size:18px}h2{font-size:14px;margin:18px 0 6px}" +
                      "table{border-collapse:collapse;width:100%}td,th{border:1px solid #bbb;padding:4px 6px;text-align:left}th{background:#eee}.k{color:#b00}</style></head><body>");
            sb.Append("<h1>Rapor yenileme listesi</h1><div>" + H(DateTime.Now.ToString("d MMMM yyyy HH:mm", Tr)) + "</div>");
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
                Bilgi("Yenileme listesi tarayıcıda açıldı; yazdırma penceresi birazdan gelir");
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
        readonly RaporGorunumu gor;
        internal RaporGorunumu Gorunum => gor;
        public RaporlarForm(List<Pc> pcler, YonetimAyar ayarlar, Action<string, int> kaydet) : base("Raporlar", 900, 640)
        {
            SabitBoyut = true;
            RaporGorunumu g2 = null;
            gor = g2 = new RaporGorunumu(() => { var h = RaporIstemci.Bul(pcler, ayarlar.RaporPc); return h != null ? new PanelKanali(h) : null; }, true, () =>
            {
                var h = RaporIstemci.Bul(pcler, ayarlar.RaporPc);
                using (var f = new RaporKurulumForm(pcler, ayarlar, h, g2.Durum, kaydet)) f.ShowDialog(Sahip);
                g2.Yenile();
            }, kaydet)
            {
                Dock = DockStyle.Fill,
                KanalYokMetni = () => ayarlar.RaporPc == ""
                    ? ("Rapor arşivi kurulmadı", "Telegram grubuna atılan raporları kendiliğinden klasörler.", true)
                    : RaporIstemci.YedekPc(pcler, ayarlar) is Pc y
                        ? ("Rapor bilgisayarı kapalı", (pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporPc, StringComparison.OrdinalIgnoreCase))?.Baslik ?? ayarlar.RaporPc) + " açılınca raporlar burada görünür. Arızalıysa arşiv " + y.Baslik + " bilgisayarındaki yedekten kurulabilir.", true)
                        : ("Rapor bilgisayarı kapalı", (pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporPc, StringComparison.OrdinalIgnoreCase))?.Baslik ?? ayarlar.RaporPc) + " açıldığında raporlar burada görünür. Bu arada gruba atılanlar kaybolmaz.", false),
                KurYazisi = () => ayarlar.RaporPc != "" ? "Yedekten kur" : "Kur",
            };
            Icerik.Controls.Add(gor);
        }
    }

    // ================================================================== "Sem Raporlar" penceresi (masaüstü kısayolu)
    /// <summary>İzin verilen bilgisayarlarda: arama, açma, kaydetme; "Yönet" izniyle onay, düzeltme, kaldırma. Yönetim paneline erişim yok.</summary>
    class RaporPenceresi : ModernForm
    {
        internal readonly RaporGorunumu Gorunum;
        public RaporPenceresi(EventWaitHandle goster, IRaporKanal kanal0 = null) : base(null, 1040, 660)
        {
            SabitBoyut = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen;
            Text = "Sem Raporlar";
            var kanal = kanal0 ?? new PencereKanali();
            var gor = Gorunum = new RaporGorunumu(() => kanal, false, null, null)
            {
                Dock = DockStyle.Fill,
                KanalYokMetni = () => ("Rapor bilgisayarına ulaşılamadı", "", false),
            };
            // Başlık şeridi yok: görünüm kendi üst satırını (başlık, arama) çizer; sağ üstte küçült / kapat
            // İçerik üst köşelerdeki yayı örtmesin. Profilin kaydırma yüksekliği aynı kalır.
            int pay = Tema.S(4);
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
            Shown += (s, e) => gor.Focus();
            if (goster != null)
                new Thread(() => { try { while (goster.WaitOne()) BeginInvoke((Action)(() => { if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal; Activate(); })); } catch { } }) { IsBackground = true }.Start();
        }
    }


    // ================================================================== Atlananlar (rapor değil / okunamadı / büyük)
    /// <summary>Atlanan dosyaları gözden geçirme: "Kontrole al" (rapormuş), "Yok say" (listeden gizle), "Geri al".</summary>
    class RaporAtlananForm : ModernForm
    {
        readonly IRaporKanal kanal; readonly Action<string, int> kaydet;
        RDurum d;
        readonly Panel kutu; readonly Label durum; readonly Anahtar yokSayilanlar;
        bool mesgul;
        // Sağda seçili dosyanın önizlemesi ve işlemleri (Osman 1.9.6: açmadan rapor mu anlaşılsın)
        internal readonly RaporOnizleme Onizleme = new RaporOnizleme();
        readonly Buton kontrolBtn, acBtn, yokBtn;
        RAtlanan secili;

        public RaporAtlananForm(IRaporKanal kanal, RDurum d, Action<string, int> kaydet) : base("Atlanan dosyalar", 1060, 640)
        {
            SabitBoyut = true;
            this.kanal = kanal; this.d = d; this.kaydet = kaydet;
            int pw = Tema.S(440), y = 0;
            int g = Icerik.Width - pw - Tema.S(24);
            int px = g + Tema.S(24);
            kontrolBtn = new Buton("Kontrole al", Ik.Tik, ButonTuru.Birincil);
            acBtn = new Buton("Dosyayı aç", Ik.Ac, ButonTuru.Ikincil);
            yokBtn = new Buton("Yok say", Ik.Kapat, ButonTuru.Ikincil);
            int bh = Tema.S(Olcu.Buton);
            Onizleme.SetBounds(px, 0, pw, Icerik.Height - bh - Tema.S(12));
            Onizleme.Ac += (s, e) => { if (secili != null && secili.Var) Ac(secili); };
            kontrolBtn.Location = new Point(px, Icerik.Height - bh);
            acBtn.Location = new Point(kontrolBtn.Right + Tema.S(8), kontrolBtn.Top);
            yokBtn.Location = new Point(px + pw - yokBtn.Width, kontrolBtn.Top);
            kontrolBtn.Click += (s, e) => { if (secili != null) Islem(secili, "kontrol", "Kontrole alınıyor…"); };
            acBtn.Click += (s, e) => { if (secili != null) Ac(secili); };
            yokBtn.Click += (s, e) => { if (secili == null) return; if (secili.YokSay) Islem(secili, "geri", "Geri alınıyor…"); else Islem(secili, "yoksay", "Kaydediliyor…"); };
            Icerik.Controls.AddRange(new Control[] { Onizleme, kontrolBtn, acBtn, yokBtn });
            var ac = Yazi.Etiket("Rapor olmadığı düşünülen, okunamayan ya da çok büyük olduğu için arşive konmayan dosyalar. Rapor olan varsa \"Kontrole al\" deyin; kontrol listesine gelir. Dosyalar 30 gün saklanır.", 9.25f, false, Renk.Yazi2, false);
            ac.SetBounds(0, y, g, Tema.S(54)); Icerik.Controls.Add(ac); y += Tema.S(58);
            yokSayilanlar = new Anahtar("Yok sayılanları da göster") { Location = new Point(0, y), Width = g };
            yokSayilanlar.Degisti += (s, e) => Ciz();
            Icerik.Controls.Add(yokSayilanlar); y += Tema.S(40);
            kutu = new Panel { AutoScroll = true, BackColor = Renk.Zemin, Size = new Size(g, Icerik.Height - y - Tema.S(40)) };
            var dis = InceKaydirma.Sar(kutu); dis.SetBounds(0, y, g, Icerik.Height - y - Tema.S(40));
            Icerik.Controls.Add(dis);
            durum = Yazi.Etiket("", 9f, false, Renk.Yazi2, false); durum.SetBounds(0, Icerik.Height - Tema.S(32), g, Tema.S(28)); durum.AutoEllipsis = true;
            Icerik.Controls.Add(durum);
            Ciz();
        }

        void Ciz()
        {
            kutu.SuspendLayout();
            foreach (Control c in kutu.Controls.Cast<Control>().ToList()) { kutu.Controls.Remove(c); c.Dispose(); }
            var l = d.Atlananlar.Where(x => yokSayilanlar.Acik || !x.YokSay).ToList();
            int yy = 0, w = kutu.Width - Tema.S(30);
            if (l.Count == 0)
            {
                var bos = Yazi.Etiket(yokSayilanlar.Acik ? "Atlanan dosya yok." : "Gözden geçirilecek atlanan dosya yok.", 9.5f, false, Renk.Yazi3, false);
                bos.SetBounds(0, 0, w, Tema.S(30)); kutu.Controls.Add(bos);
            }
            foreach (var a in l)
            {
                var ad = a.Dosya != "" ? a.Dosya : a.Foto ? "Fotoğraf" : "Dosya";
                var s = new RaporSatiri(ad + (a.YokSay ? "  · yok sayıldı" : ""), a.Neden + " · " + (a.Gonderen != "" ? a.Gonderen + " · " : "") + RaporIstemci.KisaZaman(a.Tarih), "")
                { Ikon = a.Foto ? Ik.Resim : Ik.Belge, Width = w, Location = new Point(0, yy), Nokta = a.Neden.StartsWith("okunamadı") ? Renk.Turuncu : Color.Empty,
                  Ozet = a.Metin != "" ? "“" + a.Metin + "”" : a.Foto || a.Neden.StartsWith("okunamadı") ? "Metin okunamadı · içeriğe bakmak için tıklayıp Dosyayı aç" : "" };
                s.Secili = secili != null && secili.Id == a.Id; s.Tag = a.Id;
                s.MouseUp += (o, e) => { if (e.Button == MouseButtons.Right) IslemMenu(a); else Sec(a); };
                kutu.Controls.Add(s); yy += s.Height + Tema.S(4);
            }
            kutu.ResumeLayout();
            if (secili == null || !l.Any(x => x.Id == secili.Id)) Sec(l.FirstOrDefault());
            else Dugmeler();
            if (!mesgul) { durum.ForeColor = Renk.Yazi3; durum.Text = l.Count + " dosya · tıklayın: yanda önizleme · sağ tık: işlemler"; }
        }

        void Sec(RAtlanan a)
        {
            bool ayni = a != null && secili != null && a.Id == secili.Id;
            secili = a;
            foreach (var r in kutu.Controls.OfType<RaporSatiri>()) { bool sec = a != null && r.Tag as string == a.Id; if (r.Secili != sec) { r.Secili = sec; r.Invalidate(); } }
            Dugmeler();
            if (ayni) return;
            if (a == null) { Onizleme.Yukle(null, ""); return; }
            var kn = kanal; var id = a.Id;
            Onizleme.Yukle(a.Var && kn != null ? (Func<(string, byte[])>)(() => RaporIstemci.Dosya(kn, id, "kontrol")) : null, a.Metin);
        }

        void Dugmeler()
        {
            bool var = secili != null;
            kontrolBtn.Enabled = yokBtn.Enabled = var && !mesgul; acBtn.Enabled = var && secili.Var && !mesgul;
            yokBtn.Text = secili != null && secili.YokSay ? "Geri al" : "Yok say"; yokBtn.BoyutAyarla(); yokBtn.Left = Onizleme.Right - yokBtn.Width;
        }

        void IslemMenu(RAtlanan a)
        {
            if (mesgul) return;
            var m = new AcilirMenu();
            m.Ekle("Kontrole al (bu bir rapor)", Ik.Tik, () => Islem(a, "kontrol", "Kontrole alınıyor…"));
            if (a.Var) m.Ekle("Dosyayı aç", Ik.Ac, () => Ac(a));
            if (a.YokSay) m.Ekle("Geri al (listede göster)", Ik.Yenile, () => Islem(a, "geri", "Geri alınıyor…"));
            else m.Ekle("Yok say", Ik.Kapat, () => Islem(a, "yoksay", "Kaydediliyor…"));
            m.ImlecteGoster(this);
        }

        void Ac(RAtlanan a)
        {
            durum.ForeColor = Renk.Yazi2; durum.Text = "Açılıyor…";
            Task.Run(() =>
            {
                string h = null;
                try { RaporIstemci.AcDosya(RaporIstemci.Dosya(kanal, a.Id, "kontrol")); } catch (Exception ex) { h = ex.Message; }
                BeginInvoke((Action)(() => { durum.ForeColor = h == null ? Renk.YesilKoyu : Renk.HataKoyu; durum.Text = h == null ? "Açıldı" : "Açılamadı: " + h; }));
            });
        }

        void Islem(RAtlanan a, string islem, string bekle)
        {
            mesgul = true; Dugmeler(); durum.ForeColor = Renk.Yazi2; durum.Text = bekle;
            Task.Run(() =>
            {
                string h = null, sonuc = "";
                try
                {
                    var c = kanal.Gonder(new Mesaj("RAPOR_ATLANAN") { ["id"] = a.Id, ["islem"] = islem, ["kullanici"] = Environment.UserName }, 20000);
                    if (!c.Tamam) throw new Exception(c["aciklama"]);
                    sonuc = c["sonuc"];
                    d = RaporIstemci.Durum(kanal);
                }
                catch (Exception ex) { h = ex.Message; }
                BeginInvoke((Action)(() =>
                {
                    mesgul = false; Dugmeler();
                    if (h != null) { durum.ForeColor = Renk.HataKoyu; durum.Text = "Yapılamadı: " + h; return; }
                    Ciz();
                    durum.ForeColor = Renk.YesilKoyu;
                    durum.Text = islem == "kontrol" ? (sonuc == "sirada" ? "Telegram'dan yeniden alınıyor; birkaç dakika içinde kontrol listesinde" : "Kontrol listesine alındı") : islem == "yoksay" ? "Yok sayıldı" : "Geri alındı";
                    if (islem == "kontrol") kaydet?.Invoke("Raporlar: atlanan bir dosya kontrole alındı", 0);
                }));
            });
        }
    }

    // ================================================================== Kontrol / düzeltme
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
            BackColor = Renk.Alan;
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
                        durum = l == null || l.Count == 0 ? "Önizleme gösterilemedi" + (h != "" ? " (" + h + ")" : "") + " · çift tıklayıp dosyayı açın" : "";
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
                    Tema.YaziCiz(g, "Dosyanın ilk satırları", Tema.YaziKalin(Tema.Pt.Etiket), Renk.Yazi3, new RectangleF(r.X, r.Y, r.Width, Tema.S(18)));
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
            var ip = z > 1.01f ? "%" + Math.Round(z * 100) + " · çift tık: sığdır" : "Tekerlek: yakınlaştır · sürükle: kaydır";
            var fi = Tema.Yazi(Tema.Pt.Ikincil);
            float iw = Tema.Olc(g, ip, fi) + Tema.S(16), ih = Tema.S(24);
            var ir = new RectangleF(Tema.S(10), Height - ih - Tema.S(10), iw, ih);
            Tema.Doldur(g, ir, ih / 2, Color.FromArgb(52, 52, 58));
            Tema.YaziCiz(g, ip, fi, Color.White, ir, StringAlignment.Center);
            // İnce kaydırma göstergesi
            float top = Toplam * z;
            if (top > Height)
            {
                float oh = Math.Max(Tema.S(30), Height * Height / top), oy = (Height - oh) * vy / (top - Height);
                Tema.Doldur(g, new RectangleF(Width - Tema.S(6), oy + Tema.S(2), Tema.S(3), oh - Tema.S(4)), Tema.S(1.5f), Color.FromArgb(90, 0, 0, 0));
            }
        }
    }

    /// <summary>
    /// Öğrenci listesini yapıştırma (e-Okul / MEBBİS tablosu, başlık satırıyla). Önce bu bilgisayarda çözülüp denetlenir,
    /// sonra rapor bilgisayarına gönderilir; liste yalnız orada saklanır. Panelde ve "Yönet" izinli bilgisayarlarda açılır.
    /// </summary>
    class OgrenciListesiForm : ModernForm
    {
        public string Sonuc = "";
        readonly Giris kutu; readonly Label durum; readonly Buton kaydet;

        public OgrenciListesiForm(IRaporKanal kanal, int sayi, string zaman) : base("Öğrenci listesi", 620, 520)
        {
            int g = Icerik.Width, y = 0;
            var aciklama = Yazi.Etiket("e-Okul / MEBBİS'teki öğrenci listesini başlık satırıyla birlikte seçip kopyalayın (Ctrl+C) ve aşağıya yapıştırın. Sütunlar başlıktan bulunur: T.C. Kimlik No, Rapor Kayıt No, Adı, Soyadı, Önerilen Eğitim Türü.", Tema.Pt.Govde, false, Renk.Yazi2, false);
            aciklama.SetBounds(0, y, g, Tema.S(60)); Icerik.Controls.Add(aciklama); y += Tema.S(64);
            var not = Yazi.Etiket("Yalnız TC, ad, soyad, rapor kayıt no ve eğitim türü saklanır (rapor bilgisayarında). Yeni liste eskisinin yerine geçer." + (sayi > 0 ? " Şu an " + sayi + " öğrenci var (" + RaporIstemci.KisaZaman(zaman) + ")." : ""), Tema.Pt.Ikincil, false, Renk.Yazi3, false);
            not.SetBounds(0, y, g, Tema.S(36)); Icerik.Controls.Add(not); y += Tema.S(42);
            var yapistir = new Buton("Panodan yapıştır", Ik.Kopyala, ButonTuru.Ikincil) { Location = new Point(0, y) };
            Icerik.Controls.Add(yapistir); y += yapistir.Height + Tema.S(8);
            kaydet = new Buton("Kaydet", Ik.Tik, ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right, Enabled = false };
            kaydet.Location = new Point(g - kaydet.Width, Icerik.Height - kaydet.Height);
            durum = new Label { AutoSize = false, Font = Tema.Yazi(Tema.Pt.Ikincil), ForeColor = Renk.Yazi2, BackColor = Renk.Zemin, AutoEllipsis = true, UseMnemonic = false, TextAlign = ContentAlignment.MiddleLeft, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            durum.SetBounds(0, kaydet.Top, kaydet.Left - Tema.S(12), kaydet.Height);
            kutu = new Giris(false, true) { Ipucu = "Listeyi buraya yapıştırın", Location = new Point(0, y), Width = g, Height = kaydet.Top - y - Tema.S(12), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            kutu.Kutu.ScrollBars = ScrollBars.Vertical; kutu.Kutu.WordWrap = false; kutu.Kutu.MaxLength = 0; kutu.Kutu.Font = Tema.Yazi(9f);
            Icerik.Controls.AddRange(new Control[] { kutu, durum, kaydet });

            void Denetle()
            {
                if (kutu.Text.Trim() == "") { durum.ForeColor = Renk.Yazi2; durum.Text = ""; kaydet.Enabled = false; return; }
                var (l, atlanan, hata) = Rapor.RaporOkuyucu.ListeCoz(kutu.Text);
                if (hata != null) { durum.ForeColor = Renk.Hata; durum.Text = hata; kaydet.Enabled = false; return; }
                durum.ForeColor = Renk.Yazi2; durum.Text = l.Count + " öğrenci bulundu" + (atlanan > 0 ? " · " + atlanan + " satır atlanacak (TC geçersiz)" : "") + " · Kaydet'e basın";
                kaydet.Enabled = l.Count > 0;
            }
            kutu.TextChanged += (s, e) => Denetle();
            yapistir.Click += (s, e) => { try { kutu.Text = Clipboard.GetText(); } catch (Exception ex) { durum.ForeColor = Renk.Hata; durum.Text = "Pano okunamadı: " + ex.Message; } };
            kaydet.Click += (s, e) =>
            {
                var metin = kutu.Text;
                kaydet.Enabled = false; yapistir.Enabled = false; durum.ForeColor = Renk.MaviKoyu; durum.Text = "Rapor bilgisayarına gönderiliyor…";
                Task.Run(() =>
                {
                    Mesaj c; try { c = kanal.Gonder(new Mesaj("RAPOR_LISTE") { ["kullanici"] = Environment.UserName, Veri = Encoding.UTF8.GetBytes(metin) }, 60000); } catch (Exception ex) { c = Mesaj.Hata(ex.Message); }
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            yapistir.Enabled = true;
                            if (c == null || !c.Tamam) { durum.ForeColor = Renk.Hata; durum.Text = "Kaydedilemedi: " + (c?["aciklama"] ?? "rapor bilgisayarı cevap vermedi"); kaydet.Enabled = true; return; }
                            var inc = c["incelenecek"];
                            Sonuc = c["sayi"] + " öğrenci kaydedildi" + (c["atlanan"] != "0" && c["atlanan"] != "" ? " · " + c["atlanan"] + " satır atlandı" : "") + (inc != "0" && inc != "" ? " · " + inc + " rapor incelenecek" : "");
                            DialogResult = DialogResult.OK; Close();
                        }));
                    }
                    catch { }
                });
            };
        }
    }

    /// <summary>
    /// Veli bilgisini elle yazma / düzeltme. Solda raporun kendisi (bakarak yazılır), sağda veli adı, telefon, adres.
    /// "Kaydet ve sonrakine geç": Adres eksik listesinde art arda girmek için. Boş bırakılan alan boş kalır.
    /// </summary>
    class VeliForm : ModernForm
    {
        readonly Giris veli, tel, adres;
        public bool Sonraki;
        public string VeliAd => veli.Text.Trim(); public string Tel => tel.Text.Trim(); public string Adres => adres.Text.Trim();
        public VeliForm(IRaporKanal kanal, RKayit k, string vAd, string vTel, string vAdres, string sonrakiAd) : base("Veli bilgisi", 1000, 600)
        {
            int off = Tema.S(460);
            int g = Icerik.Width - off, y = 0;
            var onizleme = new RaporOnizleme { Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            onizleme.SetBounds(0, 0, off - Tema.S(24), Icerik.Height);
            Icerik.Controls.Add(onizleme);
            if (kanal != null) onizleme.Yukle(() => RaporIstemci.Dosya(kanal, k, "kontrol"));
            var ust = Yazi.Etiket(k.Ad + " · " + k.TurTam, 10.5f, true, Renk.Yazi, false); ust.SetBounds(off, y, g, Tema.S(24)); Icerik.Controls.Add(ust); y += Tema.S(26);
            var alt = Yazi.Etiket((k.VeliNeden != "" ? "Kontrol: " + k.VeliNeden + " · " : "") + "yalnız rapor arşivi bilgisayarında saklanır", 9f, false, k.VeliNeden != "" ? Renk.Turuncu : Renk.Yazi2, false); alt.SetBounds(off, y, g, Tema.S(22)); Icerik.Controls.Add(alt); y += Tema.S(36);
            veli = Alan("Veli adı soyadı", vAd, "Ör. Ayşe Yılmaz", ref y, off, g);
            tel = Alan("Telefon", vTel, "05xx xxx xx xx", ref y, off, g);
            adres = Alan("Adres", vAdres, "Mahalle, sokak, no, ilçe", ref y, off, g);
            var kaydet = AltDugmeler("Kaydet", ButonTuru.Birincil, Ik.Tik);
            kaydet.Click += (s, e) => { Sonraki = false; DialogResult = DialogResult.OK; Close(); };
            if (sonrakiAd != "")
            {
                var ileri = new Buton("Kaydet, sonrakine geç", Ik.Sag, ButonTuru.Ikincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
                ileri.Location = new Point(off, Icerik.Height - ileri.Height);
                ileri.Click += (s, e) => { Sonraki = true; DialogResult = DialogResult.OK; Close(); };
                Icerik.Controls.Add(ileri);
            }
        }
        Giris Alan(string etiket, string metin, string ipucu, ref int y, int off, int g)
        {
            var l = Yazi.Etiket(etiket, 9f, true, Renk.Yazi2); l.Location = new Point(off, y); Icerik.Controls.Add(l); y += Tema.S(22);
            var gk = new Giris { Ipucu = ipucu, Text = metin, Location = new Point(off, y), Width = g }; Icerik.Controls.Add(gk); y += Tema.S(52); return gk;
        }
    }

    class RaporKontrolForm : ModernForm
    {
        readonly IRaporKanal kanal; readonly RKayit k;
        readonly Buton cozger, ram, kaydetBtn;
        readonly Giris ad, tc, altTur, no, tarih, bitis;
        readonly Anahtar surekli;
        readonly Label durum, altEtiket, noEtiket;
        string tur;
        public string Sonuc = "";
        public bool YokSayildi;

        internal readonly RaporOnizleme Onizleme;

        public RaporKontrolForm(IRaporKanal kanal, RKayit k, List<(string ad, string tc)> bilinen) : base(k.Durum == "kontrol" ? "Raporu kontrol et" : "Raporu düzelt", 1000, 680)
        {
            this.kanal = kanal; this.k = k; tur = k.Tur;
            // Solda raporun kendisi, sağda bilgiler: bakarak yazılır (Osman 1.9.6)
            int off = Tema.S(460);
            int g = Icerik.Width - off, y = 0;
            Onizleme = new RaporOnizleme { Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left };
            Onizleme.SetBounds(0, 0, off - Tema.S(24), Icerik.Height);
            Onizleme.Ac += (s, e) => Task.Run(() => { try { RaporIstemci.Ac(kanal, k, "kontrol"); } catch { } });
            if (kanal != null) Onizleme.Yukle(() => RaporIstemci.Dosya(kanal, k, "kontrol"));
            if (k.Durum == "kontrol")
            {
                var neden = Yazi.Etiket("Otomatik arşivlenmedi: " + k.Neden + ". Dosyayı açıp bilgileri tamamlayın.", 9.5f, false, Renk.Yazi2, false);
                neden.SetBounds(0, y, g, Tema.S(40)); Icerik.Controls.Add(neden); y += Tema.S(44);
            }
            var ac = new Buton("Dosyayı aç", Ik.Ac, ButonTuru.Ikincil) { Location = new Point(0, y) };
            ac.Click += (s, e) => Task.Run(() => { try { RaporIstemci.Ac(kanal, k, "kontrol"); } catch (Exception ex) { BeginInvoke((Action)(() => durum.Text = "Açılamadı: " + ex.Message)); } });
            Icerik.Controls.Add(ac); y += Tema.S(52);

            Etiket("Tür", ref y);
            cozger = new Buton("ÇÖZGER", "", ButonTuru.Ikincil) { Location = new Point(0, y), Width = Tema.S(120) };
            ram = new Buton("RAM", "", ButonTuru.Ikincil) { Location = new Point(Tema.S(128), y), Width = Tema.S(120) };
            cozger.Click += (s, e) => TurSec("ÇÖZGER"); ram.Click += (s, e) => TurSec("RAM");
            Icerik.Controls.AddRange(new Control[] { cozger, ram }); y += Tema.S(48);

            Etiket("Ad soyad", ref y);
            ad = Kutu(k.Ad, "Ör. Zehra Özsoy", ref y, g);
            // Bilinen öğrenciler: yazarken tamamlanır, TC kendiliğinden dolar
            var oneri = new AutoCompleteStringCollection(); oneri.AddRange(bilinen.Select(x => x.ad).Distinct().ToArray());
            ad.Kutu.AutoCompleteCustomSource = oneri; ad.Kutu.AutoCompleteMode = AutoCompleteMode.SuggestAppend; ad.Kutu.AutoCompleteSource = AutoCompleteSource.CustomSource;
            ad.TextChanged += (s, e) => { var b = bilinen.FirstOrDefault(x => x.ad == ad.Text.Trim() && x.tc != ""); if (b.tc != null && tc.Text.Trim() == "") tc.Text = b.tc; };
            Etiket("TC kimlik no (biliniyorsa)", ref y);
            tc = Kutu(k.Tc, "11 hane", ref y, g / 2);
            // RAM: rapor türü ve rapor kayıt no yan yana
            altEtiket = Yazi.Etiket("RAM rapor türü", 9f, true, Renk.Yazi2); altEtiket.Location = new Point(0, y);
            noEtiket = Yazi.Etiket("Rapor kayıt no", 9f, true, Renk.Yazi2); noEtiket.Location = new Point(g / 2 + Tema.S(8), y);
            Icerik.Controls.AddRange(new Control[] { altEtiket, noEtiket }); y += Tema.S(22);
            altTur = new Giris { Ipucu = "Destek Eğitim", Text = k.Alt ?? "", Location = new Point(0, y), Width = g / 2 - Tema.S(8) };
            no = new Giris { Ipucu = "ör. 9117904", Text = k.No ?? "", Location = new Point(g / 2 + Tema.S(8), y), Width = g / 2 - Tema.S(8) };
            Icerik.Controls.AddRange(new Control[] { altTur, no }); y += Tema.S(52);
            var t1 = Yazi.Etiket("Rapor tarihi", 9f, true, Renk.Yazi2); t1.Location = new Point(0, y);
            var t2 = Yazi.Etiket("Bitiş tarihi", 9f, true, Renk.Yazi2); t2.Location = new Point(g / 2 + Tema.S(8), y);
            Icerik.Controls.AddRange(new Control[] { t1, t2 }); y += Tema.S(22);
            tarih = new Giris { Ipucu = "gg.aa.yyyy", Text = RaporIstemci.Tarih(k.Tarih), Location = new Point(0, y), Width = g / 2 - Tema.S(8) };
            bitis = new Giris { Ipucu = "gg.aa.yyyy", Text = RaporIstemci.Tarih(k.Bitis), Location = new Point(g / 2 + Tema.S(8), y), Width = g / 2 - Tema.S(8) };
            Icerik.Controls.AddRange(new Control[] { tarih, bitis }); y += Tema.S(52);
            surekli = new Anahtar("Süresiz (sürekli) rapor") { Location = new Point(0, y), Width = g / 2, Acik = k.Surekli };
            surekli.Degisti += (s, e) => bitis.Enabled = !surekli.Acik;
            bitis.Enabled = !k.Surekli;
            Icerik.Controls.Add(surekli); y += Tema.S(40);
            durum = Yazi.Etiket("", 9f, false, Renk.HataKoyu, false); durum.SetBounds(g / 2 + Tema.S(8), y, g / 2 - Tema.S(8), Tema.S(32)); durum.TextAlign = ContentAlignment.MiddleRight;
            Icerik.Controls.Add(durum); y += Tema.S(8);

            kaydetBtn = AltDugmeler(k.Durum == "kontrol" ? "Arşivle" : "Kaydet", ButonTuru.Birincil, Ik.Tik);
            kaydetBtn.Click += (s, e) => Gonder(false);
            if (k.Durum == "kontrol")
            {
                var degil = new Buton("Rapor değil", Ik.Sil, ButonTuru.Sade) { Anchor = AnchorStyles.Bottom | AnchorStyles.Left };
                degil.Location = new Point(0, Icerik.Height - degil.Height);
                degil.Click += (s, e) => Gonder(true);
                Icerik.Controls.Add(degil);
            }
            // Bilgi alanları sağ sütuna kayar (alt sağdaki Vazgeç / Arşivle zaten sağda)
            foreach (Control c in Icerik.Controls.Cast<Control>().ToList())
                if ((c.Anchor & AnchorStyles.Right) == 0) c.Left += off;
            Icerik.Controls.Add(Onizleme);
            TurSec(tur);
        }

        Label Etiket(string metin, ref int y)
        {
            var l = Yazi.Etiket(metin, 9f, true, Renk.Yazi2); l.Location = new Point(0, y); Icerik.Controls.Add(l); y += Tema.S(22); return l;
        }

        Giris Kutu(string metin, string ipucu, ref int y, int w)
        {
            var gk = new Giris { Ipucu = ipucu, Text = metin ?? "", Location = new Point(0, y), Width = w };
            Icerik.Controls.Add(gk); y += Tema.S(52); return gk;
        }

        void TurSec(string t)
        {
            tur = t;
            cozger.Tur = t == "ÇÖZGER" ? ButonTuru.Birincil : ButonTuru.Ikincil; cozger.Invalidate();
            ram.Tur = t == "RAM" ? ButonTuru.Birincil : ButonTuru.Ikincil; ram.Invalidate();
            if (altTur != null) { altTur.Enabled = no.Enabled = t == "RAM"; altEtiket.ForeColor = noEtiket.ForeColor = t == "RAM" ? Renk.Yazi2 : Renk.Yazi3; }
        }

        void Gonder(bool yoksay)
        {
            var m = new Mesaj("RAPOR_KARAR") { ["id"] = k.Id, ["kullanici"] = Environment.UserName, ["ad"] = k.Ad };
            if (yoksay) m["islem"] = "yoksay";
            else
            {
                var t1 = RaporIstemci.IsoTarih(tarih.Text); var t2 = RaporIstemci.IsoTarih(bitis.Text);
                if (tur != "ÇÖZGER" && tur != "RAM") { durum.Text = "Türü seçin: ÇÖZGER mi RAM mı?"; return; }
                if (ad.Text.Trim().Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries).Length < 2) { durum.Text = "Ad ve soyadı yazın."; return; }
                if (tc.Text.Trim() != "" && !Rapor.RaporOkuyucu.TcDogru(tc.Text.Trim())) { durum.Text = "TC kimlik numarası geçersiz (boş da bırakabilirsiniz)."; return; }
                if (t1 == null || t2 == null) { durum.Text = "Tarihi gg.aa.yyyy olarak yazın (ör. 02.06.2026)."; return; }
                // ÇÖZGER'de bitiş yazılmadıysa: bir yıllık sayılır
                if (t2 == "" && !surekli.Acik && tur == "ÇÖZGER" && t1 != "") t2 = DateTime.ParseExact(t1, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddYears(1).AddDays(-1).ToString("yyyy-MM-dd");
                m["islem"] = "kaydet"; m["tur"] = tur; m["ad"] = ad.Text.Trim(); m["tc"] = tc.Text.Trim(); m["alt"] = tur == "RAM" ? altTur.Text.Trim() : ""; m["no"] = tur == "RAM" ? no.Text.Trim() : k.No ?? "";
                m["tarih"] = t1; m["bitis"] = surekli.Acik ? "" : t2; m["surekli"] = surekli.Acik ? "1" : "0";
            }
            kaydetBtn.Enabled = false; durum.ForeColor = Renk.Yazi2; durum.Text = "Kaydediliyor…";
            Task.Run(() =>
            {
                string hata = "";
                try { var c = kanal.Gonder(m, 30000); if (!c.Tamam) hata = c["aciklama"]; }
                catch (Exception ex) { hata = ex.Message; }
                BeginInvoke((Action)(() =>
                {
                    kaydetBtn.Enabled = true;
                    if (hata != "") { durum.ForeColor = Renk.HataKoyu; durum.Text = hata; return; }
                    YokSayildi = yoksay;
                    Sonuc = yoksay ? "Raporlar: bir dosya \"rapor değil\" olarak işaretlendi" : "Raporlar: " + ad.Text.Trim() + " · " + tur + (k.Durum == "kontrol" ? " onaylanıp arşivlendi" : " düzeltildi");
                    DialogResult = DialogResult.OK; Close();
                }));
            });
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

        public RaporKurulumForm(List<Pc> pcler, YonetimAyar ayarlar, Pc host, RDurum d, Action<string, int> kaydet) : base("Rapor arşivi", 580, 600)
        {
            SabitBoyut = true;
            this.pcler = pcler; this.ayarlar = ayarlar; this.host = host; this.d = d; this.kaydet = kaydet;
            int g = Icerik.Width;
            adimYazi = Yazi.UstBaslik("", Renk.Yazi3); adimYazi.Location = new Point(0, 0);
            govde = new Panel { Location = new Point(0, Tema.S(28)), Size = new Size(g, Icerik.Height - Tema.S(28) - Tema.S(96)), BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            durum = Yazi.Etiket("", 9.25f, false, Renk.Yazi2, false); durum.SetBounds(0, Icerik.Height - Tema.S(90), g, Tema.S(42)); durum.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            ileri = new Buton("İleri", Ik.Sag, ButonTuru.Birincil) { Anchor = AnchorStyles.Bottom | AnchorStyles.Right };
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

        void Adim(string ust, string ileriYazi, Action ileriA, Action geriA)
        {
            foreach (Control c in govde.Controls.Cast<Control>().ToList()) { govde.Controls.Remove(c); c.Dispose(); }
            adimYazi.Text = ust; durum.Text = ""; durum.ForeColor = Renk.Yazi2; aktifAdim = ust;
            ileriIs = ileriA; geriIs = geriA;
            ileri.Visible = ileriA != null; ileri.Enabled = true;
            if (ileriA != null) { ileri.Text = ileriYazi; ileri.BoyutAyarla(); ileri.Width = Math.Max(ileri.Width, Tema.S(110)); ileri.Left = Icerik.Width - ileri.Width; }
            geri.Visible = geriA != null;
        }

        Label Metin(string s, ref int y, float boyut = 9.75f, Color? renk = null, int yuk = 0)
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
        void Gonder(Pc hedef, Mesaj m, int zaman, Action<Mesaj> tamam)
        {
            Task.Run(() =>
            {
                Mesaj c = null; string h = ""; var adim = aktifAdim;
                try { c = Baglanti.Gonder(hedef.Ip, m, zaman); if (!c.Tamam) h = c["aciklama"].Contains("Bilinmeyen") ? hedef.Baslik + " bilgisayarındaki Sem güncellenmeli (1.9.0)." : c["aciklama"]; }
                catch (Exception ex) { h = ex.Message; }
                Ui(() => { if (adim != aktifAdim) return; /* kullanıcı başka adıma geçti */ if (h != "") Hata(h); else { ileri.Enabled = true; tamam(c); } });
            });
        }

        // ------------------------------------------------------------------ Yönet (kurulu)
        void Yonet()
        {
            Adim("Ayarlar", null, null, null);
            int y = 0;
            var kutu = new Panel { Location = new Point(0, 0), Size = new Size(govde.Width, govde.Height), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            void Satir(string baslik, string alt, string ikon, Action a, Color? renk = null)
            {
                var s = new RaporSatiri(baslik, alt, "") { Ikon = ikon, Nokta = renk ?? Color.Empty, Width = kutu.Width - Tema.S(30), Location = new Point(0, y) };
                s.Click += (o, e) => a(); kutu.Controls.Add(s); y += Tema.S(58);
            }
            // Başka bilgisayarda durdurulmuş (daha önceki) arşiv varsa: ona geri dönülebilir (düzeltmeler orada)
            foreach (var (ep, n, son) in RaporIstemci.DurmusArsivler(pcler, host))
                Satir(ep.Baslik + " bilgisayarında eski arşiv var · " + n + " rapor", "Son eklenen " + RaporIstemci.KisaZaman(son) + " · bu arşive geri dön (düzeltmeler korunur)", Ik.Gecmis, () => GeriDonAdimi(ep), Renk.Turuncu);
            Satir("Telegram hesabı: " + (d.Hesap != "" ? d.Hesap : "giriş yapıldı"), "Yeniden giriş yapmak ya da başka hesaba geçmek için", Ik.Kisi, AnahtarAdimi);
            Satir("Grup: " + d.Grup, "Raporların alındığı Telegram grubunu değiştir", Ik.Kisiler, GrupAdimi);
            int yon = ayarlar.RaporErisim.Count(x => x.Value == "yonet"), gor = ayarlar.RaporErisim.Count(x => x.Value == "gor");
            Satir("Kimler açabilsin", (yon + gor == 0 ? "Henüz hiçbir bilgisayar seçilmedi" : (yon > 0 ? yon + " bilgisayar yönetir" : "") + (yon > 0 && gor > 0 ? ", " : "") + (gor > 0 ? gor + " bilgisayar görüntüler" : "")) + " · masaüstünde \"Raporlar\"", Ik.Masaustu, ErisimAdimi);
            Satir("Rapor bilgisayarı: " + host.Baslik, "Arşiv " + d.Klasor + " klasöründe · başka bilgisayara taşı", Ik.Bina, TasimaAdimi);
            var yb = pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporYedek, StringComparison.OrdinalIgnoreCase));
            Satir("Yedek bilgisayarı: " + (ayarlar.RaporYedek == "" ? "seçilmedi" : yb?.Baslik ?? ayarlar.RaporYedek),
                ayarlar.RaporYedek == "" ? "Arşivin ikinci kopyası başka bir bilgisayarda tutulsun" : d.YedekHata != "" ? d.YedekHata : d.SonYedek != "" ? "Son yedek " + RaporIstemci.KisaZaman(d.SonYedek) + " · yeni raporlar hemen kopyalanır" : "İlk yedek birkaç dakika içinde alınır",
                Ik.Kopyala, YedekAdimi, ayarlar.RaporYedek == "" || d.YedekHata != "" ? Renk.Turuncu : (Color?)null);
            Satir("Öğrenci listesi: " + (d.ListeSayisi > 0 ? d.ListeSayisi + " öğrenci" : "yapıştırılmadı"),
                d.ListeSayisi > 0 ? "Son güncelleme " + RaporIstemci.KisaZaman(d.ListeZaman) + " · ad yazımı, eğitim türü, raporu olmayanlar" : "TC, ad ve eğitim türü listeden alınır; raporu olmayanlar görünür", Ik.Kisiler, ListeAdimi);
            int atl = d.Atlananlar.Count(x => !x.YokSay);
            Satir("Atlanan dosyalar" + (atl > 0 ? ": " + atl : ""), "Rapor değil / okunamadı / çok büyük denilenler · kontrole al, yok say", Ik.Belge, () =>
            {
                using (var f = new RaporAtlananForm(new PanelKanali(host), d, kaydet)) f.ShowDialog(this);
            }, atl > 0 ? Renk.Turuncu : (Color?)null);
            Satir("Erişim kaydı", "Hangi bilgisayardan kim, hangi raporu ne zaman açtı, yazdırdı, kaydetti; gruptan sorgular", Ik.Gecmis, ErisimKaydiAdimi);
            int sorun = d.DenetimSorun.Count(x => x.id != "");
            Satir("Bütünlük denetimi" + (sorun > 0 ? ": " + sorun + " sorun" : ""), d.SonDenetim == "" ? "Haftada bir: arşivdeki dosyalar yedekleriyle karşılaştırılır" : "Son denetim " + RaporIstemci.KisaZaman(d.SonDenetim) + (sorun == 0 ? " · sorun yok" : " · yedekten geri yüklenebilir"),
                Ik.Tik, DenetimAdimi, sorun > 0 ? Renk.Hata : (Color?)null);
            Satir("Telegram bağlantısını kaldır", "Arşiv ve klasörler yerinde kalır; yeni raporlar alınmaz", Ik.Kapat, Kaldir, Renk.Hata);
        }

        // ------------------------------------------------------------------ Öğrenci listesi (yapıştır)
        void ListeAdimi()
        {
            Giris kutuL = null;
            Adim("Öğrenci listesi", "Kaydet", () =>
            {
                var metin = kutuL.Text;
                if (metin.Trim() == "") { Hata("Listeyi kopyalayıp kutuya yapıştırın."); return; }
                // Önce bu bilgisayarda denetlenir (hatalıysa gönderilmez)
                var (l, atlanan, hata) = Rapor.RaporOkuyucu.ListeCoz(metin);
                if (hata != null) { Hata(hata); return; }
                Bekle(l.Count + " öğrenci gönderiliyor…");
                Gonder(host, new Mesaj("RAPOR_LISTE") { ["kullanici"] = Environment.UserName, Veri = Encoding.UTF8.GetBytes(metin) }, 60000, c =>
                {
                    kutuL.Text = "";
                    var n = c["sayi"]; var inc = c["incelenecek"];
                    durum.ForeColor = Renk.YesilKoyu;
                    durum.Text = n + " öğrenci alındı" + (c["atlanan"] != "0" ? " · " + c["atlanan"] + " satır atlandı (TC geçersiz)" : "") + (inc != "0" && inc != "" ? " · " + inc + " rapor incelenecek" : "");
                    kaydet?.Invoke("Raporlar: öğrenci listesi güncellendi (" + n + " öğrenci)", 1);
                });
            }, Yonet);
            int y = 0;
            Metin("e-Okul / RAM'deki öğrenci listesini başlık satırıyla birlikte seçip kopyalayın (Ctrl+C) ve aşağıya yapıştırın (Ctrl+V). Sütunlar başlıktan bulunur: T.C. Kimlik No, Rapor Kayıt No, Adı, Soyadı, ÖNERİLEN EĞİTİM TÜRÜ.", ref y);
            Metin("Yalnız TC, ad, soyad, rapor kayıt no ve eğitim türü saklanır (rapor bilgisayarında, korumalı klasörde). Yeni liste eskisinin yerine geçer." +
                  (d.ListeSayisi > 0 ? " Şu an " + d.ListeSayisi + " öğrenci var (" + RaporIstemci.KisaZaman(d.ListeZaman) + ")." : ""), ref y, 9f, Renk.Yazi3);
            var yapistir = new Buton("Panodan yapıştır", Ik.Kopyala, ButonTuru.Ikincil) { Location = new Point(0, y) };
            yapistir.Click += (o, e) => { try { kutuL.Text = Clipboard.GetText(); durum.ForeColor = Renk.Yazi2; durum.Text = Satirlar(kutuL.Text) + " satır yapıştırıldı · Kaydet'e basın"; } catch (Exception ex) { Hata("Pano okunamadı: " + ex.Message); } };
            govde.Controls.Add(yapistir); y += yapistir.Height + Tema.S(8);
            kutuL = new Giris(false, true) { Ipucu = "Listeyi buraya yapıştırın", Location = new Point(0, y), Width = govde.Width, Height = Math.Max(Tema.S(80), govde.Height - y), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            kutuL.Kutu.ScrollBars = ScrollBars.Vertical; kutuL.Kutu.WordWrap = false; kutuL.Kutu.MaxLength = 0; kutuL.Kutu.Font = Tema.Yazi(9f);
            kutuL.TextChanged += (o, e) => { if (kutuL.Text != "") { durum.ForeColor = Renk.Yazi2; durum.Text = Satirlar(kutuL.Text) + " satır · Kaydet'e basın"; } };
            govde.Controls.Add(kutuL);
        }

        static int Satirlar(string s) => (s ?? "").Split('\n').Count(x => x.Trim() != "");

        // ------------------------------------------------------------------ Erişim kaydı
        void ErisimKaydiAdimi()
        {
            Adim("Erişim kaydı", null, null, Yonet);
            int y = 0;
            var ara = new Giris { Ipucu = "Ara: bilgisayar, kullanıcı, öğrenci, işlem", Location = new Point(0, y), Width = govde.Width };
            govde.Controls.Add(ara); y += Tema.S(50);
            string sure = "30";
            var haplar = new List<Hap>(); int x = 0;
            foreach (var (kod, ad) in new[] { ("1", "Bugün"), ("7", "7 gün"), ("30", "30 gün"), ("0", "Tümü"), ("grup", "Gruptan sorgular") })
            {
                var h = new Hap(ad) { Tag = kod, Secili = kod == sure, Location = new Point(x, y) };
                x += h.Width + Tema.S(6); haplar.Add(h); govde.Controls.Add(h);
            }
            y += Tema.S(38);
            var liste = new ListBox { BorderStyle = BorderStyle.None, BackColor = Renk.Zemin, DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = Tema.S(40), IntegralHeight = false };
            var tum = new List<string[]>();
            liste.DrawItem += (o, e) =>
            {
                if (e.Index < 0 || e.Index >= liste.Items.Count) return;
                var p = (string[])liste.Items[e.Index];
                var g = e.Graphics; Tema.Kaliteli(g);
                using (var z = new SolidBrush((e.State & DrawItemState.Selected) != 0 ? Renk.Acik(Renk.Mavi, 26) : Renk.Zemin)) g.FillRectangle(z, e.Bounds);
                var b = e.Bounds; int sol = Tema.S(8), zw = Tema.S(118);
                Tema.YaziCiz(g, p[0].Length >= 16 ? RaporIstemci.KisaZaman(p[0].Substring(0, 16)) : p[0], Tema.Yazi(8.5f), Renk.Yazi3, new RectangleF(b.X + sol, b.Y + Tema.S(3), zw, Tema.S(18)));
                Tema.YaziCiz(g, p[1] + (p[2] != "" ? " · " + p[2] : ""), Tema.Yazi(8.5f), Renk.Yazi3, new RectangleF(b.X + sol, b.Y + Tema.S(20), zw + Tema.S(60), Tema.S(18)));
                Tema.YaziCiz(g, p[3], Tema.YaziKalin(9f), Renk.Yazi, new RectangleF(b.X + sol + zw + Tema.S(64), b.Y + Tema.S(3), b.Width - zw - Tema.S(80), Tema.S(18)));
                Tema.YaziCiz(g, p[4], Tema.Yazi(8.5f), Renk.Yazi2, new RectangleF(b.X + sol + zw + Tema.S(64), b.Y + Tema.S(20), b.Width - zw - Tema.S(80), Tema.S(18)));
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
                durum.ForeColor = Renk.Yazi3; durum.Text = l.Count + " kayıt" + (tum.Count > l.Count ? " (toplam " + tum.Count + ")" : "") + " · en yenisi üstte · kayıtlar silinemez";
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
            Metin("Haftada bir, arşivdeki her raporun dosyası kaydedilen özetiyle, rapor bilgisayarındaki gizli yedekle ve yedek bilgisayarındaki kopyayla karşılaştırılır. Bilgisayarı yormamak için yavaş çalışır.", ref y);
            var sorunlar = dd.DenetimSorun.Where(x => x.id != "").ToList();
            foreach (var u in dd.DenetimSorun.Where(x => x.id == "")) Metin(u.sorun, ref y, 9f, Renk.Turuncu);
            Metin(dd.SonDenetim == "" ? "Henüz denetlenmedi." : "Son denetim " + RaporIstemci.KisaZaman(dd.SonDenetim) + ": " + (sorunlar.Count == 0 ? "sorun yok" : sorunlar.Count + " raporda sorun var."), ref y, 10f, sorunlar.Count == 0 ? Renk.YesilKoyu : Renk.HataKoyu);
            if (sorunlar.Count == 0) return;
            var hepsi = new Buton("Hepsini yedekten geri yükle", Ik.Yenile, ButonTuru.Birincil) { Location = new Point(0, y) };
            hepsi.Click += (o, e) => Onar("", sorunlar.Count + " rapor");
            govde.Controls.Add(hepsi); y += hepsi.Height + Tema.S(8);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0;
            foreach (var (id, sorun) in sorunlar)
            {
                var k = dd.Kayitlar.FirstOrDefault(r => r.Id == id);
                var s = new RaporSatiri(k != null ? k.Ad + " · " + k.TurTam : "Rapor " + id, sorun + " · tıklayın: yedekten geri yükle", "") { Ikon = Ik.Belge, Nokta = Renk.Hata, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy) };
                s.Click += (o, e) => Onar(id, k?.Ad ?? id);
                kutu.Controls.Add(s); yy += s.Height + Tema.S(4);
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
            Adim("1 / 5 · Rapor bilgisayarı", "İleri", () =>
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
            }, null);
            int y = 0;
            Metin("Raporları Telegram'dan alıp arşivleyecek bilgisayarı seçin. Gün içinde en uzun açık kalan bilgisayar olsun; arşiv onun diskinde durur, diğerleri ağdan açar.", ref y);
            var acik = pcler.Where(p => p.Acik && p.SonDurum != null).OrderBy(p => p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(p => p.Baslik).ToList();
            if (acik.Count == 0) { Metin("Açık bilgisayar bulunamadı.", ref y, 10f, Renk.HataKoyu); return; }
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0;
            foreach (var p in acik)
            {
                bool uygun = p.SonDurum.Alan.ContainsKey("rapor");
                var (an, ason, _) = RaporIstemci.ArsivBilgisi(p);
                var s = new RaporSatiri(p.Baslik + (p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase) ? " (bu bilgisayar)" : ""),
                    !uygun ? "Sem " + p.SonDurum["surum"] + ": önce güncellenmeli" : an > 0 ? "Arşiv var · " + an + " rapor · son eklenen " + RaporIstemci.KisaZaman(ason) : p.Ip + " · Sem " + p.SonDurum["surum"], "")
                    { Ikon = p.Ikon, Nokta = an > 0 ? Renk.YesilKoyu : Color.Empty, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy) };
                s.Click += (o, e) =>
                {
                    if (!uygun) { Hata(p.Baslik + " bilgisayarındaki Sem eski; önce Güncellemeler'den güncelleyin."); return; }
                    secili = p; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); }
                    durum.Text = "";
                };
                // Arşivi olan bilgisayar önceden seçili gelir
                if (uygun && (secili == null || (an > 0 && RaporIstemci.ArsivBilgisi(secili).n == 0))) { foreach (var x in satirlar) x.Secili = false; secili = p; s.Secili = true; }
                satirlar.Add(s); kutu.Controls.Add(s); yy += Tema.S(56);
            }
        }

        // ------------------------------------------------------------------ Rapor bilgisayarına ulaşılamıyor
        /// <summary>Arşiv kuruluyken rapor bilgisayarı kapalı / cevap vermiyor: beklenir; baştan kurulum yalnız açık bir uyarıyla.</summary>
        void UlasilamiyorAdimi()
        {
            var ad = host?.Baslik ?? pcler.FirstOrDefault(p => string.Equals(p.Ad, ayarlar.RaporPc, StringComparison.OrdinalIgnoreCase))?.Baslik ?? ayarlar.RaporPc;
            Adim("Rapor bilgisayarı", "Tamam", () => { DialogResult = DialogResult.Cancel; Close(); }, null);
            int y = 0;
            Metin(ad + " bilgisayarına şu an ulaşılamıyor (kapalı ya da açılıyor).", ref y, 10f, Renk.Yazi);
            Metin("Arşiv orada duruyor; açılınca kaldığı yerden devam eder. Bu arada gruba atılan raporlar kaybolmaz, açılınca alınır. Birkaç dakika sonra ayarları yeniden açın.", ref y);
            var bastan = new Buton("Başka bilgisayarda yeniden kur…", Ik.Uyari, ButonTuru.Sade) { Location = new Point(0, y + Tema.S(8)) };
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
            Metin(eski.Baslik + " bilgisayarında durdurulmuş bir arşiv var: " + n + " rapor, son eklenen " + RaporIstemci.KisaZaman(son) + ".", ref y, 10f, Renk.Yazi);
            Metin("Bu arşive dönülünce onaylar, düzeltmeler, kaldırılanlar ve klasörden aktarılanlar olduğu gibi gelir. Arada gruba atılan raporlar Telegram'dan alınır; onlara gruba yeniden yanıt yazılmaz.", ref y);
        }

        // ------------------------------------------------------------------ 2. Telegram anahtarı
        void AnahtarAdimi()
        {
            Giris id = null, hash = null;
            Adim("2 / 5 · Telegram anahtarı", "İleri", () =>
            {
                int n;
                if (!int.TryParse(id.Text.Trim(), out n)) { Hata("api_id yalnız rakamlardan oluşur."); return; }
                if (hash.Text.Trim().Length != 32) { Hata("api_hash 32 karakterdir; tamamını kopyalayın."); return; }
                TelefonAdimi(id.Text.Trim(), hash.Text.Trim());
            }, host != null && d != null && d.GirisVar ? (Action)Yonet : BilgisayarAdimi);
            int y = 0;
            Metin("Telegram, raporları okuyacak programlar için bir kerelik bir anahtar istiyor. 2 dakika sürer:", ref y, 9.75f, Renk.Yazi);
            Metin("1.  my.telegram.org adresine girin, okulun Telegram numarasını yazın. Kod Telegram uygulamasına gelir.\n" +
                  "2.  \"API development tools\"a tıklayın.\n" +
                  "3.  App title: Sem Ajan, Short name: semajan yazıp \"Create application\"a basın.\n" +
                  "4.  Çıkan App api_id ve App api_hash değerlerini aşağıya yapıştırın.", ref y);
            var ac = new Buton("my.telegram.org'u aç", Ik.Ac, ButonTuru.Ikincil) { Location = new Point(0, y) };
            ac.Click += (s, e) => { try { Process.Start(new ProcessStartInfo("https://my.telegram.org/apps") { UseShellExecute = true }); } catch { } };
            govde.Controls.Add(ac); y += Tema.S(54);
            Metin("App api_id", ref y, 9f, Renk.Yazi2, 18);
            id = Kutu("ör. 1234567", ref y);
            Metin("App api_hash", ref y, 9f, Renk.Yazi2, 18);
            hash = Kutu("32 karakter", ref y);
        }

        // ------------------------------------------------------------------ 3. Giriş
        void TelefonAdimi(string apiId, string apiHash)
        {
            Giris tel = null, kod = null, sifre = null;
            string asama = "telefon";
            int y = 0;
            Adim("3 / 5 · Telegram'a giriş", "Kod gönder", null, AnahtarAdimi);
            Metin("Okulun Telegram hesabının telefon numarasını yazın. Telegram uygulamasına bir giriş kodu gelecek.", ref y);
            tel = Kutu("+90 5xx xxx xx xx", ref y, "+90 ");
            var kodE = Metin("Telegram'a gelen kod", ref y, 9f, Renk.Yazi2, 20); kodE.Visible = false;
            kod = Kutu("5 haneli kod", ref y); kod.Visible = false;
            var sifreE = Metin("İki adımlı doğrulama şifresi (Telegram'da açıksa)", ref y, 9f, Renk.Yazi2, 20); sifreE.Visible = false;
            sifre = Kutu("Şifre", ref y, "", true); sifre.Visible = false;
            Action devam = null;
            devam = () =>
            {
                var m = new Mesaj("RAPOR_GIRIS");
                if (asama == "telefon")
                {
                    var t = new string(tel.Text.Where(c => char.IsDigit(c) || c == '+').ToArray());
                    if (t.Length < 11) { Hata("Telefon numarasını +90 ile başlayarak yazın."); return; }
                    m["adim"] = "telefon"; m["api_id"] = apiId; m["api_hash"] = apiHash; m["deger"] = t;
                    Bekle("Telegram'a bağlanılıyor…");
                }
                else if (asama == "kod") { if (kod.Text.Trim().Length < 4) { Hata("Kodu yazın."); return; } m["adim"] = "kod"; m["deger"] = kod.Text.Trim(); Bekle("Kod doğrulanıyor…"); }
                else { if (sifre.Text == "") { Hata("Şifreyi yazın."); return; } m["adim"] = "sifre"; m["deger"] = sifre.Text; Bekle("Şifre doğrulanıyor…"); }
                Gonder(host, m, 60000, c =>
                {
                    var s = c["sonraki"];
                    if (s == "kod") { asama = "kod"; kodE.Visible = kod.Visible = true; kod.Focus(); ileri.Text = "Doğrula"; durum.Text = "Kod Telegram uygulamasına gönderildi (SMS değil)."; }
                    else if (s == "sifre") { asama = "sifre"; sifreE.Visible = sifre.Visible = true; sifre.Focus(); ileri.Text = "Doğrula"; durum.Text = "Bu hesapta iki adımlı doğrulama açık."; }
                    else { kaydet?.Invoke("Raporlar: Telegram'a giriş yapıldı (" + c["hesap"] + ")", 1); GrupAdimi(); }
                });
            };
            ileriIs = devam; ileri.Visible = true;
            tel.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) devam(); };
            kod.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) devam(); };
            sifre.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) devam(); };
        }

        // ------------------------------------------------------------------ 4. Grup
        void GrupAdimi()
        {
            long secili = 0; string seciliAd = "";
            Anahtar gecmis = null;
            Adim("4 / 5 · Telegram grubu", "İleri", () =>
            {
                if (secili == 0) { Hata("Raporların atıldığı grubu seçin."); return; }
                Bekle("Grup kaydediliyor…");
                Gonder(host, new Mesaj("RAPOR_GRUP") { ["id"] = secili.ToString(), ["ad"] = seciliAd, ["gecmis"] = gecmis.Acik ? "1" : "0" }, 60000, c =>
                {
                    kaydet?.Invoke("Raporlar: grup seçildi (" + seciliAd + ")" + (gecmis.Acik ? ", eski raporlar arşivleniyor" : ""), 1);
                    ErisimAdimi();
                });
            }, d != null && d.GirisVar && d.Acik ? (Action)Yonet : null);
            int y = 0;
            Metin("Raporların atıldığı grubu seçin.", ref y, 9.75f, Renk.Yazi);
            gecmis = new Anahtar("Gruptaki eski raporları da arşivle", "Gruba bugüne kadar atılmış raporlar da klasörlenir. Eskilere yalnız beğeni (okunamayana göz) tepkisi konur, yanıt yazılmaz.")
            { Width = govde.Width, Location = new Point(0, govde.Height - Tema.S(64)), Acik = d == null || !d.Acik, Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            govde.Controls.Add(gecmis);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, gecmis.Top - y - Tema.S(8)), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            Bekle("Gruplar alınıyor…");
            Gonder(host, new Mesaj("RAPOR_GRUPLAR"), 60000, c =>
            {
                durum.Text = "";
                var satirlar = new List<RaporSatiri>(); int yy = 0;
                foreach (var s0 in Encoding.UTF8.GetString(c.Veri).Split('\n').Where(x => x.Contains("|")))
                {
                    var p = s0.Split(new[] { '|' }, 3); long id; long.TryParse(p[0], out id);
                    var s = new RaporSatiri(p[2], p[1] != "0" ? p[1] + " üye" : "grup", "") { Ikon = Ik.Kisiler, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy) };
                    s.Click += (o, e) => { secili = id; seciliAd = p[2]; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); } };
                    if (d != null && d.Grup == p[2]) { s.Secili = true; secili = id; seciliAd = p[2]; }
                    satirlar.Add(s); kutu.Controls.Add(s); yy += Tema.S(56);
                }
                if (satirlar.Count == 0) Hata("Bu hesap hiçbir grupta değil. Hesabı rapor grubuna ekleyip tekrar deneyin.");
            });
        }

        // ------------------------------------------------------------------ 5. Erişim (Sem Raporlar penceresi)
        void ErisimAdimi()
        {
            var secimler = new List<(Pc p, UcluSecim s)>();
            bool ilkKurulum = ayarlar.RaporErisim.Count == 0;
            Adim("5 / 5 · Kimler açabilsin", "Bitir", () =>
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
            }, d != null && d.GirisVar && d.Acik ? (Action)Yonet : null);
            int y = 0;
            Metin("Seçilen bilgisayarların masaüstüne \"Raporlar\" kısayolu konur. Açılan pencerede yalnız raporlar vardır; Sem Ajan paneline erişilmez.", ref y);
            Metin("Görüntüle: arar, açar, kaydeder.   Yönet: ayrıca okunamayanları onaylar, düzeltir, kaldırır.", ref y, 9f, Renk.Yazi3);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0, sw = Tema.S(246);
            foreach (var p in pcler.OrderBy(p => string.Equals(p.Ad, host.Ad, StringComparison.OrdinalIgnoreCase) ? 0 : 1).ThenBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik))
            {
                string seviye;
                bool buHost = string.Equals(p.Ad, host.Ad, StringComparison.OrdinalIgnoreCase);
                if (ilkKurulum) seviye = buHost || p.SonDurum?["yonetici"] == "1" ? "yonet" : "";
                else ayarlar.RaporErisim.TryGetValue(p.Ad, out seviye);
                var ad = new RaporSatiri(p.Baslik, (buHost ? "rapor bilgisayarı" : p.SonDurum?["yonetici"] == "1" ? "yönetim paneli" : "") + (p.Acik ? "" : (buHost || p.SonDurum?["yonetici"] == "1" ? " · " : "") + "kapalı, açılınca uygulanır"), "")
                { Ikon = p.Ikon, Width = kutu.Width - Tema.S(30) - sw - Tema.S(8), Location = new Point(0, yy), Cursor = Cursors.Default };
                var sc = new UcluSecim("Yok", "Görüntüle", "Yönet") { Width = sw, Location = new Point(kutu.Width - Tema.S(30) - sw, yy + (ad.Height - Tema.S(32)) / 2), Secim = seviye == "yonet" ? 2 : seviye == "gor" ? 1 : 0 };
                kutu.Controls.Add(ad); kutu.Controls.Add(sc); secimler.Add((p, sc)); yy += ad.Height + Tema.S(2);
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
            Metin("Arşivin bir kopyası bu bilgisayarda da tutulur; gelen her rapor birkaç dakika içinde buraya da kopyalanır. Rapor bilgisayarı arızalanırsa arşiv buradan tek tıkla kurulur; güvenlik için Telegram oturumu kopyalanmaz, kurulunca Telegram'a yeniden giriş yapılır. Kopya gizli bir klasördedir, kullanıcı görmez.", ref y);
            var kutu = new Panel { Location = new Point(0, y), Size = new Size(govde.Width, govde.Height - y), AutoScroll = true, BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Kaydirmali(kutu);
            int yy = 0;
            void Ekle(string ad, string baslik, string alt, string ikon)
            {
                var s = new RaporSatiri(baslik, alt, "") { Ikon = ikon, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy), Secili = ad == secili };
                s.Click += (o, e) => { secili = ad; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); } durum.Text = ""; };
                satirlar.Add(s); kutu.Controls.Add(s); yy += s.Height + Tema.S(4);
            }
            Ekle("", "Yedek tutma", "Arşiv yalnız rapor bilgisayarında durur", Ik.Kapat);
            foreach (var p in pcler.Where(p => !string.Equals(p.Ad, host.Ad, StringComparison.OrdinalIgnoreCase)).OrderBy(p => Gruplar.Sira(p.Grup)).ThenBy(p => p.Baslik))
                Ekle(p.Ad, p.Baslik, p.Acik ? p.Ip : "kapalı · açılınca yedeklenir", p.Ikon);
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
                if (c["var"] == "1") { durum.ForeColor = Renk.YesilKoyu; durum.Text = y.Baslik + " bilgisayarında yedek var · son yedek " + RaporIstemci.KisaZaman(c["zaman"]); }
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
                    if (MK.Sor(this, secili.Baslik + " bilgisayarında arşiv var", secili.Baslik + " bilgisayarında " + hn + " raporluk eski bir arşiv duruyor. Taşınırsa " + host.Baslik + " bilgisayarındaki arşiv onun yerine geçer (eskisi ayrı bir klasörde saklanır).\n\nO eski arşivi kullanmak istiyorsanız \"Eski arşive geri dön\"ü seçin.", "Eski arşive geri dön") == true) { GeriDonAdimi(secili); return; }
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
                var s = new RaporSatiri(p.Baslik, uygun ? p.Ip : "Sem önce güncellenmeli", "") { Ikon = p.Ikon, Width = kutu.Width - Tema.S(30), Location = new Point(0, yy) };
                s.Click += (o, e) => { if (!uygun) return; secili = p; foreach (var x in satirlar) { x.Secili = x == s; x.Invalidate(); } };
                satirlar.Add(s); kutu.Controls.Add(s); yy += Tema.S(56);
            }
        }
    }

    /// <summary>Üç seçenekli bölmeli düğme (Yok / Görüntüle / Yönet).</summary>
    class UcluSecim : Control
    {
        readonly string[] secenek; int secim, uzerinde = -1;
        public event EventHandler Degisti;
        public int Secim { get => secim; set { secim = value; Invalidate(); } }
        public UcluSecim(params string[] secenek)
        {
            this.secenek = secenek;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent; Cursor = Cursors.Hand; Height = Tema.S(32);
        }
        int Bolum(int x) => Math.Max(0, Math.Min(secenek.Length - 1, x * secenek.Length / Math.Max(1, Width)));
        protected override void OnMouseMove(MouseEventArgs e) { var b = Bolum(e.X); if (b != uzerinde) { uzerinde = b; Invalidate(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { var b = Bolum(e.X); if (b != secim) { Secim = b; Degisti?.Invoke(this, EventArgs.Empty); } base.OnMouseDown(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            // Segmentli ile aynı görünüm: gri zemin, seçili bölme beyaz; "Yönet" seçiliyse vurgu rengiyle
            Tema.Doldur(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.Yaricap), Renk.Alan);
            float w = (Width - Tema.S(4)) / (float)secenek.Length;
            for (int i = 0; i < secenek.Length; i++)
            {
                var h = new RectangleF(Tema.S(2) + i * w, Tema.S(2), w, Height - Tema.S(4));
                bool vurgu = i == secim && i == secenek.Length - 1 && secenek.Length == 3;
                if (i == secim)
                {
                    Tema.Doldur(g, new RectangleF(h.X, h.Y + 1, h.Width, h.Height), Tema.S(5), Color.FromArgb(22, 0, 0, 0));
                    Tema.Doldur(g, h, Tema.S(5), vurgu ? Renk.Mavi : Renk.Yuzey);
                }
                else if (i == uzerinde) Tema.Doldur(g, h, Tema.S(5), Renk.HoverSaydam);
                var yaziRenk = vurgu ? Color.White : i == secim ? Renk.Yazi : Renk.Yazi2;
                Tema.YaziCiz(g, secenek[i], i == secim ? Tema.YaziKalin(Tema.Pt.Ikincil) : Tema.Yazi(Tema.Pt.Ikincil), yaziRenk, h, StringAlignment.Center);
            }
        }
    }
}
