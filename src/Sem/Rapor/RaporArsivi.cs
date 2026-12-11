using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Sem.Ajan;
using Sem.Ortak;

namespace Sem.Rapor
{
    /// <summary>Arşivdeki ya da kontrol bekleyen bir rapor.</summary>
    public class RaporKayit
    {
        public string Id = "", Durum = "";       // guncel | eski | kontrol | yok
        public string Tur = "", AltTur = "", Ad = "", Tc = "", No = "";
        public string Tarih = "", Bitis = "";     // yyyy-MM-dd
        public bool Surekli;
        public string Dosya = "";                 // arşiv köküne göre (ÇÖZGER\Ad - tarih.pdf)
        public string Hash = "", Eklendi = "", Gonderen = "", Neden = "", Metin = "";
        public int Mesaj; public bool Canli;      // Telegram mesajı; canlı (kurulumdan sonra gelen) ise gruba yanıt yazılır
        public bool Foto;                         // fotoğraftan yapıldı (aynı raporun PDF'i gelirse onunla değiştirilir)
    }

    public class RaporAyar
    {
        public bool Acik;
        public int ApiId; public string ApiHash = "";
        public long GrupId; public string GrupAd = "";
        public int SonMesaj; public bool GecmisBitti;
        public string Klasor = "", Hesap = "";
        public string Izinler = "";              // "MUCAHIT=yonet;IDARE=gor" (Raporlar penceresi; panel her zaman tam yetkili)
        public string YedekIp = "", YedekAd = ""; // ikinci kopyanın tutulduğu bilgisayar
        public string SonYedek = "";             // son başarılı eşitleme (yyyy-MM-dd HH:mm)
    }

    /// <summary>
    /// Rapor arşivi motoru (seçilen ana bilgisayarda, Sem hizmetinin içinde):
    /// Telegram grubundaki PDF ve fotoğrafları alır, ÇÖZGER / RAM olarak ayırıp "Sem Raporlar" klasörüne koyar,
    /// emin olamadıklarını panelde onaya bırakır, silinen dosyaları yedekten geri getirir, klasörü ağda salt okunur paylaşır.
    /// </summary>
    public static class RaporArsivi
    {
        public static string Veri => Path.Combine(AjanAyar.Klasor, "rapor");
        static string AyarDosya => Path.Combine(Veri, "ayar.json");
        static string DizinDosya => Path.Combine(Veri, "dizin.json");
        static string OlayDosya => Path.Combine(Veri, "olaylar.txt");
        static string Oturum => Path.Combine(Veri, "tg.session");
        static string Yedek => Path.Combine(Veri, "yedek");
        static string Bekleyen => Path.Combine(Veri, "bekleyen");
        static string Silinen => Path.Combine(Veri, "silinen");
        /// <summary>Yedek bilgisayarında: rapor bilgisayarının veri klasörünün kopyası (dizin, yedek PDF'ler, oturum).</summary>
        public static string YedekKopya => Path.Combine(AjanAyar.Klasor, "rapor-yedek");
        public const string PaylasimAdi = "Raporlar";
        public static string KisayolDosya => Path.Combine(AjanAyar.Klasor, "rapor-kisayol.txt");

        static readonly object kilit = new object();
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static RaporAyar ayar;
        static List<RaporKayit> dizin;
        static readonly List<string> olaylar = new List<string>();

        // Durum (panelde canlı gösterilir)
        static volatile string asama = "", hata = "", girisAdimi = "";
        static volatile int ilerleme, toplam, atlanan;
        static volatile bool bagli;
        static DateTime sonKontrol = DateTime.MinValue;
        static DateTime sonYedekDeneme = DateTime.MinValue; static volatile bool yedekIste; static volatile string yedekHata = "";

        static Thread is_; static volatile bool calisiyor; static int nesil;
        static readonly AutoResetEvent uyandir = new AutoResetEvent(false);
        static RaporTelegram tg, kurulumTg;
        static readonly SemaphoreSlim tgKilit = new SemaphoreSlim(1, 1);

        public static bool Acik { get { Yukle(); return ayar.Acik; } }

        // ================================================================== Başlatma
        static void Yukle()
        {
            lock (kilit)
            {
                if (ayar != null) return;
                Directory.CreateDirectory(Veri);
                ayar = Oku<RaporAyar>(AyarDosya) ?? new RaporAyar();
                dizin = Oku<List<RaporKayit>>(DizinDosya) ?? new List<RaporKayit>();
                try { if (File.Exists(OlayDosya)) olaylar.AddRange(File.ReadAllLines(OlayDosya, Encoding.UTF8).Reverse().Take(200).Reverse()); } catch { }
            }
        }

        static T Oku<T>(string yol) where T : class
        {
            foreach (var y in new[] { yol, yol + ".yedek" })
                try { if (File.Exists(y)) { var v = Json.Deserialize<T>(File.ReadAllText(y, Encoding.UTF8)); if (v != null) return v; } } catch { }
            return null;
        }

        /// <summary>Yarım kalmayacak şekilde yazar (önce geçici dosya, eskisi .yedek olarak kalır).</summary>
        static void Yaz(string yol, object v)
        {
            var gecici = yol + ".tmp";
            File.WriteAllText(gecici, Json.Serialize(v), new UTF8Encoding(false));
            if (File.Exists(yol)) File.Replace(gecici, yol, yol + ".yedek", true);
            else File.Move(gecici, yol);
        }

        static void AyarKaydet() { lock (kilit) Yaz(AyarDosya, ayar); }
        static void DizinKaydet() { lock (kilit) Yaz(DizinDosya, dizin); }

        /// <summary>Hizmet açılınca: rapor bilgisayarıysa motoru başlatır.</summary>
        public static void Baslat()
        {
            Yukle();
            try { VeriKlasorunuKoru(); } catch (Exception e) { Gunluk("Klasör izni: " + e.Message); }
            if (ayar.Acik && ayar.GrupId != 0) MotoruBaslat();
        }

        public static void Durdur() { calisiyor = false; uyandir.Set(); }

        static void MotoruBaslat()
        {
            if (is_ != null && is_.IsAlive)
            {
                if (calisiyor) { uyandir.Set(); return; }
                uyandir.Set(); is_.Join(15000); // durdurulmuştu: eskisi bitsin
            }
            calisiyor = true;
            int bu = Interlocked.Increment(ref nesil); // eski döngü hâlâ sürüyorsa kendi turunu bitirip çıkar
            is_ = new Thread(() => Dongu(bu)) { IsBackground = true, Name = "Rapor arşivi", Priority = ThreadPriority.BelowNormal };
            is_.Start();
        }

        // ================================================================== Ana döngü
        static void Dongu(int bu)
        {
            DateTime sonDenetim = DateTime.MinValue;
            while (calisiyor && bu == nesil)
            {
                try
                {
                    Calistir(async () =>
                    {
                        await tgKilit.WaitAsync();
                        try
                        {
                            if (tg == null)
                            {
                                asama = "Telegram'a bağlanıyor"; bagli = false;
                                tg = new RaporTelegram(Oturum, ayar.ApiId, ayar.ApiHash);
                                if (!await tg.Baglan()) { tg.Dispose(); tg = null; throw new GirisGerekli(); }
                                ayar.GrupAd = await tg.GrupSec(ayar.GrupId);
                                if (tg.Hesap != "") ayar.Hesap = tg.Hesap;
                                AyarKaydet();
                                bagli = true; hata = "";
                            }
                            if (!ayar.GecmisBitti) await GecmisiTara();
                            await YenileriAl();
                            sonKontrol = DateTime.Now; hata = "";
                        }
                        finally { tgKilit.Release(); asama = ""; ilerleme = toplam = 0; }
                    });
                }
                catch (GirisGerekli)
                {
                    bagli = false;
                    hata = "Telegram oturumu kapanmış. Panelde Raporlar > Ayarlar'dan yeniden giriş yapın.";
                    uyandir.WaitOne(TimeSpan.FromMinutes(10)); continue;
                }
                catch (Exception e)
                {
                    bagli = false; hata = "Telegram'a ulaşılamadı: " + Kisa(e);
                    Gunluk("Rapor döngüsü: " + e);
                    try { tg?.Dispose(); } catch { }
                    tg = null;
                }
                if ((DateTime.Now - sonDenetim).TotalMinutes >= 5)
                {
                    sonDenetim = DateTime.Now;
                    try { ArsiviDenetle(); } catch (Exception e) { Gunluk("Arşiv denetimi: " + e.Message); }
                    try { PaylasimiKur(); } catch (Exception e) { Gunluk("Paylaşım: " + e.Message); }
                }
                if (yedekIste || (DateTime.Now - sonYedekDeneme).TotalMinutes >= 10)
                {
                    yedekIste = false; sonYedekDeneme = DateTime.Now;
                    try { Yedekle(); } catch (Exception e) { yedekHata = Kisa(e); Gunluk("Yedek: " + e.Message); }
                }
                uyandir.WaitOne(TimeSpan.FromSeconds(hata == "" ? 60 : 120)); // dakikada bir (Müdür/Mücahit PC yorulmasın)
            }
            try { tg?.Dispose(); } catch { }
            tg = null; bagli = false;
        }

        class GirisGerekli : Exception { }

        static void Calistir(Func<Task> f) => Task.Run(f).GetAwaiter().GetResult();
        static T Calistir<T>(Func<Task<T>> f) => Task.Run(f).GetAwaiter().GetResult();
        static string Kisa(Exception e) { while (e is AggregateException && e.InnerException != null) e = e.InnerException; return e.Message; }

        static async Task GecmisiTara()
        {
            asama = "Gruptaki eski mesajlar taranıyor"; ilerleme = 0; toplam = 0;
            var (l, enBuyuk) = await tg.Mesajlar(0, n => ilerleme = n);
            Olay("Gruptaki eski mesajlar tarandı: " + Paketle(l).Count + " dosya bulundu", 0);
            await Isle(l, false);
            ayar.SonMesaj = Math.Max(ayar.SonMesaj, enBuyuk); ayar.GecmisBitti = true; AyarKaydet();
            int n2; lock (kilit) n2 = dizin.Count(k => k.Durum == "guncel" || k.Durum == "eski");
            Olay("Eski raporlar arşivlendi (arşivde " + n2 + " rapor)", 1);
        }

        static async Task YenileriAl()
        {
            var (l, enBuyuk) = await tg.Mesajlar(ayar.SonMesaj);
            if (l.Count == 0) { if (enBuyuk > ayar.SonMesaj) { ayar.SonMesaj = enBuyuk; AyarKaydet(); } return; }
            // Albümün fotoğrafları birkaç saniyede gelir: yeni başlamış albümü bir sonraki turda al
            var yeniAlbum = l.Where(o => o.Grup != 0 && (DateTime.Now - o.Tarih).TotalSeconds < 20).Select(o => o.Grup).ToHashSet();
            int sinir = yeniAlbum.Count > 0 ? l.Where(o => yeniAlbum.Contains(o.Grup)).Min(o => o.Id) - 1 : enBuyuk;
            await Isle(l.Where(o => o.Id <= sinir).ToList(), true);
            ayar.SonMesaj = Math.Max(ayar.SonMesaj, sinir); AyarKaydet();
        }

        /// <summary>Aynı albümdeki fotoğrafları bir araya toplar; PDF'ler tek tek.</summary>
        static List<List<TgOge>> Paketle(List<TgOge> l)
        {
            var p = new List<List<TgOge>>();
            foreach (var o in l)
            {
                var son = p.LastOrDefault();
                if (o.Resim && o.Grup != 0 && son != null && son[0].Resim && son[0].Grup == o.Grup) son.Add(o);
                else p.Add(new List<TgOge> { o });
            }
            return p;
        }

        static async Task Isle(List<TgOge> l, bool canli)
        {
            // "rapor ad soyad" sorguları: yalnız yeni mesajlarda cevaplanır (geçmişteki eski sorgulara değil)
            foreach (var q in l.Where(o => o.Sorgu != null))
                if (canli) try { await SorguYanitla(q); } catch (Exception e) { Gunluk("Sorgu: " + e.Message); }
            l = l.Where(o => o.Sorgu == null).ToList();
            var paketler = Paketle(l);
            toplam = paketler.Count; ilerleme = 0;
            foreach (var p in paketler)
            {
                if (!calisiyor) return;
                ilerleme++;
                // Yarıda kalan geçmiş taraması yeniden başlarsa işlenmiş mesajlar tekrar indirilmez
                bool islendi; lock (kilit) islendi = dizin.Any(k => k.Mesaj == p[0].Id && k.Mesaj != 0);
                if (islendi) continue;
                asama = "Raporlar okunuyor";
                try { await PaketIsle(p, canli); }
                catch (Exception e)
                {
                    Gunluk("Rapor işlenemedi (mesaj " + p[0].Id + "): " + e);
                    Olay("Bir dosya işlenemedi (" + Kisa(e) + ")", 2);
                }
            }
        }

        // ================================================================== Bir dosyayı işleme
        static async Task PaketIsle(List<TgOge> p, bool canli)
        {
            var ilk = p[0];
            byte[] pdf; string metin = ""; string ocrHata = "";
            var hamlar = new List<byte[]>();
            foreach (var o in p) hamlar.Add(await tg.Indir(o));
            string hash = Ozet(hamlar);
            RaporKayit ayni;
            lock (kilit)
            {
                ayni = dizin.FirstOrDefault(k => k.Hash == hash);
                // Panelden kaldırılan rapor yeniden atıldıysa tekrar arşivlenir
                if (ayni != null && ayni.Durum == "yok" && ayni.Neden == "panelden kaldırıldı") { dizin.Remove(ayni); ayni = null; }
            }
            if (ayni != null)
            {
                if (canli && ayni.Durum != "yok")
                {
                    await tg.Tepki(ilk.Id, "👍");
                    await tg.Yanitla(ilk.Id, "Bu rapor zaten arşivde: " + Etiket(ayni));
                }
                return;
            }

            if (ilk.Pdf)
            {
                pdf = hamlar[0];
                try { var (m, _) = await RaporMetin.PdfOku(pdf); metin = m; }
                catch (Exception e) { ocrHata = "PDF okunamadı: " + Kisa(e); }
            }
            else
            {
                pdf = RaporMetin.ResimlerdenPdf(hamlar);
                var sb = new StringBuilder();
                foreach (var h in hamlar)
                    try { sb.AppendLine(await RaporMetin.EnIyiOcr(h)); }
                    catch (Exception e) { ocrHata = "Fotoğraf okunamadı: " + Kisa(e); }
                metin = sb.ToString();
            }

            var b = RaporOkuyucu.Coz(metin);
            Tamamla(b);
            // Rapor olmayan dosyalar (etkinlik fotoğrafı, duyuru PDF'i) sessizce atlanır; tekrar okunmasın diye özeti tutulur
            if (!b.RaporaBenziyor && ocrHata == "")
            {
                lock (kilit) dizin.Add(new RaporKayit { Id = YeniId(), Durum = "yok", Hash = hash, Neden = "rapor değil", Mesaj = ilk.Id, Eklendi = Simdi() });
                DizinKaydet(); atlanan++;
                return;
            }

            var k = new RaporKayit
            {
                Id = YeniId(), Tur = b.Tur, AltTur = b.AltTur, Ad = b.Ad, Tc = b.TcGecerli ? b.Tc : "", No = b.RaporNo,
                Tarih = b.RaporTarihi?.ToString("yyyy-MM-dd") ?? "", Bitis = b.Bitis?.ToString("yyyy-MM-dd") ?? "", Surekli = b.Surekli,
                Hash = hash, Eklendi = Simdi(), Gonderen = ilk.Gonderen, Mesaj = ilk.Id, Canli = canli, Foto = !ilk.Pdf,
            };
            if (b.Emin && ocrHata == "")
            {
                // Aynı rapor (aynı öğrenci, tür, rapor tarihi) daha önce geldiyse: fotoğrafı PDF'iyle değiştir, yoksa tekrar kaydetme
                var (onceki, kontroller) = AyniRapor(k);
                if (onceki != null && !(onceki.Foto && !k.Foto))
                {
                    lock (kilit) dizin.Add(new RaporKayit { Id = YeniId(), Durum = "yok", Hash = hash, Neden = "aynı rapor zaten arşivde", Mesaj = ilk.Id, Eklendi = Simdi() });
                    DizinKaydet();
                    if (canli) { await tg.Tepki(ilk.Id, "👍"); await tg.Yanitla(ilk.Id, "Bu rapor zaten arşivde: " + Etiket(onceki)); }
                    else await EskiyeTepki(ilk.Id, "👍");
                    return;
                }
                if (onceki != null) FotoyuKaldir(onceki, k);
                foreach (var x in kontroller) FotoyuKaldir(x, k);
                Arsivle(k, pdf);
                bool degisti = onceki != null || kontroller.Count > 0;
                Olay((degisti ? "Fotoğrafın yerine PDF'i konuldu: " : "Arşivlendi: ") + Etiket(k), 1);
                if (canli) { await tg.Tepki(ilk.Id, "👍"); await tg.Yanitla(ilk.Id, "✅ Arşivlendi: " + Etiket(k) + (degisti ? " (önceki fotoğrafın yerine bu PDF konuldu)" : "")); }
                else await EskiyeTepki(ilk.Id, "👍");
                // Kontrolde bekleyen fotoğrafın 👀'ü 👍 olur
                foreach (var x in kontroller.Where(x => x.Mesaj > 0)) { await tg.Tepki(x.Mesaj, "👍"); await Task.Delay(500); }
            }
            else
            {
                k.Durum = "kontrol";
                k.Neden = ocrHata != "" ? ocrHata : b.Eksik;
                k.Metin = metin.Length > 4000 ? metin.Substring(0, 4000) : metin;
                k.Dosya = k.Id + ".pdf";
                Directory.CreateDirectory(Bekleyen);
                File.WriteAllBytes(Path.Combine(Bekleyen, k.Dosya), pdf);
                lock (kilit) dizin.Add(k);
                DizinKaydet();
                Olay("Kontrol bekliyor: " + (k.Ad != "" ? k.Ad : ilk.DosyaAdi != "" ? ilk.DosyaAdi : "fotoğraf") + " (" + k.Neden + ")", 2);
                if (canli) await tg.Tepki(ilk.Id, "👀");
                else await EskiyeTepki(ilk.Id, "👀");
            }
        }

        /// <summary>Eski (geçmişten alınan) rapora yalnız tepki: yanıt yazılmaz. Telegram'ın sınırına takılmamak için aralıklı.</summary>
        static async Task EskiyeTepki(int mesaj, string emoji)
        {
            await tg.Tepki(mesaj, emoji);
            await Task.Delay(1500);
        }

        /// <summary>
        /// Aynı rapor daha önce gelmiş mi: arşivde aynı TC + tür + rapor tarihi; ayrıca aynı öğrencinin kontrol bekleyen
        /// fotoğrafları (TC'si ya da adı tutan, tarihi aynı ya da okunamamış).
        /// </summary>
        static (RaporKayit onceki, List<RaporKayit> kontroller) AyniRapor(RaporKayit k)
        {
            lock (kilit)
            {
                var onceki = k.Tarih == "" ? null : dizin.FirstOrDefault(x => (x.Durum == "guncel" || x.Durum == "eski") && x.Tc == k.Tc && x.Tur == k.Tur && x.Tarih == k.Tarih);
                var kontroller = k.Foto ? new List<RaporKayit>() : dizin.Where(x => x.Durum == "kontrol" && x.Foto && (x.Tur == "" || x.Tur == k.Tur)
                    && ((x.Tc != "" && x.Tc == k.Tc) || (x.Ad != "" && RaporOkuyucu.Katla(x.Ad) == RaporOkuyucu.Katla(k.Ad)))
                    && (x.Tarih == "" || x.Tarih == k.Tarih)).ToList();
                return (onceki, kontroller);
            }
        }

        /// <summary>Fotoğraftan yapılmış kaydı, aynı raporun PDF'i geldiği için kaldırır (dosya silinenlere kopyalanır).</summary>
        static void FotoyuKaldir(RaporKayit x, RaporKayit yeni)
        {
            lock (kilit)
            {
                var kaynak = x.Durum == "kontrol" ? Path.Combine(Bekleyen, x.Dosya) : Path.Combine(Kok(), x.Dosya);
                try
                {
                    Directory.CreateDirectory(Silinen);
                    if (File.Exists(kaynak)) { File.Copy(kaynak, Path.Combine(Silinen, DateTime.Now.ToString("yyyyMMdd-HHmm") + " " + Path.GetFileName(kaynak)), true); File.Delete(kaynak); }
                }
                catch (Exception e) { Gunluk("Fotoğraf kaldırılamadı: " + e.Message); }
                x.Durum = "yok"; x.Neden = "PDF'i geldi";
                DizinKaydet();
            }
        }

        // ------------------------------------------------------------------ Gruptan sorgu
        /// <summary>
        /// "rapor osman kaya" / "rapor 31997196308": öğrencinin en son RAM ve ÇÖZGER raporu PDF olarak gruba yanıtlanır.
        /// Grup üyeleri raporları zaten görüyor; cevap yalnız bu gruba gider.
        /// </summary>
        static async Task SorguYanitla(TgOge q)
        {
            var aranan = RaporOkuyucu.Katla(q.Sorgu.ToUpper(new System.Globalization.CultureInfo("tr-TR")));
            if (aranan.Length < 3) return;
            List<RaporKayit> l; lock (kilit) l = dizin.Where(k => k.Durum == "guncel" || k.Durum == "eski").ToList();
            bool rakam = aranan.All(char.IsDigit);
            var uyan = l.Where(k => rakam ? k.Tc == aranan || k.No == aranan
                : RaporOkuyucu.Katla(k.Ad.ToUpper(new System.Globalization.CultureInfo("tr-TR"))).Contains(aranan)).ToList();
            var ogrenciler = uyan.GroupBy(k => k.Tc).ToList();
            // Bulunamadıysa yazı değil 🤷 tepkisi: "rapor geldi mi?" gibi sohbetler cevapla doldurulmasın
            if (ogrenciler.Count == 0) { await tg.Tepki(q.Id, "🤷"); return; }
            Olay("Gruptan sorgu: \"" + q.Sorgu + "\" (" + (q.Gonderen != "" ? q.Gonderen : "?") + ")", 0);
            if (ogrenciler.Count > 3)
            {
                var adlar = ogrenciler.Select(g => g.First().Ad).Distinct().OrderBy(x => x).Take(8);
                await tg.Yanitla(q.Id, "🔍 " + ogrenciler.Count + " öğrenci bulundu: " + string.Join(", ", adlar) + (ogrenciler.Count > 8 ? "…" : "") + "\nAd soyadı tam yazın.");
                return;
            }
            foreach (var g in ogrenciler)
                foreach (var tur in new[] { "RAM", "ÇÖZGER" })
                {
                    var son = g.Where(k => k.Tur == tur).OrderByDescending(k => k.Tarih).ThenByDescending(k => k.Eklendi).FirstOrDefault();
                    if (son == null) continue;
                    var c = DosyaVer(son.Id);
                    if (!c.Tamam) continue;
                    await tg.DosyaGonder(q.Id, c["ad"], c.Veri, son.Ad + " · " + son.Tur + (son.Tarih != "" ? " · rapor " + TarihTr(son.Tarih) : "") +
                        (son.Surekli ? " · süresiz" : son.Bitis != "" ? " · bitiş " + TarihTr(son.Bitis) : "") + (son.Tur == "RAM" && son.No != "" ? " · no " + son.No : ""));
                    await Task.Delay(700);
                }
        }

        /// <summary>Eksikleri arşivdeki öğrencilerden tamamlar: TC biliniyorsa ad, ad tek bir öğrenciye uyuyorsa TC.</summary>
        static void Tamamla(RaporBilgi b)
        {
            List<RaporKayit> l; lock (kilit) l = dizin.Where(k => k.Tc != "" && (k.Durum == "guncel" || k.Durum == "eski")).ToList();
            if (b.TcGecerli)
            {
                var bilinen = l.FirstOrDefault(k => k.Tc == b.Tc);
                if (bilinen != null) b.Ad = bilinen.Ad; // aynı öğrenci hep aynı yazımla
                return;
            }
            if (b.Ad == "") return;
            var uyan = l.Where(k => RaporOkuyucu.Katla(k.Ad) == RaporOkuyucu.Katla(b.Ad)).Select(k => k.Tc).Distinct().ToList();
            if (uyan.Count == 1) { b.Tc = uyan[0]; b.TcGecerli = true; b.Ad = l.First(k => k.Tc == uyan[0]).Ad; }
        }

        // ================================================================== Arşive koyma
        /// <summary>Raporu ÇÖZGER / RAM klasörüne koyar; aynı öğrencinin daha eski raporu Eski klasörüne geçer.</summary>
        static void Arsivle(RaporKayit k, byte[] pdf)
        {
            lock (kilit)
            {
                var kok = Kok();
                Directory.CreateDirectory(Yedek);
                var yedek = Path.Combine(Yedek, k.Hash + ".pdf");
                if (!File.Exists(yedek)) File.WriteAllBytes(yedek, pdf);

                // Aynı öğrencinin aynı türdeki güncel raporları (RAM'de alt tür ayrı: destek eğitim / eğitim ortamı)
                var ayni = dizin.Where(x => x.Durum == "guncel" && x.Tc == k.Tc && x.Tur == k.Tur && (k.Tur != "RAM" || x.AltTur == k.AltTur)).ToList();
                bool dahaYeniVar = ayni.Any(x => string.CompareOrdinal(x.Tarih, k.Tarih) > 0);
                k.Durum = dahaYeniVar ? "eski" : "guncel";
                if (!dahaYeniVar)
                    foreach (var x in ayni) { x.Durum = "eski"; Tasi(x, kok); }
                k.Dosya = YolBul(k);
                var tam = Path.Combine(kok, k.Dosya);
                Directory.CreateDirectory(Path.GetDirectoryName(tam));
                File.WriteAllBytes(tam, pdf);
                if (!dizin.Contains(k)) dizin.Add(k);
                DizinKaydet();
            }
            yedekIste = true; // yeni rapor: tur bitince yedek bilgisayarına da kopyalanır
        }

        static void Tasi(RaporKayit x, string kok)
        {
            var eski = Path.Combine(kok, x.Dosya);
            x.Dosya = YolBul(x);
            var yeni = Path.Combine(kok, x.Dosya);
            Directory.CreateDirectory(Path.GetDirectoryName(yeni));
            try { if (File.Exists(eski)) File.Move(eski, yeni); } catch (Exception e) { Gunluk("Eskiye taşınamadı: " + e.Message); }
        }

        /// <summary>"ÇÖZGER\Zehra Özsoy - 2026-06-02.pdf", "Eski\RAM\Yunus Emre Kılıç (Destek Eğitim) - 2025-12-04.pdf"</summary>
        static string YolBul(RaporKayit k)
        {
            var ad = k.Ad;
            // Aynı adlı iki farklı öğrenci karışmasın: TC'nin son 4 hanesi eklenir
            if (dizin.Any(x => x != k && x.Tc != k.Tc && x.Tc != "" && RaporOkuyucu.Katla(x.Ad) == RaporOkuyucu.Katla(k.Ad) && x.Durum != "yok"))
                ad += " " + (k.Tc.Length == 11 ? k.Tc.Substring(7) : "");
            // "Ad Soyad (RAM) - 04.12.2026.pdf" (Osman: alt tür yerine RAM / ÇÖZGER, tarih gün.ay.yıl)
            var ad2 = Temiz(ad) + " (" + k.Tur + ") - " + TarihTr(k.Tarih != "" ? k.Tarih : k.Eklendi.Substring(0, 10));
            var klasor = k.Durum == "eski" ? Path.Combine("Eski", k.Tur) : k.Tur;
            var yol = Path.Combine(klasor, ad2 + ".pdf");
            for (int i = 2; dizin.Any(x => x != k && x.Dosya.Equals(yol, StringComparison.OrdinalIgnoreCase) && x.Durum != "yok" && x.Durum != "kontrol"); i++)
                yol = Path.Combine(klasor, ad2 + " (" + i + ").pdf");
            return yol;
        }

        static string Temiz(string s) => new string(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray()).Trim();

        public static string Kok()
        {
            if (string.IsNullOrEmpty(ayar.Klasor)) { ayar.Klasor = VarsayilanKok(); AyarKaydet(); }
            Directory.CreateDirectory(ayar.Klasor);
            foreach (var a in new[] { "ÇÖZGER", "RAM", "Eski" }) Directory.CreateDirectory(Path.Combine(ayar.Klasor, a));
            return ayar.Klasor;
        }

        /// <summary>Sistem dışında yeterli boş yeri olan sabit disk varsa (D:) orası, yoksa C:.</summary>
        static string VarsayilanKok()
        {
            var sistem = Path.GetPathRoot(Environment.SystemDirectory);
            try
            {
                var d = DriveInfo.GetDrives().Where(x => x.DriveType == DriveType.Fixed && x.IsReady && !x.Name.Equals(sistem, StringComparison.OrdinalIgnoreCase) && x.AvailableFreeSpace > 5L * 1024 * 1024 * 1024)
                    .OrderByDescending(x => x.AvailableFreeSpace).FirstOrDefault();
                if (d != null) return Path.Combine(d.Name, "Sem Raporlar");
            }
            catch { }
            return Path.Combine(sistem, "Sem Raporlar");
        }

        // ================================================================== Koruma: yedekten geri getirme, paylaşım
        /// <summary>Arşivden silinen ya da yeri değişen dosyaları gizli yedekten geri koyar.</summary>
        static void ArsiviDenetle()
        {
            int geri = 0; var adlar = new List<string>();
            lock (kilit)
            {
                var kok = Kok();
                foreach (var k in dizin.Where(x => x.Durum == "guncel" || x.Durum == "eski"))
                {
                    var tam = Path.Combine(kok, k.Dosya);
                    if (File.Exists(tam)) continue;
                    var y = Path.Combine(Yedek, k.Hash + ".pdf");
                    if (!File.Exists(y)) continue;
                    Directory.CreateDirectory(Path.GetDirectoryName(tam));
                    File.Copy(y, tam); geri++; adlar.Add(k.Ad);
                }
            }
            if (geri > 0) Olay(geri + " rapor silinmiş ya da taşınmıştı, yedekten geri getirildi: " + string.Join(", ", adlar.Distinct().Take(5)) + (adlar.Count > 5 ? "…" : ""), 2);
        }

        static string sonPaylasim = "";
        /// <summary>Arşiv klasörü ağda "Raporlar" adıyla salt okunur paylaşılır (Herkes: okuma).</summary>
        static void PaylasimiKur()
        {
            var kok = Kok();
            var herkes = new SecurityIdentifier(WellKnownSidType.WorldSid, null);
            var di = new DirectoryInfo(kok);
            var acl = di.GetAccessControl();
            if (!acl.GetAccessRules(true, false, typeof(SecurityIdentifier)).Cast<FileSystemAccessRule>().Any(r => r.IdentityReference == herkes && r.AccessControlType == AccessControlType.Allow))
            {
                acl.AddAccessRule(new FileSystemAccessRule(herkes, FileSystemRights.ReadAndExecute, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
                di.SetAccessControl(acl);
            }
            string mevcut = null;
            using (var s = new System.Management.ManagementObjectSearcher("SELECT Path FROM Win32_Share WHERE Name='" + PaylasimAdi + "'"))
                foreach (System.Management.ManagementObject m in s.Get()) mevcut = m["Path"] as string;
            if (mevcut != null && mevcut.TrimEnd('\\').Equals(kok.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) { sonPaylasim = "tamam"; return; }
            if (mevcut != null) Komut("net", "share " + PaylasimAdi + " /delete /y");
            var ad = herkes.Translate(typeof(NTAccount)).Value; // "Everyone" / "Herkes"
            var (kod, cikti) = Komut("net", "share " + PaylasimAdi + "=\"" + kok.TrimEnd('\\') + "\" /GRANT:\"" + ad + "\",READ /REMARK:\"Sem rapor arsivi (salt okunur)\"");
            sonPaylasim = kod == 0 ? "tamam" : "hata: " + cikti.Trim();
            if (kod == 0) Olay("Arşiv ağda paylaşıldı: \\\\" + Environment.MachineName + "\\" + PaylasimAdi + " (salt okunur)", 1);
            else Gunluk("net share: " + cikti);
        }

        static (int, string) Komut(string exe, string arg)
        {
            var psi = new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                var o = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
                p.WaitForExit(20000);
                return (p.ExitCode, o);
            }
        }

        /// <summary>Oturum dosyası ve yedekler: yalnız SYSTEM ve Yöneticiler (paylaşılmaz, kullanıcılar göremez).</summary>
        static void VeriKlasorunuKoru() => KlasoruKoru(Veri);

        /// <summary>Klasöre yalnız SYSTEM ve yöneticiler erişir (Telegram oturumu, öğrenci verisi).</summary>
        static void KlasoruKoru(string yol)
        {
            var di = new DirectoryInfo(yol);
            var acl = new DirectorySecurity();
            acl.SetAccessRuleProtection(true, false);
            foreach (var sid in new[] { WellKnownSidType.LocalSystemSid, WellKnownSidType.BuiltinAdministratorsSid })
                acl.AddAccessRule(new FileSystemAccessRule(new SecurityIdentifier(sid, null), FileSystemRights.FullControl, InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit, PropagationFlags.None, AccessControlType.Allow));
            di.SetAccessControl(acl);
        }

        // ================================================================== Masaüstü kısayolu (her bilgisayarda)
        public static string IzinMetni() { try { Yukle(); return ayar.Acik ? (ayar.Izinler ?? "") : ""; } catch { return ""; } }

        /// <summary>Panelin eşitlemesi için: "yedek adı|ip" (rapor bilgisayarı değilse boş).</summary>
        public static string YedekMetni() { try { Yukle(); return ayar.Acik && !string.IsNullOrEmpty(ayar.YedekAd) ? ayar.YedekAd + "|" + ayar.YedekIp : ""; } catch { return ""; } }

        public static string KisayolHedef() { try { return File.Exists(KisayolDosya) ? File.ReadAllText(KisayolDosya).Trim() : ""; } catch { return ""; } }

        /// <summary>
        /// Ortak masaüstüne "Raporlar" kısayolu koyar (Sem.exe /raporlar). hedef: "rapor bilgisayarının ip|adı|seviye"; boşsa kaldırır.
        /// </summary>
        public static void Kisayol(string hedef)
        {
            var lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Raporlar.lnk");
            if (string.IsNullOrWhiteSpace(hedef)) { try { File.Delete(lnk); } catch { } try { File.Delete(KisayolDosya); } catch { } return; }
            bool vardi = File.Exists(lnk) && KisayolHedef() != "";
            File.WriteAllText(KisayolDosya, hedef);
            if (!vardi)
            {
                try { File.Delete(lnk); } catch { }
                Kurulum.KisayolOlustur(lnk, AjanAyar.KurulumExe, "/raporlar", "ÇÖZGER ve RAM raporları");
            }
        }

        /// <summary>Bu bilgisayardaki Raporlar penceresinin bağlanacağı rapor bilgisayarı (ip, ad).</summary>
        public static (string ip, string ad) Hedef()
        {
            var p = KisayolHedef().Split('|');
            return p.Length >= 2 ? (p[0], p[1]) : ("", "");
        }

        // ================================================================== Olaylar ve özet
        public static void Gunluk(string s) => Ajan.Gunluk.Yaz("[Rapor] " + s);

        static void Olay(string metin, int tur)
        {
            var s = Simdi() + "|" + tur + "|" + metin.Replace("|", "/").Replace("\n", " ");
            lock (olaylar)
            {
                olaylar.Add(s);
                if (olaylar.Count > 200) olaylar.RemoveRange(0, olaylar.Count - 200);
                try { File.WriteAllLines(OlayDosya, olaylar, Encoding.UTF8); } catch { }
            }
        }

        static string Simdi() => DateTime.Now.ToString("yyyy-MM-dd HH:mm");
        static string YeniId() => Guid.NewGuid().ToString("N").Substring(0, 12);

        static string Ozet(List<byte[]> l)
        {
            using (var sha = SHA256.Create())
            {
                foreach (var b in l) sha.TransformBlock(b, 0, b.Length, null, 0);
                sha.TransformFinalBlock(new byte[0], 0, 0);
                return BitConverter.ToString(sha.Hash).Replace("-", "").Substring(0, 32).ToLowerInvariant();
            }
        }

        static string TarihTr(string iso) => iso.Length == 10 ? iso.Substring(8, 2) + "." + iso.Substring(5, 2) + "." + iso.Substring(0, 4) : iso;

        static string Etiket(RaporKayit k) =>
            k.Ad + " · " + k.Tur +
            (k.Surekli ? " · süresiz" : k.Bitis != "" ? " · bitiş " + TarihTr(k.Bitis) : "") + (k.Durum == "eski" ? " · daha yeni raporu var, Eski klasörüne kondu" : "");

        static int GunKaldi(RaporKayit k)
        {
            DateTime b;
            if (k.Surekli || !DateTime.TryParseExact(k.Bitis, "yyyy-MM-dd", null, System.Globalization.DateTimeStyles.None, out b)) return int.MaxValue;
            return (int)(b.Date - DateTime.Today).TotalDays;
        }

        /// <summary>DURUM'a eklenen kısa özet: "acik;kontrol;yaklasan;gecen;arsiv;asama;hata"</summary>
        public static string KisaOzet()
        {
            Yukle();
            if (!ayar.Acik) return "";
            List<RaporKayit> g; lock (kilit) g = dizin.ToList();
            int kontrol = g.Count(k => k.Durum == "kontrol");
            var guncel = g.Where(k => k.Durum == "guncel").ToList();
            int yaklasan = guncel.Count(k => { var d = GunKaldi(k); return d >= 0 && d <= 30; });
            int gecen = guncel.Count(k => GunKaldi(k) < 0);
            int arsiv = g.Count(k => k.Durum == "guncel" || k.Durum == "eski");
            return "1;" + kontrol + ";" + yaklasan + ";" + gecen + ";" + arsiv + ";" + (asama != "" ? asama : "") + ";" + (hata != "" ? "1" : "0");
        }

        // ================================================================== Panelden gelen komutlar
        /// <summary>Raporlar penceresinden gelen isteğin bilgisayarı için yetki: "", "gor", "yonet".</summary>
        static string Yetki(string pc)
        {
            foreach (var x in (ayar.Izinler ?? "").Split(';'))
            {
                var p = x.Split('=');
                if (p.Length == 2 && p[0].Equals(pc, StringComparison.OrdinalIgnoreCase)) return p[1];
            }
            return "";
        }

        public static Mesaj Isle(Mesaj m, string kimden)
        {
            Yukle();
            // Raporlar penceresi (yönetim paneli değil): yalnız izin verilen bilgisayarlar, yalnız kendi seviyesindeki işler
            string yetki = "tam";
            if (m["pencere"] == "1")
            {
                if (m.Komut == "RAPOR_KISAYOL") return Mesaj.Hata("Yetki yok");
                yetki = Yetki(m["pc"]);
                bool gorme = m.Komut == "RAPOR_DURUM" || m.Komut == "RAPOR_DOSYA" || m.Komut == "RAPOR_OZET";
                bool yonetme = m.Komut == "RAPOR_KARAR" || m.Komut == "RAPOR_KALDIR" || m.Komut == "RAPOR_SIMDI";
                if (!(gorme && (yetki == "gor" || yetki == "yonet")) && !(yonetme && yetki == "yonet"))
                    return Mesaj.Hata(yetki == "" ? "Bu bilgisayarın raporlara erişim izni yok. İzni yönetim panelinden verilebilir." : "Bu işlem için \"Yönet\" izni gerekiyor.");
            }
            switch (m.Komut)
            {
                case "RAPOR_IZINLER": ayar.Izinler = m["izinler"]; AyarKaydet(); return Mesaj.Basari();
                case "RAPOR_DURUM": return Durum(yetki);
                case "RAPOR_GIRIS": return Giris(m);
                case "RAPOR_GRUPLAR": return Gruplar();
                case "RAPOR_GRUP": return GrupSec(m);
                case "RAPOR_KARAR": return Karar(m);
                case "RAPOR_DOSYA": return DosyaVer(m["id"]);
                case "RAPOR_KALDIR": return Kaldir(m["id"]);
                case "RAPOR_SIMDI": uyandir.Set(); return Mesaj.Basari();
                case "RAPOR_KAPAT": return Kapat(m["cikis"] == "1");
                case "RAPOR_KISAYOL": Kisayol(m["hedef"]); return Mesaj.Basari();
                case "RAPOR_TASI_LISTE": return TasiListe();
                case "RAPOR_TASI_AL": return TasiAl(m["yol"]);
                case "RAPOR_TASI_BASLA": return TasiBasla(m["kaynak"]);
                case "RAPOR_BIRAK": return Birak();
                case "RAPOR_OZET": return Ozet(yetki);
                case "RAPOR_YEDEK":
                    {
                        var p = m["hedef"].Split('|');
                        ayar.YedekIp = p.Length == 2 ? p[0] : ""; ayar.YedekAd = p.Length == 2 ? p[1] : "";
                        if (ayar.YedekAd == "") { ayar.SonYedek = ""; yedekHata = ""; }
                        AyarKaydet(); yedekIste = true; uyandir.Set();
                        return Mesaj.Basari();
                    }
                case "RAPOR_YEDEK_LISTE": return YedekListe();
                case "RAPOR_YEDEK_YAZ": return YedekYaz(m["yol"], m.Veri, m["zaman"]);
                case "RAPOR_YEDEK_VAR": { var r = Mesaj.Basari(); r["var"] = File.Exists(Path.Combine(YedekKopya, "dizin.json")) ? "1" : "0"; r["zaman"] = YedekZamani(); return r; }
            }
            return null;
        }

        static Mesaj Durum(string yetki)
        {
            var r = Mesaj.Basari();
            bool gorme = yetki == "gor";
            List<RaporKayit> l; lock (kilit) l = dizin.Where(k => k.Durum != "yok" && !(gorme && k.Durum == "kontrol")).ToList();
            string[] ol; lock (olaylar) ol = gorme ? new string[0] : olaylar.Skip(Math.Max(0, olaylar.Count - 40)).ToArray();
            var d = new Dictionary<string, object>
            {
                ["acik"] = ayar.Acik, ["grup"] = ayar.GrupAd, ["hesap"] = ayar.Hesap, ["girisVar"] = File.Exists(Oturum) && ayar.ApiId != 0,
                ["klasor"] = string.IsNullOrEmpty(ayar.Klasor) ? VarsayilanKok() : ayar.Klasor, ["makine"] = Environment.MachineName,
                ["paylasim"] = "\\\\" + Environment.MachineName + "\\" + PaylasimAdi, ["paylasimDurum"] = sonPaylasim,
                ["bagli"] = bagli, ["asama"] = asama, ["ilerleme"] = ilerleme, ["toplam"] = toplam, ["hata"] = hata, ["atlanan"] = atlanan,
                ["sonKontrol"] = sonKontrol == DateTime.MinValue ? "" : sonKontrol.ToString("yyyy-MM-dd HH:mm"),
                ["gecmisBitti"] = ayar.GecmisBitti, ["girisAdimi"] = girisAdimi, ["yetki"] = yetki,
                ["yedekAd"] = ayar.YedekAd ?? "", ["sonYedek"] = ayar.SonYedek ?? "", ["yedekHata"] = yedekHata,
                ["kayitlar"] = l.Select(k => new Dictionary<string, object>
                {
                    ["id"] = k.Id, ["durum"] = k.Durum, ["tur"] = k.Tur, ["alt"] = k.AltTur, ["ad"] = k.Ad, ["tc"] = k.Tc, ["no"] = k.No,
                    ["tarih"] = k.Tarih, ["bitis"] = k.Bitis, ["surekli"] = k.Surekli, ["dosya"] = k.Dosya, ["eklendi"] = k.Eklendi,
                    ["gonderen"] = k.Gonderen, ["neden"] = k.Neden, ["metin"] = k.Durum == "kontrol" ? k.Metin : "",
                }).ToList(),
                ["olaylar"] = ol,
            };
            r.Veri = Encoding.UTF8.GetBytes(Json.Serialize(d));
            return r;
        }

        // ------------------------------------------------------------------ Kurulum: Telegram girişi ve grup
        static Mesaj Giris(Mesaj m)
        {
            try
            {
                return Calistir(async () =>
                {
                    await tgKilit.WaitAsync();
                    try
                    {
                        var r = Mesaj.Basari();
                        if (m["adim"] == "telefon")
                        {
                            int id; if (!int.TryParse(m["api_id"].Trim(), out id) || m["api_hash"].Trim().Length < 20) return Mesaj.Hata("api_id ya da api_hash hatalı görünüyor.");
                            // Motor çalışıyorsa durdur (oturum dosyası tek elden kullanılır)
                            calisiyor = false; uyandir.Set(); try { tg?.Dispose(); } catch { } tg = null;
                            try { kurulumTg?.Dispose(); } catch { }
                            try { File.Delete(Oturum); } catch { }
                            ayar.ApiId = id; ayar.ApiHash = m["api_hash"].Trim(); AyarKaydet();
                            kurulumTg = new RaporTelegram(Oturum, ayar.ApiId, ayar.ApiHash);
                            girisAdimi = await kurulumTg.GirisAdimi(m["deger"].Trim().Replace(" ", ""), true);
                        }
                        else
                        {
                            if (kurulumTg == null) return Mesaj.Hata("Önce telefon numarasını girin.");
                            girisAdimi = await kurulumTg.GirisAdimi(m["deger"].Trim(), false);
                        }
                        if (girisAdimi == "") { ayar.Hesap = kurulumTg.Hesap; AyarKaydet(); Olay("Telegram'a giriş yapıldı: " + ayar.Hesap, 1); }
                        r["sonraki"] = girisAdimi; r["hesap"] = ayar.Hesap;
                        return r;
                    }
                    finally { tgKilit.Release(); }
                });
            }
            catch (Exception e) { return Mesaj.Hata(TgHata(e)); }
        }

        static string TgHata(Exception e)
        {
            var s = Kisa(e);
            if (s.Contains("PHONE_CODE_INVALID")) return "Kod yanlış. Telegram'a gelen kodu tekrar yazın.";
            if (s.Contains("PHONE_CODE_EXPIRED")) return "Kodun süresi doldu. Telefon numarasıyla yeniden başlayın.";
            if (s.Contains("PASSWORD_HASH_INVALID")) return "İki adımlı doğrulama şifresi yanlış.";
            if (s.Contains("PHONE_NUMBER_INVALID")) return "Telefon numarası geçersiz. +90 ile başlayarak yazın.";
            if (s.Contains("API_ID_INVALID")) return "api_id / api_hash geçersiz. my.telegram.org'daki değerleri kontrol edin.";
            if (s.Contains("FLOOD")) return "Telegram çok fazla deneme yapıldığını söylüyor. Biraz bekleyip tekrar deneyin.";
            return s;
        }

        static Mesaj Gruplar()
        {
            try
            {
                var l = Calistir(async () =>
                {
                    await tgKilit.WaitAsync();
                    try
                    {
                        var t = kurulumTg ?? tg;
                        bool gecici = false;
                        if (t == null) { t = new RaporTelegram(Oturum, ayar.ApiId, ayar.ApiHash); gecici = true; if (!await t.Baglan()) { t.Dispose(); throw new Exception("Telegram'a giriş yapılmamış."); } }
                        try { return await t.Gruplar(); } finally { if (gecici) t.Dispose(); }
                    }
                    finally { tgKilit.Release(); }
                });
                var r = Mesaj.Basari();
                r.Veri = Encoding.UTF8.GetBytes(string.Join("\n", l.Select(x => x.id + "|" + x.uye + "|" + x.ad.Replace("|", " ").Replace("\n", " "))));
                return r;
            }
            catch (Exception e) { return Mesaj.Hata(TgHata(e)); }
        }

        static Mesaj GrupSec(Mesaj m)
        {
            long id; if (!long.TryParse(m["id"], out id)) return Mesaj.Hata("Grup seçilmedi");
            tgKilit.Wait();
            try
            {
                calisiyor = false; uyandir.Set();
                try { kurulumTg?.Dispose(); } catch { } kurulumTg = null;
                try { tg?.Dispose(); } catch { } tg = null;
                bool degisti = ayar.GrupId != id;
                ayar.GrupId = id; ayar.GrupAd = m["ad"]; ayar.Acik = true;
                if (degisti) { ayar.SonMesaj = 0; ayar.GecmisBitti = m["gecmis"] != "1"; }
                AyarKaydet();
            }
            finally { tgKilit.Release(); }
            // Eski raporlar istenmediyse: yalnız bundan sonra gelenler (son mesaj numarası ilk turda alınır)
            if (!ayar.GecmisBitti) Olay("Grup seçildi: " + ayar.GrupAd + ". Eski raporlar arşivleniyor.", 0);
            else { Olay("Grup seçildi: " + ayar.GrupAd + ". Bundan sonra gelen raporlar arşivlenecek.", 0); SonMesajiAl(); }
            Kok();
            if (is_ != null) is_.Join(3000);
            MotoruBaslat();
            return Mesaj.Basari();
        }

        /// <summary>Eski raporlar istenmediyse gruptaki son mesaj numarasını yazar (öncekiler atlanır).</summary>
        static void SonMesajiAl()
        {
            try
            {
                Calistir(async () =>
                {
                    using (var t = new RaporTelegram(Oturum, ayar.ApiId, ayar.ApiHash))
                    {
                        if (!await t.Baglan()) return;
                        await t.GrupSec(ayar.GrupId);
                        ayar.SonMesaj = await t.SonMesajNo(); AyarKaydet();
                    }
                });
            }
            catch (Exception e) { Gunluk("Son mesaj alınamadı: " + e.Message); }
        }

        // ------------------------------------------------------------------ Onay / düzeltme / kaldırma
        /// <summary>
        /// Kontrol bekleyen raporu onaylar ya da arşivdeki raporu düzeltir (tür, ad, TC, tarihler). "yoksay" ile rapor değil sayılır.
        /// </summary>
        static Mesaj Karar(Mesaj m)
        {
            RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == m["id"]);
            if (k == null) return Mesaj.Hata("Rapor bulunamadı (başka bir yerden işlenmiş olabilir).");
            if (m["islem"] == "yoksay")
            {
                if (k.Durum != "kontrol") return Mesaj.Hata("Yalnız kontrol bekleyen rapor yok sayılabilir.");
                lock (kilit) { k.Durum = "yok"; k.Neden = "panelde rapor değil denildi"; k.Metin = ""; }
                try { File.Delete(Path.Combine(Bekleyen, k.Dosya)); } catch { }
                DizinKaydet();
                Olay("Rapor değil olarak işaretlendi", 0);
                return Mesaj.Basari();
            }
            var tur = m["tur"]; var ad = RaporOkuyucu.Baslik(m["ad"].Trim()); var tc = m["tc"].Trim();
            if (tur != "ÇÖZGER" && tur != "RAM") return Mesaj.Hata("Tür seçin.");
            if (ad.Split(' ').Length < 2) return Mesaj.Hata("Ad soyad yazın.");
            if (tc != "" && !RaporOkuyucu.TcDogru(tc)) return Mesaj.Hata("TC kimlik numarası geçersiz.");
            if (tc == "")
            {
                // TC bilinmiyorsa aynı adlı öğrencinin TC'si; o da yoksa ada göre anahtar
                lock (kilit) tc = dizin.Where(x => x.Tc != "" && RaporOkuyucu.Katla(x.Ad) == RaporOkuyucu.Katla(ad)).Select(x => x.Tc).FirstOrDefault() ?? "";
            }
            byte[] pdf;
            try
            {
                lock (kilit)
                {
                    if (k.Durum == "kontrol") pdf = File.ReadAllBytes(Path.Combine(Bekleyen, k.Dosya));
                    else
                    {
                        var y = Path.Combine(Yedek, k.Hash + ".pdf");
                        pdf = File.ReadAllBytes(File.Exists(y) ? y : Path.Combine(Kok(), k.Dosya));
                        try { File.Delete(Path.Combine(Kok(), k.Dosya)); } catch { }
                    }
                }
            }
            catch (Exception e) { return Mesaj.Hata("Dosya okunamadı: " + e.Message); }
            bool kontroldu = k.Durum == "kontrol";
            var eskiDosya = k.Dosya;
            lock (kilit)
            {
                k.Tur = tur; k.Ad = ad; k.Tc = tc != "" ? tc : "AD:" + RaporOkuyucu.Katla(ad);
                k.AltTur = tur == "RAM" ? m["alt"].Trim() : "";
                if (m.Alan.ContainsKey("no")) k.No = m["no"].Trim();
                k.Tarih = m["tarih"]; k.Bitis = m["bitis"]; k.Surekli = m["surekli"] == "1";
                k.Neden = ""; k.Metin = ""; k.Durum = "";
            }
            Arsivle(k, pdf);
            if (k.Tc.StartsWith("AD:")) { lock (kilit) k.Tc = ""; DizinKaydet(); }
            if (kontroldu) try { File.Delete(Path.Combine(Bekleyen, eskiDosya)); } catch { }
            Olay((kontroldu ? "Onaylandı ve arşivlendi: " : "Düzeltildi: ") + Etiket(k), 1);
            // Onaylanan rapor: 👀 yerine 👍; yeni geldiyse yanıt da yazılır (eskilerde yalnız tepki)
            if (kontroldu && k.Mesaj > 0)
                Task.Run(async () =>
                {
                    await tgKilit.WaitAsync();
                    try { if (tg != null) { await tg.Tepki(k.Mesaj, "👍"); if (k.Canli) await tg.Yanitla(k.Mesaj, "✅ Arşivlendi: " + Etiket(k)); } }
                    catch { }
                    finally { tgKilit.Release(); }
                });
            return Mesaj.Basari();
        }

        /// <summary>Raporu arşivden kaldırır (yanlışlıkla gelen dosya). Dosya Sem'in silinenler klasörüne taşınır.</summary>
        static Mesaj Kaldir(string id)
        {
            RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == id);
            if (k == null) return Mesaj.Hata("Rapor bulunamadı.");
            lock (kilit)
            {
                Directory.CreateDirectory(Silinen);
                var kaynak = k.Durum == "kontrol" ? Path.Combine(Bekleyen, k.Dosya) : Path.Combine(Kok(), k.Dosya);
                try { if (File.Exists(kaynak)) File.Copy(kaynak, Path.Combine(Silinen, DateTime.Now.ToString("yyyyMMdd-HHmm") + " " + Path.GetFileName(kaynak)), true); File.Delete(kaynak); } catch { }
                bool guncelDi = k.Durum == "guncel";
                k.Durum = "yok"; k.Neden = "panelden kaldırıldı";
                // Güncel rapor kaldırıldıysa aynı öğrencinin en yeni eski raporu tekrar güncel olur
                if (guncelDi)
                {
                    var once = dizin.Where(x => x.Durum == "eski" && x.Tc == k.Tc && x.Tur == k.Tur && (k.Tur != "RAM" || x.AltTur == k.AltTur)).OrderByDescending(x => x.Tarih).FirstOrDefault();
                    if (once != null) { once.Durum = "guncel"; Tasi(once, Kok()); }
                }
                DizinKaydet();
            }
            Olay("Arşivden kaldırıldı: " + k.Ad + " · " + k.Tur, 0);
            return Mesaj.Basari();
        }

        static Mesaj DosyaVer(string id)
        {
            RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == id);
            if (k == null) return Mesaj.Hata("Rapor bulunamadı.");
            var yol = k.Durum == "kontrol" ? Path.Combine(Bekleyen, k.Dosya) : Path.Combine(Kok(), k.Dosya);
            if (!File.Exists(yol)) yol = Path.Combine(Yedek, k.Hash + ".pdf");
            if (!File.Exists(yol)) return Mesaj.Hata("Dosya bulunamadı.");
            var r = Mesaj.Basari();
            r["ad"] = k.Durum == "kontrol" ? "Kontrol - " + (k.Ad != "" ? k.Ad : k.Id) + ".pdf" : Path.GetFileName(k.Dosya);
            r.Veri = File.ReadAllBytes(yol);
            return r;
        }

        static Mesaj Kapat(bool cikis)
        {
            tgKilit.Wait();
            try
            {
                calisiyor = false; uyandir.Set();
                if (cikis) { try { Calistir(async () => { var t = tg ?? kurulumTg; if (t != null) await t.Cikis(); }); } catch { } }
                try { tg?.Dispose(); } catch { } tg = null;
                try { kurulumTg?.Dispose(); } catch { } kurulumTg = null;
                if (cikis) { try { File.Delete(Oturum); } catch { } ayar.Hesap = ""; }
                ayar.Acik = false; AyarKaydet();
                bagli = false; hata = "";
            }
            finally { tgKilit.Release(); }
            Olay(cikis ? "Telegram bağlantısı kaldırıldı (arşiv yerinde duruyor)" : "Rapor arşivi durduruldu", 0);
            return Mesaj.Basari();
        }

        // ------------------------------------------------------------------ Bildirim (Yönet izinli bilgisayarlar)
        /// <summary>Kontrol bekleyen raporlar: kimlikler ve kısa açıklama (Yönet izinli bilgisayarların bildirimi için).</summary>
        static Mesaj Ozet(string yetki)
        {
            var r = Mesaj.Basari();
            if (yetki != "yonet" && yetki != "tam") { r["ids"] = ""; return r; }
            List<RaporKayit> l; lock (kilit) l = dizin.Where(k => k.Durum == "kontrol").OrderBy(k => k.Eklendi).ToList();
            r["ids"] = string.Join(",", l.Select(k => k.Id));
            var son = l.LastOrDefault();
            r["son"] = son == null ? "" : (son.Ad != "" ? son.Ad : "Okunamayan dosya") + " · " + son.Neden;
            return r;
        }

        // ------------------------------------------------------------------ İkinci kopya (yedek bilgisayarı)
        /// <summary>Kopyalanacak dosyalar: "yol|boyut|değişme" (silinenler hariç).</summary>
        static List<string> VeriListesi(string kok)
        {
            var l = new List<string>();
            if (!Directory.Exists(kok)) return l;
            foreach (var f in Directory.GetFiles(kok, "*", SearchOption.AllDirectories))
            {
                var g = f.Substring(kok.Length).TrimStart('\\', '/');
                if (g.StartsWith("silinen") || g.EndsWith(".tmp") || g.EndsWith(".gelen")) continue;
                var fi = new FileInfo(f);
                l.Add(g + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerSecond); // saniye: dosya sistemlerinin hassasiyeti farklı
            }
            return l;
        }

        /// <summary>
        /// Rapor bilgisayarı: yeni ya da değişen dosyaları yedek bilgisayarına gönderir (10 dakikada bir, değişiklik yoksa yalnız liste).
        /// Kapalıysa sonraki tura kalır; adres değiştiyse adıyla bulunur.
        /// </summary>
        static void Yedekle()
        {
            if (!ayar.Acik || string.IsNullOrEmpty(ayar.YedekAd)) return;
            var anahtar = AjanAyar.Oku().Anahtar;
            var ip = ayar.YedekIp;
            Mesaj c;
            try { c = Ag.Gonder(ip, anahtar, new Mesaj("RAPOR_YEDEK_LISTE"), 15000); }
            catch
            {
                var k = Kesif.Sor(1500).FirstOrDefault(x => x.Ad.Equals(ayar.YedekAd, StringComparison.OrdinalIgnoreCase));
                if (k == null) { yedekHata = ayar.YedekAd + " kapalı (açılınca yedeklenir)"; return; }
                ip = k.Ip; ayar.YedekIp = ip; AyarKaydet();
                c = Ag.Gonder(ip, anahtar, new Mesaj("RAPOR_YEDEK_LISTE"), 15000);
            }
            if (!c.Tamam) throw new Exception(c["aciklama"].Contains("Bilinmeyen") ? ayar.YedekAd + " bilgisayarındaki Sem güncellenmeli" : c["aciklama"]);
            var orada = new HashSet<string>(Encoding.UTF8.GetString(c.Veri ?? new byte[0]).Split('\n').Where(x => x != ""));
            var gidecek = VeriListesi(Veri).Where(x => !orada.Contains(x)).ToList();
            int n = 0;
            foreach (var x in gidecek)
            {
                if (!calisiyor) return;
                var p = x.Split('|'); var tam = Path.Combine(Veri, p[0]);
                byte[] b; try { lock (kilit) b = File.ReadAllBytes(tam); } catch { continue; }
                var y = Ag.Gonder(ip, anahtar, new Mesaj("RAPOR_YEDEK_YAZ") { ["yol"] = p[0], ["zaman"] = p[2], Veri = b }, 60000);
                if (!y.Tamam) throw new Exception(y["aciklama"]);
                n++;
            }
            ayar.SonYedek = Simdi(); yedekHata = ""; AyarKaydet();
            if (n > 0) Gunluk("Yedek: " + n + " dosya " + ayar.YedekAd + " bilgisayarına kopyalandı");
        }

        /// <summary>Yedek bilgisayarı: elindeki kopyanın listesi (değişme zamanı rapor bilgisayarındaki gibi tutulur).</summary>
        static Mesaj YedekListe()
        {
            Directory.CreateDirectory(YedekKopya);
            try { KlasoruKoru(YedekKopya); } catch { }
            var r = Mesaj.Basari(); r.Veri = Encoding.UTF8.GetBytes(string.Join("\n", VeriListesi(YedekKopya))); return r;
        }

        static Mesaj YedekYaz(string g, byte[] veri, string zaman)
        {
            var tam = Path.GetFullPath(Path.Combine(YedekKopya, g ?? ""));
            if (!tam.StartsWith(Path.GetFullPath(YedekKopya) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || veri == null) return Mesaj.Hata("Geçersiz yol");
            Directory.CreateDirectory(Path.GetDirectoryName(tam));
            File.WriteAllBytes(tam + ".tmp", veri);
            if (File.Exists(tam)) File.Delete(tam);
            File.Move(tam + ".tmp", tam);
            long t; if (long.TryParse(zaman, out t)) File.SetLastWriteTimeUtc(tam, new DateTime(t * TimeSpan.TicksPerSecond, DateTimeKind.Utc));
            return Mesaj.Basari();
        }

        static string YedekZamani() { var f = Path.Combine(YedekKopya, "dizin.json"); return File.Exists(f) ? File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm") : ""; }

        // ------------------------------------------------------------------ Başka bilgisayara taşıma
        /// <summary>Eski ana bilgisayar: taşınacak dosyaların listesi (ayar, dizin, oturum, yedekler, bekleyenler).</summary>
        static Mesaj TasiListe()
        {
            var l = new List<string>();
            foreach (var f in Directory.GetFiles(Veri, "*", SearchOption.AllDirectories))
            {
                var g = f.Substring(Veri.Length).TrimStart('\\', '/');
                if (g.StartsWith("silinen") || g.EndsWith(".tmp")) continue;
                l.Add(g);
            }
            var r = Mesaj.Basari(); r.Veri = Encoding.UTF8.GetBytes(string.Join("\n", l)); return r;
        }

        static Mesaj TasiAl(string g)
        {
            var tam = Path.GetFullPath(Path.Combine(Veri, g));
            if (!tam.StartsWith(Path.GetFullPath(Veri) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(tam)) return Mesaj.Hata("Dosya yok");
            var r = Mesaj.Basari(); r.Veri = File.ReadAllBytes(tam); return r;
        }

        /// <summary>Eski ana bilgisayar: motoru durdurur; oturum dosyasını bırakır (artık yeni bilgisayar kullanır).</summary>
        static Mesaj Birak()
        {
            tgKilit.Wait();
            try
            {
                calisiyor = false; uyandir.Set();
                try { tg?.Dispose(); } catch { } tg = null;
                ayar.Acik = false; AyarKaydet();
                try { File.Delete(Oturum); } catch { }
            }
            finally { tgKilit.Release(); }
            try { Komut("net", "share " + PaylasimAdi + " /delete /y"); } catch { }
            Olay("Rapor arşivi başka bilgisayara taşındı. Buradaki klasör yerinde bırakıldı (eski kopya).", 0);
            return Mesaj.Basari();
        }

        /// <summary>Yeni ana bilgisayar: eskisinden her şeyi çeker, arşiv klasörünü yedeklerden yeniden kurar, motoru başlatır.</summary>
        static Mesaj TasiBasla(string kaynak)
        {
            if (string.IsNullOrEmpty(kaynak)) return Mesaj.Hata("Kaynak bilgisayar yok");
            var anahtar = AjanAyar.Oku().Anahtar;
            new Thread(() =>
            {
                try
                {
                    asama = "Arşiv taşınıyor"; hata = "";
                    if (kaynak == "yedek") { YedektenKur(); return; }
                    var liste = Ag.Gonder(kaynak, anahtar, new Mesaj("RAPOR_TASI_LISTE"), 30000);
                    if (!liste.Tamam) throw new Exception(liste["aciklama"]);
                    var dosyalar = Encoding.UTF8.GetString(liste.Veri).Split('\n').Where(x => x.Trim() != "").ToList();
                    toplam = dosyalar.Count; ilerleme = 0;
                    var gecici = Veri + ".gelen";
                    if (Directory.Exists(gecici)) Directory.Delete(gecici, true);
                    foreach (var g in dosyalar)
                    {
                        var c = Ag.Gonder(kaynak, anahtar, new Mesaj("RAPOR_TASI_AL") { ["yol"] = g }, 60000);
                        if (!c.Tamam) throw new Exception(g + ": " + c["aciklama"]);
                        var hedef = Path.Combine(gecici, g);
                        Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                        File.WriteAllBytes(hedef, c.Veri);
                        ilerleme++;
                    }
                    var b = Ag.Gonder(kaynak, anahtar, new Mesaj("RAPOR_BIRAK"), 30000);
                    if (!b.Tamam) throw new Exception("Eski bilgisayar durdurulamadı: " + b["aciklama"]);
                    lock (kilit)
                    {
                        calisiyor = false; uyandir.Set();
                        foreach (var f in Directory.GetFiles(gecici, "*", SearchOption.AllDirectories))
                        {
                            var hedef = Path.Combine(Veri, f.Substring(gecici.Length).TrimStart('\\', '/'));
                            Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                            File.Copy(f, hedef, true);
                        }
                        Directory.Delete(gecici, true);
                        ayar = null; lock (olaylar) olaylar.Clear(); Yukle();
                        ayar.Klasor = VarsayilanKok(); ayar.Acik = true; AyarKaydet();
                    }
                    asama = "Arşiv klasörü kuruluyor";
                    ArsiviDenetle(); // dosyalar yedeklerden yerine konur
                    lock (olaylar) olaylar.RemoveAll(x => x.Contains("silinmiş ya da taşınmıştı"));
                    Olay("Rapor arşivi bu bilgisayara taşındı (" + Kok() + ")", 1);
                    asama = "";
                    if (is_ != null) is_.Join(3000);
                    MotoruBaslat();
                }
                catch (Exception e) { asama = ""; hata = "Taşıma yarım kaldı: " + Kisa(e); Gunluk("Taşıma: " + e); }
            }) { IsBackground = true }.Start();
            return Mesaj.Basari();
        }

        /// <summary>Yedek bilgisayarı: rapor bilgisayarı bozulunca arşivi kendi kopyasından kurar ve rapor bilgisayarı olur.</summary>
        static void YedektenKur()
        {
            if (!File.Exists(Path.Combine(YedekKopya, "dizin.json"))) throw new Exception("Bu bilgisayarda rapor yedeği yok");
            var eskiYedekAd = "";
            lock (kilit)
            {
                calisiyor = false; uyandir.Set();
                var l = Directory.GetFiles(YedekKopya, "*", SearchOption.AllDirectories);
                toplam = l.Length; ilerleme = 0;
                foreach (var f in l)
                {
                    var hedef = Path.Combine(Veri, f.Substring(YedekKopya.Length).TrimStart('\\', '/'));
                    Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                    File.Copy(f, hedef, true); ilerleme++;
                }
                ayar = null; lock (olaylar) olaylar.Clear(); Yukle();
                eskiYedekAd = ayar.YedekAd;
                // Artık rapor bilgisayarı bu; kendine yedek tutmaz (yeni yedek bilgisayarı panelden seçilir)
                ayar.YedekAd = ""; ayar.YedekIp = ""; ayar.SonYedek = "";
                ayar.Klasor = VarsayilanKok(); ayar.Acik = true; AyarKaydet();
            }
            asama = "Arşiv klasörü kuruluyor";
            ArsiviDenetle();
            lock (olaylar) olaylar.RemoveAll(x => x.Contains("silinmiş ya da taşınmıştı"));
            Olay("Rapor arşivi yedekten bu bilgisayara kuruldu (" + Kok() + ")", 1);
            asama = "";
            if (is_ != null) is_.Join(3000);
            MotoruBaslat();
        }
    }
}
