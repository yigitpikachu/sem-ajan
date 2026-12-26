using System;
using System.Collections.Concurrent;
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
    /// <summary>Arşivdeki ya da kontrol bekleyen bir rapor; ya da atlanan (rapor olmayan / okunamayan) bir dosya.</summary>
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
        // 1.9.0 sonrası
        public string Isaret = "";                // arşivlendi ama bakılmalı: "süre bilinmiyor; listede yok" (panelde "İncelenecek")
        public string AdKaynak = "";              // liste | elle | pdf | ocr (ad yazımının güvenilirliği)
        public string Silindi = "";               // kaldırıldığı / atlandığı gün (30 gün sonra dosyaları temizlenir)
        public bool Atlanan, YokSay;              // atlananlar listesinde (rapor değil / okunamadı / büyük); "Yok say" ile gizlendi
        public string DosyaAdi = "", MesajTarihi = "", Mesajlar = ""; // Telegram'daki dosya adı, mesaj zamanı, albümün bütün mesajları
        public string DosyaHash = "";             // arşivdeki PDF'in özeti (bütünlük denetimi)
        public bool Incelendi;                    // "İncelendi" denildi: öğrenci listesi yeniden yapıştırılınca işaret tekrar konmaz

        /// <summary>Öğrenci anahtarı: TC; TC bilinmiyorsa "AD:" + sadeleştirilmiş ad (TC öğrenilince birleştirilir).</summary>
        public string Anahtar() => Tc != "" ? Tc : "AD:" + RaporOkuyucu.AdAnahtar(Ad);
    }

    public class RaporAyar
    {
        public bool Acik;
        public int ApiId; public string ApiHash = "";  // ApiHash yalnız taşıma sırasında açık gelir; diskte ApiHashSifreli (DPAPI) durur
        public string ApiHashSifreli = "";
        public long GrupId; public string GrupAd = "";
        public int SessizSinir;                  // arşive geri dönülünce: bu numaraya kadarki mesajlar başka bilgisayarda yanıtlanmıştı, yeniden yanıt yazılmaz
        public int SonMesaj; public bool GecmisBitti;  // SonMesaj -1: gruptaki son mesaj numarası motor turunda alınacak
        public string Klasor = "", Hesap = "";
        public string Izinler = "";              // "MUCAHIT=yonet;IDARE=gor" (Raporlar penceresi; panel her zaman tam yetkili)
        public string YedekIp = "", YedekAd = ""; // ikinci kopyanın tutulduğu bilgisayar
        public string SonYedek = "";             // son başarılı eşitleme (yyyy-MM-dd HH:mm)
        public string PanelAd = "";              // arşivi kuran yönetim panelinin bilgisayarı (yönetim komutları yalnız ondan)
        public string YedekKaynak = "";          // (yedek bilgisayarında) yedeğini tuttuğu rapor bilgisayarı
        public int Sahiplik;                     // yedekten kurulunca / taşınınca artar; eski rapor bilgisayarı daha büyüğünü görünce durur
        public List<string> Tekrar = new List<string>(); // işlenemeyen mesajlar: "id,id|deneme|sonraki|neden"
        public string SonDenetim = "";           // haftalık bütünlük denetimi (yyyy-MM-dd HH:mm)
        public List<string> DenetimSorun = new List<string>(); // "id|sorun"
        public string SonTemizlik = "";
        public int SureTarama;                   // süresi bilinmeyen raporlar yeni okuyucuyla yeniden okundu (2 = 1.9.5: RAM süresiz sayılmaz)
        public string EskiRaporPc = "";          // yedekten kurulunca: eski rapor bilgisayarı (açılınca durması söylenir)
        public int YedekSahiplik;                // (yedek bilgisayarında) yedeğini tuttuğu rapor bilgisayarının sahiplik numarası
    }

    /// <summary>
    /// Rapor arşivi motoru (seçilen ana bilgisayarda, Sem hizmetinin içinde):
    /// Telegram grubundaki PDF ve fotoğrafları alır, ÇÖZGER / RAM olarak ayırıp "Sem Raporlar" klasörüne koyar,
    /// emin olamadıklarını panelde onaya bırakır, silinen dosyaları yedekten geri getirir.
    /// Klasör ağda paylaşılmaz: raporlar yalnız izinli bilgisayarların Raporlar penceresinden (RAPOR_DOSYA, izin denetimiyle) açılır.
    /// </summary>
    public static partial class RaporArsivi
    {
        public static string Veri => Path.Combine(AjanAyar.Klasor, "rapor");
        static string AyarDosya => Path.Combine(Veri, "ayar.json");
        static string DizinDosya => Path.Combine(Veri, "dizin.json");
        static string OlayDosya => Path.Combine(Veri, "olaylar.txt");
        static string Oturum => Path.Combine(Veri, "tg.session");
        static string Yedek => Path.Combine(Veri, "yedek");
        static string Bekleyen => Path.Combine(Veri, "bekleyen");
        static string Silinen => Path.Combine(Veri, "silinen");
        static string AtlananKlasor => Path.Combine(Veri, "atlanan");
        /// <summary>Yedek bilgisayarında: rapor bilgisayarının veri klasörünün kopyası (dizin, yedek PDF'ler; Telegram oturumu hariç).</summary>
        public static string YedekKopya => Path.Combine(AjanAyar.Klasor, "rapor-yedek");
        public const string PaylasimAdi = "Raporlar";
        /// <summary>
        /// Raporlar erişim düzeyi. Kullanıcıların okuyabildiği "ortak" klasörde durur: tepsideki "Raporlar" ögesi bunu okur.
        /// (1.9.10'a kadar ProgramData\Sem'in kendisindeydi; o klasör kullanıcılara kapalı olduğu için öge hiç görünmüyordu.)
        /// </summary>
        public static string KisayolDosya => Path.Combine(AjanAyar.OrtakKlasor, "rapor-kisayol.txt");
        static string EskiKisayolDosya => Path.Combine(AjanAyar.Klasor, "rapor-kisayol.txt");

        static readonly object kilit = new object();
        static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        static RaporAyar ayar;
        static List<RaporKayit> dizin;
        static readonly List<string> olaylar = new List<string>();

        // Durum (panelde canlı gösterilir)
        static volatile string asama = "", hata = "", girisAdimi = "", bekleme = "";
        static volatile int ilerleme, toplam, atlanan;
        static volatile bool bagli;
        static DateTime sonKontrol = DateTime.MinValue;
        static DateTime sonYedekDeneme = DateTime.MinValue; static volatile bool yedekIste; static volatile string yedekHata = "";

        static Thread is_; static volatile bool calisiyor; static int nesil;
        static readonly AutoResetEvent uyandir = new AutoResetEvent(false);
        static RaporTelegram tg, kurulumTg;
        static readonly SemaphoreSlim tgKilit = new SemaphoreSlim(1, 1);
        /// <summary>Panelden "Bu bir rapor → kontrole al" denen atlanan kayıtlar (motor turunda Telegram'dan yeniden alınır).</summary>
        static readonly ConcurrentQueue<string> kontroleAl = new ConcurrentQueue<string>();

        public static bool Acik { get { Yukle(); return ayar.Acik; } }

        // ================================================================== Başlatma
        static void Yukle()
        {
            lock (kilit)
            {
                if (ayar != null) return;
                Directory.CreateDirectory(Veri);
                ayar = Oku<RaporAyar>(AyarDosya) ?? new RaporAyar();
                if (ayar.Tekrar == null) ayar.Tekrar = new List<string>();
                if (ayar.DenetimSorun == null) ayar.DenetimSorun = new List<string>();
                dizin = Oku<List<RaporKayit>>(DizinDosya) ?? new List<RaporKayit>();
                foreach (var k in dizin) Doldur(k);
                try { if (File.Exists(OlayDosya)) { var sat = File.ReadAllLines(OlayDosya, Encoding.UTF8); olaylar.AddRange(sat.Skip(Math.Max(0, sat.Length - 200))); } } catch { }
                // Eski kayıt: api_hash açık yazılmışsa (taşımayla gelen) bu bilgisayara bağlı şifreyle saklanır
                if (!string.IsNullOrEmpty(ayar.ApiHash))
                {
                    try { ayar.ApiHashSifreli = Koru(ayar.ApiHash); ayar.ApiHash = ""; Yaz(AyarDosya, ayar); } catch (Exception e) { Gunluk("api_hash korunamadı: " + e.Message); }
                }
            }
        }

        /// <summary>JSON'dan null gelen alanları boş yapar (eski dizin kayıtları).</summary>
        static void Doldur(RaporKayit k)
        {
            k.Id = k.Id ?? ""; k.Durum = k.Durum ?? ""; k.Tur = k.Tur ?? ""; k.AltTur = k.AltTur ?? ""; k.Ad = k.Ad ?? ""; k.Tc = k.Tc ?? ""; k.No = k.No ?? "";
            k.Tarih = k.Tarih ?? ""; k.Bitis = k.Bitis ?? ""; k.Dosya = k.Dosya ?? ""; k.Hash = k.Hash ?? ""; k.Eklendi = k.Eklendi ?? ""; k.Gonderen = k.Gonderen ?? "";
            k.Neden = k.Neden ?? ""; k.Metin = k.Metin ?? ""; k.Isaret = k.Isaret ?? ""; k.AdKaynak = k.AdKaynak ?? ""; k.Silindi = k.Silindi ?? "";
            k.DosyaAdi = k.DosyaAdi ?? ""; k.MesajTarihi = k.MesajTarihi ?? ""; k.Mesajlar = k.Mesajlar ?? ""; k.DosyaHash = k.DosyaHash ?? "";
        }

        static string ApiHash() { try { return string.IsNullOrEmpty(ayar.ApiHashSifreli) ? "" : Ac(ayar.ApiHashSifreli); } catch { return ""; } }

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

        /// <summary>Motoru durdurur ve Telegram kilidini alır (geçmiş taraması paketler arasında kilidi bırakır, uzun sürmez).</summary>
        static bool DurdurVeKilitle()
        {
            calisiyor = false; uyandir.Set();
            return tgKilit.Wait(TimeSpan.FromSeconds(90));
        }

        // ================================================================== Ana döngü
        static void Dongu(int bu)
        {
            DateTime sonDenetim = DateTime.MinValue;
            while (calisiyor && bu == nesil)
            {
                bool girisYok = false;
                try
                {
                    Calistir(async () =>
                    {
                        await tgKilit.WaitAsync();
                        try
                        {
                            if (!calisiyor || bu != nesil) return;
                            if (tg == null)
                            {
                                asama = "Telegram'a bağlanıyor"; bagli = false;
                                var hash = ApiHash();
                                if (ayar.ApiId == 0 || hash == "" || !File.Exists(Oturum)) throw new GirisGerekli();
                                tg = new RaporTelegram(Oturum, ayar.ApiId, hash);
                                tg.Bekliyor = sn => bekleme = sn > 0 ? "Telegram bekletiyor (" + sn + " sn)" : "";
                                tg.Devam = () => calisiyor && bu == nesil;
                                if (!await tg.Baglan()) { tg.Dispose(); tg = null; throw new GirisGerekli(); }
                                var grupAd = await tg.GrupSec(ayar.GrupId);
                                lock (kilit)
                                {
                                    ayar.GrupAd = grupAd;
                                    if (tg.Hesap != "") ayar.Hesap = tg.Hesap;
                                }
                                AyarKaydet();
                                bagli = true; hata = "";
                            }
                            // Eski raporlar istenmediyse: gruptaki son mesaj numarası (öncekiler atlanır)
                            if (ayar.SonMesaj < 0) { var sonNo = await tg.SonMesajNo(); lock (kilit) ayar.SonMesaj = sonNo; AyarKaydet(); }
                            await ElleIstenenler();
                            if (!ayar.GecmisBitti) await GecmisiTara();
                            await YenileriAl();
                            await Tekrarla();
                            sonKontrol = DateTime.Now; hata = "";
                        }
                        finally { tgKilit.Release(); asama = ""; bekleme = ""; ilerleme = toplam = 0; }
                    });
                }
                catch (GirisGerekli)
                {
                    bagli = false;
                    hata = File.Exists(Oturum) ? "Telegram oturumu kapanmış. Panelde Raporlar > Ayarlar'dan yeniden giriş yapın."
                                               : "Telegram'a giriş yapılmamış (yedekten kurulduysa giriş yeniden yapılır). Panelde Raporlar > Ayarlar'dan giriş yapın.";
                    girisYok = true; // bakım işleri (denetim, temizlik, yedek) giriş olmasa da sürer
                }
                catch (Exception e) when (Ic(e) is OperationCanceledException && !calisiyor) { break; }
                catch (Exception e)
                {
                    bagli = false; hata = Ic(e).Message.Contains("AUTH_KEY_DUPLICATED")
                        ? "Telegram oturumu başka bir bilgisayarda da kullanıldığı için kapandı. Panelde Raporlar > Ayarlar'dan yeniden giriş yapın."
                        : "Telegram'a ulaşılamadı: " + Kisa(e);
                    Gunluk("Rapor döngüsü: " + e);
                    try { tg?.Dispose(); } catch { }
                    tg = null;
                }
                if (!calisiyor || bu != nesil) break;
                if ((DateTime.Now - sonDenetim).TotalMinutes >= 5 || denetimIste)
                {
                    sonDenetim = DateTime.Now;
                    try { ArsiviDenetle(); } catch (Exception e) { Gunluk("Arşiv denetimi: " + e.Message); }
                    try { PaylasimiKaldir(); } catch (Exception e) { Gunluk("Paylaşım: " + e.Message); }
                    try { Temizle(); } catch (Exception e) { Gunluk("Temizlik: " + e.Message); }
                    try { HaftalikDenetim(); } catch (Exception e) { Gunluk("Bütünlük denetimi: " + e.Message); }
                    try { SahiplikBildir(); } catch (Exception e) { Gunluk("Sahiplik: " + e.Message); }
                    try { SureleriYenidenOku(); } catch (Exception e) { Gunluk("Süre yeniden okuma: " + e.Message); }
                    try { VelileriOku(); } catch (Exception e) { Gunluk("Veli okuma: " + e.Message); }
                    try { SuresiDolanlariEskiyeAl(); } catch (Exception e) { Gunluk("Süresi dolan: " + e.Message); }
                    try { KisayollariDagit(); } catch (Exception e) { Gunluk("Kısayol dağıtımı: " + e.Message); }
                }
                if (yedekIste || (DateTime.Now - sonYedekDeneme).TotalMinutes >= 10)
                {
                    yedekIste = false; sonYedekDeneme = DateTime.Now;
                    try { Yedekle(); } catch (Exception e) { yedekHata = Kisa(e); Gunluk("Yedek: " + e.Message); }
                }
                uyandir.WaitOne(girisYok ? TimeSpan.FromMinutes(10) : TimeSpan.FromSeconds(hata == "" ? 60 : 120)); // dakikada bir (Müdür/Mücahit PC yorulmasın)
            }
            if (bu == nesil) { try { tg?.Dispose(); } catch { } tg = null; bagli = false; }
        }

        class GirisGerekli : Exception { }

        /// <summary>
        /// İzin verilen (Görüntüle / Yönet) bilgisayarlara "Raporlar" kısayolunu rapor bilgisayarı da gönderir (10 dakikada bir, ağda bulunanlara).
        /// Panelin gönderdiği kısayol bir sebeple ulaşmasa bile kısayol ve tepsi menüsündeki "Raporlar" gelir. Bu bilgisayarın kendisi de izinliyse kısayol burada da kurulur.
        /// </summary>
        static DateTime sonDagitim = DateTime.MinValue;
        static void KisayollariDagit()
        {
            if (!ayar.Acik || (DateTime.Now - sonDagitim).TotalMinutes < 10) return;
            sonDagitim = DateTime.Now;
            var izin = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var x in (ayar.Izinler ?? "").Split(';')) { var p = x.Split('='); if (p.Length == 2 && (p[1] == "gor" || p[1] == "yonet")) izin[p[0].Trim()] = p[1]; }
            if (izin.Count == 0) return;
            if (izin.TryGetValue(Environment.MachineName, out var ben))
            {
                var h = "127.0.0.1|" + Environment.MachineName + "|" + ben;
                if (KisayolHedef() == "") try { Kisayol(h); } catch (Exception e) { Gunluk("Kendi kısayolu: " + e.Message); }
            }
            var anahtar = AjanAyar.Oku().Anahtar;
            if (anahtar == null) return;
            foreach (var k in Kesif.Sor(1500))
            {
                if (!izin.TryGetValue(k.Ad ?? "", out var sev) || k.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var c = Ag.Gonder(k.Ip, anahtar, new Mesaj("RAPOR_KISAYOL_HOST") { ["seviye"] = sev, ["yedek"] = ayar.YedekAd ?? "" }, 8000);
                    if (!c.Tamam && !c["aciklama"].StartsWith("Bilinmeyen")) Gunluk("Kısayol " + k.Ad + ": " + c["aciklama"]);
                }
                catch (Exception e) { Gunluk("Kısayol " + k.Ad + ": " + e.Message); }
            }
        }

        /// <summary>Süresi dolan (bitiş günü geçmiş) güncel rapor Eskiler'e alınır; dosyası Eski\&lt;tür&gt; klasörüne taşınır (Osman 1.9.6).</summary>
        static void SuresiDolanlariEskiyeAl()
        {
            var kok = Kok(); int n = 0;
            List<RaporKayit> l;
            lock (kilit) l = dizin.Where(k => k.Durum == "guncel" && !k.Surekli && GunKaldi(k) is int g && g < 0).ToList();
            foreach (var k in l)
            {
                lock (kilit)
                {
                    var once = k.Dosya;
                    k.Durum = "eski";
                    try { Tasi(k, kok, true); }
                    catch { k.Durum = "guncel"; k.Dosya = once; continue; }
                }
                n++;
                Olay("Süresi doldu, Eskiler'e alındı: " + Etiket(k), 1);
            }
            if (n > 0) { DizinKaydet(); yedekIste = true; }
        }

        /// <summary>
        /// 1.9.4: "Rakamla Süresiz - Yazıyla Süresiz" yazan raporlar önceki sürümde "süre bilinmiyor" kalıyordu.
        /// Süresi bilinmeyen arşiv kayıtlarının PDF'i bir kez yeniden okunur; süresiz / bitiş bulunursa kayıt düzeltilir.
        /// </summary>
        static void SureleriYenidenOku()
        {
            if (ayar.SureTarama >= 2) return;
            // RAM raporu süresiz olamaz: yanlışlıkla süresiz işaretlenen RAM kaydı yeniden okunur
            lock (kilit) foreach (var k in dizin.Where(k => k.Tur == "RAM" && k.Surekli)) { k.Surekli = false; k.Bitis = ""; }
            List<RaporKayit> l;
            lock (kilit) l = dizin.Where(k => (k.Durum == "guncel" || k.Durum == "eski") && !k.Surekli && k.Bitis == "" && k.Dosya != "").ToList();
            int duzelen = 0;
            foreach (var k in l)
            {
                if (!calisiyor) return; // yarıda kaldıysa sonraki açılışta yeniden
                try
                {
                    var yol = Path.Combine(Kok(), k.Dosya);
                    if (!File.Exists(yol)) continue;
                    var s = Calistir(() => RaporMetin.PdfOku(File.ReadAllBytes(yol)));
                    var b = RaporOkuyucu.Coz(s.Metin, s.Ocr);
                    bool suresiz = b.Surekli && k.Tur == "ÇÖZGER";
                    if (!suresiz && b.Bitis == null) continue;
                    lock (kilit)
                    {
                        if (suresiz) k.Surekli = true;
                        else k.Bitis = b.Bitis.Value.ToString("yyyy-MM-dd");
                        if (k.Isaret != "") k.Isaret = string.Join("; ", k.Isaret.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries).Where(x => x != "süre bilinmiyor"));
                    }
                    duzelen++;
                    Olay("Süre düzeltildi: " + Etiket(k), 1);
                }
                catch (Exception e) { Gunluk("Süre yeniden okuma (" + k.Dosya + "): " + e.Message); }
                Thread.Sleep(300); // zayıf bilgisayar yorulmasın
            }
            lock (kilit) ayar.SureTarama = 2;
            AyarKaydet();
            DizinKaydet();
        }

        static void Calistir(Func<Task> f) => Task.Run(f).GetAwaiter().GetResult();
        static T Calistir<T>(Func<Task<T>> f) => Task.Run(f).GetAwaiter().GetResult();
        static Exception Ic(Exception e) { while (e is AggregateException && e.InnerException != null) e = e.InnerException; return e; }
        static string Kisa(Exception e) => Ic(e).Message;

        static async Task GecmisiTara()
        {
            asama = "Gruptaki eski mesajlar taranıyor"; ilerleme = 0; toplam = 0;
            var (l, enBuyuk) = await tg.Mesajlar(0, n => ilerleme = n);
            Olay("Gruptaki eski mesajlar tarandı: " + Paketle(l).Count + " dosya bulundu", 0);
            await Isle(l, false);
            // Yarıda kesildiyse (durduruldu) Isle iptal fırlatır: geçmiş bitti sayılmaz, sonra kaldığı yerden sürer
            lock (kilit) { ayar.SonMesaj = Math.Max(ayar.SonMesaj, enBuyuk); ayar.GecmisBitti = true; }
            AyarKaydet();
            int n2; lock (kilit) n2 = dizin.Count(k => k.Durum == "guncel" || k.Durum == "eski");
            Olay("Eski raporlar arşivlendi (arşivde " + n2 + " rapor)", 1);
        }

        /// <summary>Albümün son görülen fotoğraf sayısı: iki turda aynıysa albüm tamamlanmış sayılır.</summary>
        static readonly Dictionary<long, int> albumGorulen = new Dictionary<long, int>();

        static async Task YenileriAl()
        {
            var (l, enBuyuk) = await tg.Mesajlar(ayar.SonMesaj);
            if (l.Count == 0) { if (enBuyuk > ayar.SonMesaj) { lock (kilit) ayar.SonMesaj = enBuyuk; AyarKaydet(); } return; }
            // Albümün fotoğrafları birkaç saniyede gelir. Sunucu zamanına göre: albümden sonra 20 sn'den yeni mesaj yoksa
            // ve albüm ilk kez (ya da sayısı değişmiş) görülüyorsa bir sonraki tura bırakılır (bilgisayar saati yanlış olsa da çalışır).
            var ertele = new HashSet<long>();
            foreach (var g in l.Where(o => o.Grup != 0).GroupBy(o => o.Grup))
            {
                var son = g.Max(o => o.Tarih); int n = g.Count();
                bool taze = (tg.EnYeniTarih - son).TotalSeconds < 20;
                if (taze && (!albumGorulen.TryGetValue(g.Key, out var once) || once != n)) ertele.Add(g.Key);
                albumGorulen[g.Key] = n;
            }
            if (albumGorulen.Count > 200) albumGorulen.Clear();
            int sinir = ertele.Count > 0 ? l.Where(o => ertele.Contains(o.Grup)).Min(o => o.Id) - 1 : enBuyuk;
            var liste = l.Where(o => o.Id <= sinir).ToList();
            int sessiz; lock (kilit) sessiz = ayar.SessizSinir;
            if (sessiz > 0)
            {
                // Arşive geri dönüldü: aradaki raporlar öbür bilgisayarda zaten yanıtlanmıştı (yalnız tepki, yanıt tekrar yazılmaz)
                await Isle(liste.Where(o => o.Id <= sessiz).ToList(), false);
                liste = liste.Where(o => o.Id > sessiz).ToList();
                if (sinir >= sessiz) lock (kilit) ayar.SessizSinir = 0;
            }
            await Isle(liste, true);
            lock (kilit) ayar.SonMesaj = Math.Max(ayar.SonMesaj, sinir);
            AyarKaydet();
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
            // "rapor / ram / çözger ad soyad" sorguları ve listeden seçimler: yalnız yeni mesajlarda cevaplanır (geçmişteki eski sorgulara değil)
            foreach (var q in l.Where(o => o.Sorgu != null || o.Secim > 0))
                if (canli) try { if (q.Secim > 0) await SecimYanitla(q); else await SorguYanitla(q); } catch (Exception e) { Gunluk("Sorgu: " + e.Message); }
            l = l.Where(o => o.Sorgu == null && o.Secim == 0).ToList();
            var paketler = Paketle(l);
            toplam = paketler.Count; ilerleme = 0;
            foreach (var p in paketler)
            {
                if (!calisiyor) throw new OperationCanceledException();
                ilerleme++;
                // Yarıda kalan geçmiş taraması yeniden başlarsa işlenmiş mesajlar tekrar indirilmez
                bool islendi; lock (kilit) islendi = dizin.Any(k => k.Mesaj == p[0].Id && k.Mesaj != 0) || TekrarBekliyor(p[0].Id);
                if (islendi) continue;
                asama = canli ? "Yeni raporlar okunuyor" : "Raporlar okunuyor";
                try { await PaketIsle(p, canli); }
                catch (Exception e) when (!(Ic(e) is OperationCanceledException))
                {
                    Gunluk("Rapor işlenemedi (mesaj " + p[0].Id + "): " + e);
                    TekrarEkle(p, Kisa(e));
                    Olay("Bir dosya işlenemedi, sonra yeniden denenecek (" + Kisa(e) + ")", 2);
                }
                // Paketler arasında Telegram kilidi bırakılır: durdurma, grup değiştirme, onay tepkisi beklemez
                tgKilit.Release();
                try { await Task.Delay(30); }
                finally { await tgKilit.WaitAsync(); }
            }
        }

        // ------------------------------------------------------------------ İşlenemeyenler: yeniden deneme listesi
        static readonly int[] TekrarDk = { 1, 5, 15, 60, 240 };

        static bool TekrarBekliyor(int id)
        {
            lock (kilit) return ayar.Tekrar.Any(x => x.Split('|')[0].Split(',').Contains(id.ToString()));
        }

        static void TekrarEkle(List<TgOge> p, string neden)
        {
            lock (kilit)
            {
                var ids = string.Join(",", p.Select(o => o.Id));
                if (ayar.Tekrar.Any(x => x.StartsWith(ids + "|"))) return;
                ayar.Tekrar.Add(ids + "|0|" + DateTime.Now.AddMinutes(TekrarDk[0]).ToString("yyyy-MM-dd HH:mm") + "|" + neden.Replace("|", "/"));
            }
            AyarKaydet();
        }

        /// <summary>Zamanı gelen işlenemeyen mesajları Telegram'dan yeniden alıp dener; 5 denemeden sonra atlananlar listesine yazar.</summary>
        static async Task Tekrarla()
        {
            List<string> l; lock (kilit) l = ayar.Tekrar.ToList();
            foreach (var x in l)
            {
                if (!calisiyor) return;
                var p = x.Split('|'); if (p.Length < 4) { lock (kilit) ayar.Tekrar.Remove(x); continue; }
                DateTime zaman; int deneme; int.TryParse(p[1], out deneme);
                if (DateTime.TryParseExact(p[2], "yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out zaman) && zaman > DateTime.Now) continue;
                var ids = p[0].Split(',').Select(s => { int.TryParse(s, out var i); return i; }).Where(i => i > 0).ToList();
                asama = "İşlenemeyen dosya yeniden deneniyor";
                string yeniHata = null;
                List<TgOge> mesajlar = null;
                try
                {
                    mesajlar = await tg.MesajlarAl(ids);
                    if (mesajlar.Count > 0)
                    {
                        bool canli = (DateTime.Now - mesajlar[0].Tarih).TotalHours < 24;
                        await PaketIsle(mesajlar, canli);
                        Olay("Daha önce işlenemeyen dosya bu kez işlendi", 1);
                    }
                }
                catch (Exception e) when (!(Ic(e) is OperationCanceledException)) { yeniHata = Kisa(e); Gunluk("Yeniden deneme (" + p[0] + "): " + e.Message); }
                lock (kilit)
                {
                    ayar.Tekrar.Remove(x);
                    if (yeniHata != null)
                    {
                        deneme++;
                        if (deneme < TekrarDk.Length) ayar.Tekrar.Add(p[0] + "|" + deneme + "|" + DateTime.Now.AddMinutes(TekrarDk[deneme]).ToString("yyyy-MM-dd HH:mm") + "|" + yeniHata.Replace("|", "/"));
                    }
                }
                AyarKaydet();
                if (yeniHata != null && deneme >= TekrarDk.Length)
                {
                    var ilk = mesajlar?.FirstOrDefault() ?? new TgOge { Id = ids[0] };
                    AtlananEkle(mesajlar != null && mesajlar.Count > 0 ? mesajlar : new List<TgOge> { ilk }, "okunamadı: 5 denemede işlenemedi (" + yeniHata + ")", "");
                    Olay("Bir dosya 5 denemede işlenemedi; Raporlar > Atlananlar listesinde", 2);
                }
            }
        }

        // ================================================================== Bir dosyayı işleme
        static async Task PaketIsle(List<TgOge> p, bool canli, bool zorlaKontrol = false)
        {
            var ilk = p[0];
            if (ilk.Buyuk && !zorlaKontrol)
            {
                AtlananEkle(p, "atlandı: dosya çok büyük (" + (ilk.Boyut / (1024 * 1024)) + " MB), indirilmedi", "");
                Gunluk("40 MB'tan büyük dosya atlandı: " + ilk.DosyaAdi + " (mesaj " + ilk.Id + ")");
                return;
            }
            // Bu bilgisayarda metin tanıma yoksa fotoğraflar indirilmez, 👀 de konmaz (kişisel fotoğraf olabilir): listeye yazılır
            if (!ilk.Pdf && !RaporMetin.OcrVar && !zorlaKontrol)
            {
                AtlananEkle(p, "atlandı: metin tanıma (OCR) bu bilgisayarda yok, fotoğraf okunamadı", "");
                Gunluk("OCR yok: fotoğraf atlandı (mesaj " + ilk.Id + ")");
                return;
            }
            var hamlar = new List<byte[]>();
            asama = (canli ? "Yeni raporlar okunuyor" : "Raporlar okunuyor") + " · indiriliyor";
            foreach (var o in p) hamlar.Add(await tg.Indir(o));
            await IcerikIsle(p, hamlar, canli, zorlaKontrol, false);
        }

        static Mesaj IceAktar(Mesaj m)
        {
            try
            {
                var ad = Path.GetFileName(m["ad"]);
                if (string.IsNullOrEmpty(ad) || !ad.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ||
                    m.Veri == null || m.Veri.Length == 0 || m.Veri.Length > 20 * 1024 * 1024)
                    throw new InvalidDataException("En fazla 20 MB boyutunda bir PDF seçin.");
                var oge = new TgOge { Pdf = true, DosyaAdi = ad, Gonderen = "İçe aktarma", Tarih = DateTime.Now };
                var sonuc = IcerikIsle(new List<TgOge> { oge }, new List<byte[]> { m.Veri }, false, false, true).GetAwaiter().GetResult();
                var cevap = Mesaj.Basari(sonuc == "hata" ? "PDF okunamadı, Atlananlar listesine yazıldı." :
                    sonuc == "atlandi" ? "Rapor değil." : sonuc == "vardi" ? "Zaten arşivde." :
                    sonuc == "kontrol" ? "Kontrol bekliyor." : "Arşivlendi.");
                cevap["sonuc"] = sonuc;
                return cevap;
            }
            catch (Exception e) { var cevap = Mesaj.Hata(Kisa(e)); cevap["sonuc"] = "hata"; return cevap; }
        }

        // Telegram ve içe aktarma aynı anda aynı raporu eklemesin. OCR sırasında dizin kilidi tutulmaz.
        static readonly SemaphoreSlim icerikSirasi = new SemaphoreSlim(1, 1);
        static async Task<string> IcerikIsle(List<TgOge> p, List<byte[]> hamlar, bool canli, bool zorlaKontrol, bool aktarim)
        {
            await icerikSirasi.WaitAsync();
            try { return await RaporIsle(p, hamlar, canli, zorlaKontrol, aktarim); }
            finally { icerikSirasi.Release(); }
        }

        static async Task<string> RaporIsle(List<TgOge> p, List<byte[]> hamlar, bool canli, bool zorlaKontrol, bool aktarim)
        {
            var ilk = p[0];
            byte[] pdf; string metin = ""; string ocrHata = ""; bool ocr = false, raporIzi = true;
            string hash = Ozet(hamlar);
            var dosyaHash = aktarim ? DosyaOzet(hamlar[0]) : "";
            RaporKayit ayni;
            lock (kilit)
            {
                ayni = dizin.FirstOrDefault(k => k.Hash == hash || (aktarim && k.DosyaHash == dosyaHash));
                // Panelden kaldırılan / elle kontrole alınan rapor yeniden işlenir
                if (!aktarim && ayni != null && ayni.Durum == "yok" && (zorlaKontrol || ayni.Neden == "panelden kaldırıldı")) { dizin.Remove(ayni); ayni = null; }
            }
            if (ayni != null)
            {
                if (canli && ayni.Durum != "yok")
                {
                    await tg.Tepki(ilk.Id, "👍");
                    await tg.Yanitla(ilk.Id, "Bu rapor zaten arşivde: " + Etiket(ayni));
                }
                return "vardi";
            }

            if (!aktarim) asama = (canli ? "Yeni raporlar okunuyor" : "Raporlar okunuyor") + " · metin okunuyor";
            string sorun = "";
            if (ilk.Pdf)
            {
                pdf = hamlar[0];
                try { var s = await RaporMetin.PdfOku(pdf); metin = s.Metin; ocr = s.Ocr; sorun = s.Sorun; }
                catch (Exception e) { ocrHata = "PDF okunamadı: " + Kisa(e); }
            }
            else
            {
                pdf = RaporMetin.ResimlerdenPdf(hamlar);
                var sb = new StringBuilder(); raporIzi = false; ocr = true;
                foreach (var h in hamlar)
                    try { var (m, iz) = await RaporMetin.EnIyiOcr(h); sb.AppendLine(m); raporIzi |= iz; }
                    catch (Exception e) { ocrHata = "Fotoğraf okunamadı: " + Kisa(e); }
                metin = sb.ToString();
            }

            var b = RaporOkuyucu.Coz(metin, ocr);
            // Rapor olmayan dosyalar (etkinlik fotoğrafı, duyuru PDF'i, RAM formları) atlananlar listesine yazılır, tepki konmaz
            if (!zorlaKontrol && !b.RaporaBenziyor && ocrHata == "" && sorun == "")
            {
                AtlananEkle(p, "rapor değil" + (b.RedNedeni != "" ? ": " + b.RedNedeni : ""), hash, OnizlemeKopyasi(pdf), metin);
                if (!aktarim) atlanan++;
                return "atlandi";
            }
            // Taranmış PDF'in resmi okunamadı (JBIG2 vb.): sessizce geçilmez, okunamayanlara yazılır
            if (!zorlaKontrol && !b.RaporaBenziyor && (sorun != "" || ocrHata != "") && (ilk.Pdf || raporIzi))
            {
                AtlananEkle(p, "okunamadı: " + (sorun != "" ? sorun : ocrHata), hash, pdf, metin);
                Olay("Okunamayan dosya: " + (ilk.DosyaAdi != "" ? ilk.DosyaAdi : "fotoğraf") + " (" + (sorun != "" ? sorun : ocrHata) + ") · Atlananlar listesinden kontrole alınabilir", 2);
                if (!aktarim && ilk.Pdf) { if (canli) await tg.Tepki(ilk.Id, "👀"); else await EskiyeTepki(ilk.Id, "👀"); }
                return "hata";
            }
            if (!zorlaKontrol && !b.RaporaBenziyor)
            {
                AtlananEkle(p, "rapor değil", hash, OnizlemeKopyasi(pdf), metin);
                if (!aktarim) atlanan++;
                return "atlandi";
            }
            Tamamla(b);

            var k = new RaporKayit
            {
                Id = YeniId(), Tur = b.Tur, AltTur = b.AltTur, Ad = b.Ad, Tc = b.TcGecerli ? b.Tc : "", No = b.RaporNo,
                Tarih = b.RaporTarihi?.ToString("yyyy-MM-dd") ?? "", Bitis = b.Bitis?.ToString("yyyy-MM-dd") ?? "", Surekli = b.Surekli,
                Hash = hash, Eklendi = Simdi(), Gonderen = ilk.Gonderen, Mesaj = ilk.Id, Canli = canli, Foto = !ilk.Pdf,
                AdKaynak = b.Ocr ? "ocr" : "pdf", DosyaAdi = ilk.DosyaAdi, MesajTarihi = ilk.Tarih.ToString("yyyy-MM-dd HH:mm"),
                Mesajlar = string.Join(",", p.Select(o => o.Id)),
            };
            ListeyleKarsilastir(k, b);
            k.Isaret = Isaretler(k, b);
            if (!zorlaKontrol && b.Emin && ocrHata == "")
            {
                // Aynı rapor (aynı öğrenci, tür, rapor tarihi) daha önce geldiyse: fotoğrafı PDF'iyle değiştir, yoksa tekrar kaydetme
                var (onceki, kontroller) = AyniRapor(k);
                if (onceki != null && !(onceki.Foto && !k.Foto))
                {
                    lock (kilit) dizin.Add(new RaporKayit { Id = YeniId(), Durum = "yok", Hash = hash, Neden = "aynı rapor zaten arşivde", Mesaj = ilk.Id, Eklendi = Simdi() });
                    DizinKaydet();
                    if (canli) { await tg.Tepki(ilk.Id, "👍"); await tg.Yanitla(ilk.Id, "Bu rapor zaten arşivde: " + Etiket(onceki)); }
                    else if (!aktarim) await EskiyeTepki(ilk.Id, "👍");
                    return "vardi";
                }
                if (onceki != null) FotoyuKaldir(onceki, k);
                foreach (var x in kontroller) FotoyuKaldir(x, k);
                Arsivle(k, pdf);
                try { VeliIsle(k, b); VeliKaydet(); } catch (Exception e) { Gunluk("Veli kaydı: " + e.Message); }
                bool degisti = onceki != null || kontroller.Count > 0;
                Olay((degisti ? "Fotoğrafın yerine PDF'i konuldu: " : "Arşivlendi: ") + Etiket(k) + (k.Isaret != "" ? " (incelenecek: " + k.Isaret + ")" : ""), k.Isaret != "" ? 2 : 1);
                if (k.Tc != "" && OgrenciListesi().Count > 0 && OgrenciBul(k.Tc) == null) Olay("Yeni öğrenci (listede yok): " + k.Ad + " · " + k.Tur, 1);
                if (canli) { await tg.Tepki(ilk.Id, "👍"); await tg.Yanitla(ilk.Id, "✅ Arşivlendi: " + Etiket(k) + (degisti ? " (önceki fotoğrafın yerine bu PDF konuldu)" : "")); }
                else if (!aktarim) await EskiyeTepki(ilk.Id, "👍");
                // Kontrolde bekleyen fotoğrafın 👀'ü 👍 olur
                if (!aktarim) foreach (var x in kontroller.Where(x => x.Mesaj > 0)) { await tg.Tepki(x.Mesaj, "👍"); await Task.Delay(800); }
            }
            else
            {
                k.Durum = "kontrol";
                k.Neden = zorlaKontrol ? "elle kontrole alındı" + (b.Eksik != "" ? " (" + b.Eksik + ")" : "") : ocrHata != "" ? ocrHata : b.Eksik;
                k.Metin = metin.Length > 4000 ? metin.Substring(0, 4000) : metin;
                k.Dosya = k.Id + ".pdf";
                Directory.CreateDirectory(Bekleyen);
                File.WriteAllBytes(Path.Combine(Bekleyen, k.Dosya), pdf);
                lock (kilit) dizin.Add(k);
                DizinKaydet();
                Olay("Kontrol bekliyor: " + (k.Ad != "" ? k.Ad : ilk.DosyaAdi != "" ? ilk.DosyaAdi : "fotoğraf") + " (" + k.Neden + ")", 2);
                if (canli) await tg.Tepki(ilk.Id, "👀");
                else if (!aktarim) await EskiyeTepki(ilk.Id, "👀");
            }
            return k.Durum == "kontrol" ? "kontrol" : "eklendi";
        }

        /// <summary>Arşivlenen ama bakılması gereken durumlar (kontrol listesinde "incelenecek" olarak görünür).</summary>
        static string Isaretler(RaporKayit k, RaporBilgi b)
        {
            var l = new List<string>();
            if (k.Tarih == "") l.Add("tarih yok");
            if (k.Tur == "ÇÖZGER" && !k.Surekli && k.Bitis == "") l.Add("süre bilinmiyor");
            if (k.Tur == "RAM" && !k.Surekli && k.Bitis == "" && k.Tarih == "") l.Add("süre bilinmiyor");
            if (!string.IsNullOrEmpty(k.Isaret)) l.AddRange(k.Isaret.Split(new[] { "; " }, StringSplitOptions.RemoveEmptyEntries));
            return string.Join("; ", l.Distinct());
        }

        /// <summary>Atlananlar listesine yazar (rapor değil / okunamadı / büyük dosya). Dosya verilirse 30 gün saklanır (kontrole alınabilsin).</summary>
        static void AtlananEkle(List<TgOge> p, string neden, string hash, byte[] dosya = null, string metin = null)
        {
            var ilk = p[0];
            var k = new RaporKayit
            {
                Id = YeniId(), Durum = "yok", Atlanan = true, Hash = hash, Neden = neden, Mesaj = ilk.Id, Mesajlar = string.Join(",", p.Select(o => o.Id)),
                Eklendi = Simdi(), Silindi = DateTime.Today.ToString("yyyy-MM-dd"), Gonderen = ilk.Gonderen ?? "", DosyaAdi = ilk.DosyaAdi ?? "",
                MesajTarihi = ilk.Tarih == default(DateTime) ? "" : ilk.Tarih.ToString("yyyy-MM-dd HH:mm"), Foto = !ilk.Pdf,
            };
            k.Metin = MetinOzeti(metin);
            if (dosya != null)
                try { Directory.CreateDirectory(AtlananKlasor); File.WriteAllBytes(Path.Combine(AtlananKlasor, k.Id + ".pdf"), dosya); k.Dosya = k.Id + ".pdf"; } catch { }
            lock (kilit) dizin.Add(k);
            DizinKaydet();
        }

        /// <summary>"Rapor değil" denilen dosya da 30 gün saklanır (panelde önizleme); 5 MB'tan büyükse saklanmaz (disk dolmasın).</summary>
        static byte[] OnizlemeKopyasi(byte[] pdf) => pdf != null && pdf.Length <= 5 * 1024 * 1024 ? pdf : null;

        /// <summary>Atlanan dosyanın ilk satırları (açmadan ne olduğu anlaşılsın): boşluklar sadeleşir, en çok 220 karakter.</summary>
        static string MetinOzeti(string metin)
        {
            if (string.IsNullOrWhiteSpace(metin)) return "";
            var t = System.Text.RegularExpressions.Regex.Replace(metin, @"\s+", " ").Trim();
            return t.Length > 220 ? t.Substring(0, 220).TrimEnd() + "…" : t;
        }

        /// <summary>Eski (geçmişten alınan) rapora yalnız tepki: yanıt yazılmaz. Telegram'ın sınırına takılmamak için aralıklı.</summary>
        static int eskiTepkiSayac;
        static async Task EskiyeTepki(int mesaj, string emoji)
        {
            await tg.Tepki(mesaj, emoji);
            await Task.Delay(2500);
            if (++eskiTepkiSayac % 20 == 0) await Task.Delay(20000); // her 20 tepkide bir uzun mola
        }

        /// <summary>
        /// Aynı rapor daha önce gelmiş mi: arşivde aynı öğrenci + tür + rapor tarihi; ayrıca aynı öğrencinin kontrol bekleyen
        /// fotoğrafları (TC'si ya da adı tutan, tarihi aynı ya da okunamamış).
        /// </summary>
        static (RaporKayit onceki, List<RaporKayit> kontroller) AyniRapor(RaporKayit k)
        {
            lock (kilit)
            {
                var anahtar = k.Anahtar();
                var onceki = k.Tarih == "" ? null : dizin.FirstOrDefault(x => (x.Durum == "guncel" || x.Durum == "eski") && x.Anahtar() == anahtar && x.Tur == k.Tur && x.Tarih == k.Tarih);
                var kontroller = k.Foto ? new List<RaporKayit>() : dizin.Where(x => x.Durum == "kontrol" && x.Foto && (x.Tur == "" || x.Tur == k.Tur)
                    && ((x.Tc != "" && x.Tc == k.Tc) || (x.Ad != "" && RaporOkuyucu.AdAnahtar(x.Ad) == RaporOkuyucu.AdAnahtar(k.Ad)))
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
                x.Durum = "yok"; x.Neden = "PDF'i geldi"; x.Silindi = DateTime.Today.ToString("yyyy-MM-dd");
                DizinKaydet();
            }
        }

        // ------------------------------------------------------------------ Gruptan sorgu
        static readonly Mantik.RaporSecimler secimler = new Mantik.RaporSecimler();
        const int EnCokSecenek = 10;

        /// <summary>
        /// "rapor osman kaya" / "ram 31997196308" / "çözger 9117904": öğrencinin en son raporu PDF olarak gruba yanıtlanır
        /// (rapor: RAM ve ÇÖZGER, ram: yalnız RAM, çözger: yalnız ÇÖZGER). Gruptaki herkes sorabilir.
        /// Ad: kelimelerin hepsi öğrencinin adında tam kelime olarak geçmeli (Türkçe harf ve büyük/küçük farkı yok). Rakam: TC ya da rapor no
        /// (öğrenci listesindeki eski rapor no dahil). Birden çok öğrenci çıkarsa rapor gitmez, numaralı liste yazılır; soran kişi numarayı yazar.
        /// 10'dan çok öğrenci çıkarsa daha açık yazılması istenir. Her sorgu erişim kaydına yazılır.
        /// </summary>
        static async Task SorguYanitla(TgOge q)
        {
            var ham = (q.Sorgu ?? "").Trim();
            if (RaporOkuyucu.AdAnahtar(ham).Replace(" ", "").Length < 3) return;
            var kim = SorguKim(q);
            var uyanlar = SorguBul(ham).OrderBy(x => x.ad, StringComparer.Create(new System.Globalization.CultureInfo("tr-TR"), true)).ToList();
            ErisimYaz(kim, "", "grup sorgusu", "\"" + ham + "\" → " + (uyanlar.Count == 0 ? "bulunamadı" : uyanlar.Count + " öğrenci"));
            // Bulunamadıysa yazı değil 🤷 tepkisi: "rapor geldi mi?" gibi sohbetler cevapla doldurulmasın
            if (uyanlar.Count == 0) { await tg.Tepki(q.Id, "🤷"); return; }
            Olay("Gruptan sorgu: \"" + ham + "\" (" + (q.Gonderen != "" ? q.Gonderen : "?") + ")", 0);
            secimler.Sil(q.GonderenId);
            if (uyanlar.Count == 1) { await RaporGonder(q, kim, uyanlar[0].ad, uyanlar[0].raporlar, q.SorguTurleri); return; }
            if (uyanlar.Count > EnCokSecenek)
            {
                await tg.Yanitla(q.Id, "🔍 " + uyanlar.Count + " öğrenci bulundu: " + string.Join(", ", uyanlar.Take(5).Select(x => x.ad)) + "…\nDaha açık yazın (ad soyad ya da TC).");
                return;
            }
            var liste = uyanlar.Select(x => new Mantik.RaporSecenek { Anahtar = x.anahtar, Ad = x.ad, Ek = SonRaporYazisi(x.raporlar) }).ToList();
            var (id, zaman) = await tg.Yanitla(q.Id, "🔍 " + liste.Count + " öğrenci bulundu, numarasını yazın:\n" + Mantik.RaporSecimler.Satirlar(liste));
            if (id > 0) secimler.Koy(q.GonderenId, q.SorguTurleri, liste, zaman, id);
        }

        /// <summary>Listeden numara yazıldı. Bekleyen listesi olmayanın yazdığı rakam sohbettir, yanıtlanmaz.</summary>
        static async Task SecimYanitla(TgOge q)
        {
            var s = secimler.Sec(q.GonderenId, q.Secim, q.Tarih, q.Id, out var turler);
            if (s == null) return;
            List<RaporKayit> raporlar;
            lock (kilit) raporlar = dizin.Where(k => (k.Durum == "guncel" || k.Durum == "eski") && k.Anahtar() == s.Anahtar).ToList();
            await RaporGonder(q, SorguKim(q), s.Ad, raporlar, turler);
        }

        static string SorguKim(TgOge q) => "Telegram: " + (q.Gonderen != "" ? q.Gonderen : "?");

        static string SonRaporYazisi(List<RaporKayit> l)
        {
            var t = l.Select(k => k.Tarih).Where(x => x != "").DefaultIfEmpty("").OrderBy(x => x, StringComparer.Ordinal).Last();
            return t != "" ? "son rapor " + TarihTr(t) : l.Count == 0 ? "raporu yok" : "rapor tarihi yok";
        }

        /// <summary>Öğrencinin istenen türlerdeki en son raporlarını mesaja yanıt olarak gönderir.</summary>
        static async Task RaporGonder(TgOge q, string kim, string ad, List<RaporKayit> raporlar, string[] turler)
        {
            bool gonderildi = false;
            foreach (var tur in turler)
            {
                var son = raporlar.Where(k => k.Tur == tur).OrderByDescending(k => k.Tarih).ThenByDescending(k => k.Eklendi).FirstOrDefault();
                if (son == null) continue;
                var c = DosyaOku(son);
                if (c.veri == null) continue;
                await tg.DosyaGonder(q.Id, c.ad, c.veri, son.Ad + " · " + son.Tur + (son.Tarih != "" ? " · rapor " + TarihTr(son.Tarih) : " · tarih yok") +
                    (son.Surekli ? " · süresiz" : son.Bitis != "" ? " · bitiş " + TarihTr(son.Bitis) : " · süre bilinmiyor") + (son.Tur == "RAM" && son.No != "" ? " · no " + son.No : ""));
                ErisimYaz(kim, "", "grup sorgusu: dosya gönderildi", son.Ad + " · " + son.Tur + " (" + Path.GetFileName(son.Dosya) + ")");
                gonderildi = true;
                await Task.Delay(900);
            }
            if (!gonderildi) await tg.Yanitla(q.Id, "📭 " + ad + ": arşivde " + (turler.Length == 1 ? turler[0] + " " : "") + "raporu yok.");
        }

        /// <summary>Sorguya uyan öğrenciler: (anahtar, ad, raporları). Öğrenci listesinde olup raporu olmayanlar da döner (boş rapor listesiyle).</summary>
        static List<(string anahtar, string ad, List<RaporKayit> raporlar)> SorguBul(string sorgu)
        {
            var aranan = RaporOkuyucu.AdAnahtar(sorgu);
            var kelimeler = aranan.Split(' ').Where(x => x != "").ToList();
            List<RaporKayit> l; lock (kilit) l = dizin.Where(k => k.Durum == "guncel" || k.Durum == "eski").ToList();
            var liste = OgrenciListesi();
            var gruplar = l.GroupBy(k => k.Anahtar()).ToDictionary(g => g.Key, g => g.ToList());
            var sonuc = new List<(string, string, List<RaporKayit>)>();
            bool rakam = aranan.Replace(" ", "").All(char.IsDigit);
            if (rakam)
            {
                var r = aranan.Replace(" ", "");
                var tc = new HashSet<string>();
                foreach (var g in gruplar) if (g.Key == r || g.Value.Any(k => k.No == r)) tc.Add(g.Key);
                foreach (var o in liste) if (o.Tc == r || o.No == r) tc.Add(o.Tc);
                foreach (var t in tc)
                {
                    gruplar.TryGetValue(t, out var rl);
                    var ad = rl?.OrderByDescending(k => k.Eklendi).First().Ad ?? liste.FirstOrDefault(o => o.Tc == t)?.TamAd ?? t;
                    sonuc.Add((t, ad, rl ?? new List<RaporKayit>()));
                }
                return sonuc;
            }
            bool Uyar(string ad) { var w = new HashSet<string>(RaporOkuyucu.AdAnahtar(ad).Split(' ')); return kelimeler.All(w.Contains); }
            foreach (var g in gruplar)
                if (g.Value.Any(k => Uyar(k.Ad))) sonuc.Add((g.Key, g.Value.OrderByDescending(k => k.Eklendi).First().Ad, g.Value));
            foreach (var o in liste)
                if (!gruplar.ContainsKey(o.Tc) && Uyar(o.TamAd)) sonuc.Add((o.Tc, o.TamAd, new List<RaporKayit>()));
            return sonuc;
        }

        /// <summary>
        /// Eksikleri tamamlar. Ad yazımı: öğrenci listesi (TC ile) en güvenilir; sonra arşivde PDF metninden / elle yazılmış ad;
        /// OCR'la okunmuş ilk yazım yeni gelen PDF'in yazımını ezmez. TC yoksa ad tek bir öğrenciye uyuyorsa TC.
        /// </summary>
        static void Tamamla(RaporBilgi b)
        {
            List<RaporKayit> l; lock (kilit) l = dizin.Where(k => k.Tc != "" && (k.Durum == "guncel" || k.Durum == "eski")).ToList();
            if (!b.TcGecerli && b.Ad != "")
            {
                var anahtar = RaporOkuyucu.AdAnahtar(b.Ad);
                var uyan = l.Where(k => RaporOkuyucu.AdAnahtar(k.Ad) == anahtar).Select(k => k.Tc)
                    .Concat(OgrenciListesi().Where(o => RaporOkuyucu.AdAnahtar(o.TamAd) == anahtar).Select(o => o.Tc)).Distinct().ToList();
                if (uyan.Count == 1) { b.Tc = uyan[0]; b.TcGecerli = true; }
            }
            if (!b.TcGecerli) return;
            if (OgrenciBul(b.Tc) != null) return; // listedeki yazım ListeyleKarsilastir'da konur
            int yeniGuven = b.Ocr ? 1 : 2;
            var bilinen = l.Where(k => k.Tc == b.Tc).OrderByDescending(k => Guven(k.AdKaynak)).ThenByDescending(k => k.Eklendi).FirstOrDefault();
            if (bilinen != null && (b.Ad == "" || Guven(bilinen.AdKaynak) >= yeniGuven)) b.Ad = bilinen.Ad; // aynı öğrenci hep aynı yazımla
        }

        static int Guven(string kaynak) => kaynak == "liste" ? 4 : kaynak == "elle" ? 3 : kaynak == "pdf" ? 2 : kaynak == "ocr" ? 1 : 2;

        // ================================================================== Arşive koyma
        /// <summary>
        /// Raporu ÇÖZGER / RAM klasörüne koyar; aynı öğrencinin daha eski raporu Eski klasörüne geçer.
        /// Önce yeni dosya yazılır, sonra eskiler taşınır; bir adım olmazsa yapılanlar geri alınır, dizin en son kaydedilir.
        /// </summary>
        static void Arsivle(RaporKayit k, byte[] pdf)
        {
            lock (kilit)
            {
                var kok = Kok();
                Directory.CreateDirectory(Yedek);
                var yedek = Path.Combine(Yedek, k.Hash + ".pdf");
                if (!File.Exists(yedek)) File.WriteAllBytes(yedek, pdf);
                k.DosyaHash = DosyaOzet(pdf);

                // TC'si yeni öğrenilen öğrenci: aynı adla TC'siz arşivlenmiş raporları bu TC'ye bağlanır
                if (k.Tc != "")
                    foreach (var x in dizin.Where(x => x.Tc == "" && x != k && (x.Durum == "guncel" || x.Durum == "eski" || x.Durum == "kontrol") && x.Ad != "" && RaporOkuyucu.AdAnahtar(x.Ad) == RaporOkuyucu.AdAnahtar(k.Ad)))
                        x.Tc = k.Tc;

                // Aynı öğrencinin aynı türdeki güncel raporları (RAM'de alt tür ayrı: destek eğitim / eğitim ortamı)
                var anahtar = k.Anahtar();
                var ayni = dizin.Where(x => x != k && x.Durum == "guncel" && x.Anahtar() == anahtar && x.Tur == k.Tur && (k.Tur != "RAM" || AltTurAyni(x.AltTur, k.AltTur))).ToList();
                bool dahaYeniVar = ayni.Any(x => string.CompareOrdinal(x.Tarih, k.Tarih) > 0);
                k.Durum = dahaYeniVar ? "eski" : "guncel";
                k.Dosya = YolBul(k);
                var tam = Path.Combine(kok, k.Dosya);
                Directory.CreateDirectory(Path.GetDirectoryName(tam));
                // 1) Yeni dosya (geçici addan)
                File.WriteAllBytes(tam + ".tmp", pdf);
                if (File.Exists(tam)) File.Replace(tam + ".tmp", tam, null, true);
                else File.Move(tam + ".tmp", tam);
                // 2) Eskiler Eski klasörüne; olmazsa geri al
                var tasinan = new List<(RaporKayit x, string eskiYol, string eskiDurum)>();
                try
                {
                    if (!dahaYeniVar)
                        foreach (var x in ayni)
                        {
                            tasinan.Add((x, x.Dosya, x.Durum));
                            x.Durum = "eski"; Tasi(x, kok, true);
                        }
                }
                catch (Exception e)
                {
                    foreach (var (x, eskiYol, eskiDurum) in tasinan)
                    {
                        try { var simdi = Path.Combine(kok, x.Dosya); var once = Path.Combine(kok, eskiYol); if (File.Exists(simdi) && !File.Exists(once)) File.Move(simdi, once); } catch { }
                        x.Dosya = eskiYol; x.Durum = eskiDurum;
                    }
                    try { File.Delete(tam); } catch { }
                    k.Durum = ""; k.Dosya = "";
                    throw new Exception("Arşive konamadı (eski rapor taşınamadı): " + e.Message);
                }
                if (!dizin.Contains(k)) dizin.Add(k);
                DizinKaydet();
            }
            yedekIste = true; // yeni rapor: tur bitince yedek bilgisayarına da kopyalanır
        }

        static bool AltTurAyni(string a, string b) => RaporOkuyucu.Katla(a ?? "") == RaporOkuyucu.Katla(b ?? "");

        static void Tasi(RaporKayit x, string kok, bool hataFirlat = false)
        {
            var eski = Path.Combine(kok, x.Dosya);
            x.Dosya = YolBul(x);
            var yeni = Path.Combine(kok, x.Dosya);
            Directory.CreateDirectory(Path.GetDirectoryName(yeni));
            try { if (File.Exists(eski) && !eski.Equals(yeni, StringComparison.OrdinalIgnoreCase)) File.Move(eski, yeni); }
            catch (Exception e) { Gunluk("Eskiye taşınamadı: " + e.Message); if (hataFirlat) throw; }
        }

        /// <summary>"ÇÖZGER\Zehra Özsoy (ÇÖZGER) - 02.06.2026.pdf", "Eski\RAM\Yunus Emre Kılıç (RAM) - 04.12.2025.pdf"</summary>
        static string YolBul(RaporKayit k)
        {
            var ad = k.Ad;
            // Aynı adlı iki farklı öğrenci karışmasın: TC'nin son 4 hanesi eklenir
            if (dizin.Any(x => x != k && x.Tc != k.Tc && x.Tc != "" && RaporOkuyucu.AdAnahtar(x.Ad) == RaporOkuyucu.AdAnahtar(k.Ad) && x.Durum != "yok"))
                ad += " " + (k.Tc.Length == 11 ? k.Tc.Substring(7) : "");
            // "Ad Soyad (RAM) - 04.12.2026.pdf" (Osman: alt tür yerine RAM / ÇÖZGER, tarih gün.ay.yıl). Tarih okunamadıysa arşiv tarihi değil "tarih yok".
            var ad2 = Temiz(ad) + " (" + k.Tur + ") - " + (k.Tarih != "" ? TarihTr(k.Tarih) : "tarih yok");
            var klasor = k.Durum == "eski" ? Path.Combine("Eski", k.Tur) : k.Tur;
            var yol = Path.Combine(klasor, ad2 + ".pdf");
            for (int i = 2; dizin.Any(x => x != k && x.Dosya.Equals(yol, StringComparison.OrdinalIgnoreCase) && x.Durum != "yok" && x.Durum != "kontrol"); i++)
                yol = Path.Combine(klasor, ad2 + " (" + i + ").pdf");
            return yol;
        }

        static string Temiz(string s) => new string(s.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? ' ' : c).ToArray()).Trim();

        public static string Kok()
        {
            string klasor;
            lock (kilit)
            {
                if (string.IsNullOrEmpty(ayar.Klasor)) { ayar.Klasor = VarsayilanKok(); AyarKaydet(); }
                klasor = ayar.Klasor;
            }
            bool yeni = !Directory.Exists(klasor);
            Directory.CreateDirectory(klasor);
            foreach (var a in new[] { "ÇÖZGER", "RAM", "Eski" }) Directory.CreateDirectory(Path.Combine(klasor, a));
            if (yeni || !kokKorundu) { try { KlasoruKoru(klasor); kokKorundu = true; } catch (Exception e) { Gunluk("Arşiv klasörü izni: " + e.Message); } }
            return klasor;
        }
        static bool kokKorundu;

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
        /// <summary>
        /// 1.9.0 öncesi denemelerde açılan "Raporlar" ağ paylaşımı (Herkes: okuma) izin denetimini atlıyordu: kaldırılır.
        /// Arşiv kökü yalnız SYSTEM ve Yöneticiler'e açık kalır; raporlar Raporlar penceresinden izinle açılır.
        /// </summary>
        static void PaylasimiKaldir()
        {
            if (sonPaylasim == "kapali") return;
            string mevcut = null;
            using (var s = new System.Management.ManagementObjectSearcher("SELECT Path FROM Win32_Share WHERE Name='" + PaylasimAdi + "'"))
                foreach (System.Management.ManagementObject m in s.Get()) mevcut = m["Path"] as string;
            if (mevcut != null && mevcut.TrimEnd('\\').Equals(Kok().TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                var (kod, cikti) = Komut("net", "share " + PaylasimAdi + " /delete /y");
                if (kod == 0) Olay("Arşivin ağ paylaşımı kapatıldı (raporlar yalnız Raporlar penceresinden, izinle açılır)", 0);
                else { Gunluk("net share /delete: " + cikti); return; }
            }
            try { KlasoruKoru(Kok()); kokKorundu = true; } catch (Exception e) { Gunluk("Arşiv klasörü izni: " + e.Message); return; }
            sonPaylasim = "kapali";
        }

        static (int, string) Komut(string exe, string arg)
        {
            var psi = new ProcessStartInfo(exe, arg) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
            using (var p = Process.Start(psi))
            {
                if (p == null) return (-1, "başlatılamadı");
                var outTask = p.StandardOutput.ReadToEndAsync();
                var errTask = p.StandardError.ReadToEndAsync();
                if (!p.WaitForExit(20000))
                {
                    try { p.Kill(); } catch { }
                    return (-1, "zaman aşımı");
                }
                try { Task.WaitAll(new Task[] { outTask, errTask }, 2000); } catch { }
                var o = (outTask.Status == TaskStatus.RanToCompletion ? outTask.Result : "")
                      + (errTask.Status == TaskStatus.RanToCompletion ? errTask.Result : "");
                return (p.ExitCode, o);
            }
        }

        /// <summary>Oturum dosyası ve yedekler: yalnız SYSTEM ve Yöneticiler (paylaşılmaz, kullanıcılar göremez).</summary>
        static void VeriKlasorunuKoru() => KlasoruKoru(Veri);

        /// <summary>Klasöre yalnız SYSTEM ve yöneticiler erişir (Telegram oturumu, öğrenci verisi, arşiv kökü). Miras alınan izinler kaldırılır.</summary>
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

        /// <summary>Kayıtlı hedef; masaüstündeki kısayol silinmişse boş döner (panel yeniden gönderir).</summary>
        public static string KisayolHedef() { try { return File.Exists(KisayolDosya) && File.Exists(KisayolLnk) ? File.ReadAllText(KisayolDosya).Trim() : ""; } catch { return ""; } }
        static string KisayolLnk => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), "Raporlar.lnk");

        /// <summary>
        /// Ortak masaüstüne "Raporlar" kısayolu koyar (Sem.exe /raporlar). hedef: "rapor bilgisayarının ip|adı|seviye"; boşsa kaldırır.
        /// </summary>
        public static void Kisayol(string hedef)
        {
            var lnk = KisayolLnk;
            if (string.IsNullOrWhiteSpace(hedef)) { try { File.Delete(lnk); } catch { } try { File.Delete(KisayolDosya); } catch { } try { File.Delete(EskiKisayolDosya); } catch { } return; }
            bool vardi = File.Exists(lnk) && KisayolHedef() != "";
            Directory.CreateDirectory(AjanAyar.OrtakKlasor);
            File.WriteAllText(KisayolDosya, hedef);
            try { File.Delete(EskiKisayolDosya); } catch { }
            if (!vardi)
            {
                try { File.Delete(lnk); } catch { }
                Kurulum.KisayolOlustur(lnk, AjanAyar.KurulumExe, "/raporlar", "ÇÖZGER ve RAM raporları");
                if (!File.Exists(lnk))
                {
                    try { File.Delete(KisayolDosya); } catch { }
                    Gunluk("Raporlar kısayolu oluşturulamadı: " + lnk);
                    throw new Exception("Masaüstüne \"Raporlar\" kısayolu konamadı.");
                }
                Gunluk("Raporlar kısayolu kondu: " + hedef);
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
                try
                {
                    var tmp = OlayDosya + ".tmp";
                    File.WriteAllLines(tmp, olaylar, Encoding.UTF8);
                    if (File.Exists(OlayDosya)) File.Replace(tmp, OlayDosya, null, true);
                    else File.Move(tmp, OlayDosya);
                }
                catch { }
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

        static string DosyaOzet(byte[] b) { using (var sha = SHA256.Create()) return BitConverter.ToString(sha.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }

        static string TarihTr(string iso) => iso.Length == 10 ? iso.Substring(8, 2) + "." + iso.Substring(5, 2) + "." + iso.Substring(0, 4) : iso;

        static string Etiket(RaporKayit k) =>
            k.Ad + " · " + k.Tur +
            (k.Surekli ? " · süresiz" : k.Bitis != "" ? " · bitiş " + TarihTr(k.Bitis) : SonGun(k.Tur, k.Tarih, k.Bitis, k.Surekli) is DateTime t ? " · yenileme " + t.ToString("dd.MM.yyyy") : " · süre bilinmiyor") +
            (k.Durum == "eski" ? " · daha yeni raporu var, Eski klasörüne kondu" : "");

        /// <summary>
        /// Raporun yenilenmesi gereken gün: bitiş yazıyorsa o; RAM'de bitiş yoksa rapor tarihinden bir yıl sonra (RAM her yıl yenilenir);
        /// süresiz ya da hesaplanamıyorsa null (süresiz için ayrıca Surekli bakılır). Panel de aynı hesabı kullanır.
        /// </summary>
        public static DateTime? SonGun(string tur, string tarih, string bitis, bool surekli)
        {
            if (surekli) return null;
            DateTime b;
            if (DateTime.TryParseExact(bitis ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out b)) return b;
            if (tur == "RAM" && DateTime.TryParseExact(tarih ?? "", "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out b)) return b.AddYears(1).AddDays(-1);
            return null;
        }

        /// <summary>Kalan gün; süresizse int.MaxValue, süre bilinmiyorsa null.</summary>
        static int? GunKaldi(RaporKayit k)
        {
            if (k.Surekli) return int.MaxValue;
            var s = SonGun(k.Tur, k.Tarih, k.Bitis, k.Surekli);
            return s == null ? (int?)null : (int)(s.Value.Date - DateTime.Today).TotalDays;
        }

        /// <summary>DURUM'a eklenen kısa özet: "acik;kontrol;yaklasan;gecen;arsiv;asama;hata;bilinmeyen;sahiplik;denetimSorun"</summary>
        /// <summary>
        /// Panelin listesi için: bu bilgisayarın diskinde duran arşiv ("rapor sayısı|son eklenme|çalışıyor 1/0"), arşiv yoksa boş.
        /// Durdurulmuş (başka bilgisayara geçilmiş) arşiv de görünür: yanlışlıkla yeni arşiv açılırsa buna geri dönülebilsin.
        /// </summary>
        public static string ArsivOzeti()
        {
            try
            {
                Yukle();
                int n; string son;
                lock (kilit)
                {
                    n = dizin.Count(k => k.Durum == "guncel" || k.Durum == "eski");
                    son = dizin.Where(k => !string.IsNullOrEmpty(k.Eklendi)).Select(k => k.Eklendi).OrderBy(x => x, StringComparer.Ordinal).LastOrDefault() ?? "";
                }
                return n == 0 ? "" : n + "|" + son + "|" + (ayar.Acik ? "1" : "0");
            }
            catch { return ""; }
        }

        /// <summary>
        /// Bu bilgisayarda duran (durdurulmuş) arşive geri döner: düzeltmeler, onaylar, içe aktarılanlar olduğu gibi kalır.
        /// kaynak: şu an çalışan rapor bilgisayarı (panel taşıma izni vermiştir). Telegram oturumu ve grup oradan alınır, o durur;
        /// aradaki raporlar Telegram'dan yeniden alınır (öbür bilgisayarın yanıt yazdıklarına yeniden yanıt yazılmaz).
        /// Kaynak yoksa (kapalı) arşiv açılır, Telegram'a panelden yeniden giriş yapılır.
        /// </summary>
        static Mesaj Devam(string kaynak)
        {
            lock (kilit) if (!dizin.Any(k => k.Durum == "guncel" || k.Durum == "eski")) return Mesaj.Hata("Bu bilgisayarda arşiv yok.");
            if (ayar.Acik) return Mesaj.Hata("Bu bilgisayardaki arşiv zaten çalışıyor.");
            var anahtar = AjanAyar.Oku().Anahtar;
            new Thread(() =>
            {
                try
                {
                    asama = "Arşive geri dönülüyor"; hata = "";
                    if (!string.IsNullOrEmpty(kaynak))
                    {
                        var a = Ag.Gonder(kaynak, anahtar, new Mesaj("RAPOR_TASI_AL") { ["yol"] = "ayar.json" }, 30000);
                        if (!a.Tamam) throw new Exception(a["aciklama"]);
                        var o = Json.Deserialize<RaporAyar>(Encoding.UTF8.GetString(a.Veri));
                        // Önce öbürü durur: Telegram bağlıyken oturum dosyası açık tutulur, okunamaz (1.9.15'te giriş bu yüzden gelmedi)
                        var b = Ag.Gonder(kaynak, anahtar, new Mesaj("RAPOR_BIRAK") { ["kenara"] = "1" }, 120000);
                        if (!b.Tamam) throw new Exception("Öbür bilgisayar durdurulamadı: " + b["aciklama"]);
                        Mesaj s = null; string oturumHata = "";
                        try { s = Ag.Gonder(kaynak, anahtar, new Mesaj("RAPOR_TASI_AL") { ["yol"] = "tg.session" }, 30000); if (!s.Tamam) oturumHata = s["aciklama"]; }
                        catch (Exception e0) { oturumHata = Kisa(e0); }
                        if (oturumHata != "" || string.IsNullOrEmpty(o.ApiHash)) Gunluk("Arşive dönüş: Telegram oturumu alınamadı: " + (oturumHata != "" ? oturumHata : "api_hash yok"));
                        lock (kilit)
                        {
                            if (s != null && s.Tamam && s.Veri != null && s.Veri.Length > 0 && !string.IsNullOrEmpty(o.ApiHash))
                            {
                                Directory.CreateDirectory(Veri);
                                File.WriteAllBytes(Oturum, s.Veri);
                                ayar.ApiId = o.ApiId; ayar.ApiHashSifreli = Koru(o.ApiHash); ayar.ApiHash = ""; ayar.Hesap = o.Hesap ?? "";
                            }
                            if (o.GrupId != 0 && o.GrupId != ayar.GrupId)
                            {
                                // Grup değişmiş: mesaj numaraları farklı; grup baştan taranır, aynı dosyalar özetinden tanınıp tekrar kaydedilmez
                                ayar.GrupId = o.GrupId; ayar.GrupAd = o.GrupAd; ayar.SonMesaj = 0; ayar.GecmisBitti = false; ayar.SessizSinir = 0;
                            }
                            else ayar.SessizSinir = Math.Max(ayar.SessizSinir, o.SonMesaj);
                            ayar.Sahiplik = Math.Max(ayar.Sahiplik + 1, o.Sahiplik);
                        }
                    }
                    lock (kilit) { ayar.Acik = true; kokKorundu = false; }
                    AyarKaydet();
                    asama = "Arşiv klasörü denetleniyor";
                    ArsiviDenetle();
                    int n; lock (kilit) n = dizin.Count(k => k.Durum == "guncel" || k.Durum == "eski");
                    Olay("Bu bilgisayardaki arşive geri dönüldü (" + n + " rapor, düzeltmeler korundu). Aradaki raporlar Telegram'dan alınıyor.", 1);
                    asama = "";
                    if (is_ != null) is_.Join(3000);
                    MotoruBaslat();
                }
                catch (Exception e) { asama = ""; hata = "Arşive dönülemedi: " + Kisa(e); Gunluk("Arşive dönüş: " + e); }
            }) { IsBackground = true }.Start();
            return Mesaj.Basari();
        }

        public static string KisaOzet()
        {
            Yukle();
            if (!ayar.Acik) return "";
            List<RaporKayit> g; lock (kilit) g = dizin.ToList();
            int kontrol = g.Count(k => k.Durum == "kontrol" || (k.Durum == "guncel" && k.Isaret != ""));
            var guncel = g.Where(k => k.Durum == "guncel").ToList();
            int yaklasan = guncel.Count(k => { var d = GunKaldi(k); return d != null && d >= 0 && d <= 30; });
            int gecen = guncel.Count(k => { var d = GunKaldi(k); return d != null && d < 0; });
            int bilinmeyen = guncel.Count(k => GunKaldi(k) == null);
            int arsiv = g.Count(k => k.Durum == "guncel" || k.Durum == "eski");
            var a = asama != "" ? (bekleme != "" ? bekleme : asama) : "";
            int sahiplik, denetimSay;
            lock (kilit) { sahiplik = ayar.Sahiplik; denetimSay = ayar.DenetimSorun.Count; }
            return "1;" + kontrol + ";" + yaklasan + ";" + gecen + ";" + arsiv + ";" + a.Replace(";", ",") + ";" + (hata != "" ? "1" : "0") + ";" + bilinmeyen + ";" + sahiplik + ";" + denetimSay;
        }

        static Mesaj Durum(string yetki)
        {
            var r = Mesaj.Basari();
            bool gorme = yetki == "gor";
            List<RaporKayit> l; List<RaporKayit> atl;
            int tekrarSay, sahiplik; List<string> denetimKopya;
            bool acik, gecmisBitti; string grupAd, hesap, klasor, yedekAd, sonYedek, sonDenetim; bool girisVar;
            lock (kilit)
            {
                l = dizin.Where(k => k.Durum != "yok" && !(gorme && k.Durum == "kontrol")).ToList();
                atl = gorme ? new List<RaporKayit>() : dizin.Where(k => k.Durum == "yok" && k.Atlanan).OrderByDescending(k => k.Eklendi).Take(400).ToList();
                acik = ayar.Acik; grupAd = ayar.GrupAd; hesap = ayar.Hesap;
                girisVar = File.Exists(Oturum) && ayar.ApiId != 0 && ayar.ApiHashSifreli != "";
                klasor = string.IsNullOrEmpty(ayar.Klasor) ? VarsayilanKok() : ayar.Klasor;
                gecmisBitti = ayar.GecmisBitti; yedekAd = ayar.YedekAd ?? ""; sonYedek = ayar.SonYedek ?? "";
                tekrarSay = ayar.Tekrar.Count; sahiplik = ayar.Sahiplik;
                sonDenetim = ayar.SonDenetim ?? "";
                denetimKopya = gorme ? new List<string>() : ayar.DenetimSorun.ToList();
            }
            string[] ol; lock (olaylar) ol = gorme ? new string[0] : olaylar.Skip(Math.Max(0, olaylar.Count - 40)).ToArray();
            var liste = OgrenciListesi();
            var egitim = liste.Where(o => o.Egitim != "").GroupBy(o => o.Tc).ToDictionary(x => x.Key, x => x.First().Egitim);
            var d = new Dictionary<string, object>
            {
                ["acik"] = acik, ["grup"] = grupAd, ["hesap"] = hesap, ["girisVar"] = girisVar,
                ["klasor"] = klasor, ["makine"] = Environment.MachineName,
                ["paylasim"] = "", ["paylasimDurum"] = sonPaylasim,
                ["bagli"] = bagli, ["asama"] = bekleme != "" ? bekleme : asama, ["ilerleme"] = ilerleme, ["toplam"] = toplam, ["hata"] = hata, ["atlanan"] = atlanan,
                ["sonKontrol"] = sonKontrol == DateTime.MinValue ? "" : sonKontrol.ToString("yyyy-MM-dd HH:mm"),
                ["gecmisBitti"] = gecmisBitti, ["girisAdimi"] = girisAdimi, ["yetki"] = yetki,
                ["yedekAd"] = yedekAd, ["sonYedek"] = sonYedek, ["yedekHata"] = yedekHata,
                ["tekrar"] = tekrarSay, ["sahiplik"] = sahiplik,
                ["listeSayisi"] = liste.Count, ["listeZaman"] = ListeZamani(),
                ["sonDenetim"] = sonDenetim, ["denetimSorun"] = denetimKopya,
                ["kayitlar"] = l.Select(k => new Dictionary<string, object>
                {
                    ["id"] = k.Id, ["durum"] = k.Durum, ["tur"] = k.Tur, ["alt"] = k.AltTur, ["ad"] = k.Ad, ["tc"] = k.Tc, ["no"] = k.No,
                    ["tarih"] = k.Tarih, ["bitis"] = k.Bitis, ["surekli"] = k.Surekli, ["dosya"] = k.Dosya, ["eklendi"] = k.Eklendi,
                    ["gonderen"] = k.Gonderen, ["neden"] = k.Neden, ["metin"] = k.Durum == "kontrol" || k.Atlanan ? k.Metin : "",
                    ["isaret"] = gorme ? "" : k.Isaret, ["egitim"] = k.Tc != "" && egitim.TryGetValue(k.Tc, out var e) ? e : (k.Tc != "" && liste.Count > 0 ? "Yeni öğrenci" : ""),
                }).ToList(),
                ["atlananlar"] = atl.Select(k => new Dictionary<string, object>
                {
                    ["id"] = k.Id, ["neden"] = k.Neden, ["gonderen"] = k.Gonderen, ["dosya"] = k.DosyaAdi, ["tarih"] = k.MesajTarihi != "" ? k.MesajTarihi : k.Eklendi,
                    ["yoksay"] = k.YokSay, ["foto"] = k.Foto, ["metin"] = gorme ? "" : (k.Metin ?? ""), ["var"] = (k.Dosya != "" && File.Exists(Path.Combine(AtlananKlasor, k.Dosya))) || k.Mesaj > 0,
                }).ToList(),
                ["ogrenciler"] = yetki != "tam" && yetki != "yonet" ? new List<Dictionary<string, object>>() : liste.Select(o => new Dictionary<string, object> { ["tc"] = o.Tc, ["ad"] = o.TamAd, ["no"] = o.No, ["egitim"] = o.Egitim }).ToList(),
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
                if (m["adim"] == "telefon" && !DurdurVeKilitle()) return Mesaj.Hata("Rapor arşivi şu an meşgul; biraz sonra tekrar deneyin.");
                if (m["adim"] != "telefon") tgKilit.Wait();
                try
                {
                    return Calistir(async () =>
                    {
                        var r = Mesaj.Basari();
                        if (m["adim"] == "telefon")
                        {
                            int id; if (!int.TryParse(m["api_id"].Trim(), out id) || m["api_hash"].Trim().Length < 20) return Mesaj.Hata("api_id ya da api_hash hatalı görünüyor.");
                            // Motor durdu (oturum dosyası tek elden kullanılır)
                            try { tg?.Dispose(); } catch { } tg = null;
                            try { kurulumTg?.Dispose(); } catch { }
                            try { File.Delete(Oturum); } catch { }
                            var hash = m["api_hash"].Trim();
                            lock (kilit) { ayar.ApiId = id; ayar.ApiHashSifreli = Koru(hash); ayar.ApiHash = ""; }
                            AyarKaydet();
                            kurulumTg = new RaporTelegram(Oturum, id, hash);
                            girisAdimi = await kurulumTg.GirisAdimi(m["deger"].Trim().Replace(" ", ""), true);
                        }
                        else
                        {
                            if (kurulumTg == null) return Mesaj.Hata("Önce telefon numarasını girin.");
                            girisAdimi = await kurulumTg.GirisAdimi(m["deger"].Trim(), false);
                        }
                        if (girisAdimi == "") { lock (kilit) ayar.Hesap = kurulumTg.Hesap; AyarKaydet(); Olay("Telegram'a giriş yapıldı: " + ayar.Hesap, 1); }
                        r["sonraki"] = girisAdimi; r["hesap"] = ayar.Hesap;
                        return r;
                    });
                }
                finally { tgKilit.Release(); }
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
                        if (t == null)
                        {
                            var hash = ApiHash();
                            if (hash == "") throw new Exception("Telegram'a giriş yapılmamış.");
                            t = new RaporTelegram(Oturum, ayar.ApiId, hash); gecici = true;
                            if (!await t.Baglan()) { t.Dispose(); throw new Exception("Telegram'a giriş yapılmamış."); }
                        }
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
            if (!DurdurVeKilitle()) return Mesaj.Hata("Rapor arşivi şu an meşgul; biraz sonra tekrar deneyin.");
            try
            {
                try { kurulumTg?.Dispose(); } catch { } kurulumTg = null;
                try { tg?.Dispose(); } catch { } tg = null;
                lock (kilit)
                {
                    bool degisti = ayar.GrupId != id;
                    ayar.GrupId = id; ayar.GrupAd = m["ad"]; ayar.Acik = true;
                    // Eski raporlar istenmediyse: gruptaki son mesaj numarası motorun ilk turunda alınır (ikinci bir Telegram bağlantısı açılmaz)
                    if (degisti) { ayar.GecmisBitti = m["gecmis"] != "1"; ayar.SonMesaj = ayar.GecmisBitti ? -1 : 0; }
                    // Aynı grup "eski raporları da al" ile yeniden seçilirse geçmiş baştan taranır (daha önce taranmadıysa hiç taranamıyordu).
                    // Önceden arşivlenen mesajlar tekrar işlenmez (mesaj numarasıyla atlanır).
                    else if (m["gecmis"] == "1" && ayar.GecmisBitti) ayar.GecmisBitti = false;
                }
                AyarKaydet();
            }
            finally { tgKilit.Release(); }
            Olay("Grup seçildi: " + ayar.GrupAd + (ayar.GecmisBitti ? ". Bundan sonra gelen raporlar arşivlenecek." : ". Eski raporlar arşivleniyor."), 0);
            Kok();
            if (is_ != null) is_.Join(3000);
            MotoruBaslat();
            return Mesaj.Basari();
        }

        // ------------------------------------------------------------------ Onay / düzeltme / kaldırma
        /// <summary>
        /// Kontrol bekleyen raporu onaylar ya da arşivdeki raporu düzeltir (tür, ad, TC, tarihler).
        /// "yoksay": rapor değil sayılır (dosya 30 gün atlananlarda durur, "Geri al" ile döner); "tamam": incelenecek işaretini kaldırır.
        /// </summary>
        static Mesaj Karar(Mesaj m)
        {
            RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == m["id"]);
            if (k == null) return Mesaj.Hata("Rapor bulunamadı (başka bir yerden işlenmiş olabilir).");
            if (m["islem"] == "yoksay")
            {
                if (k.Durum != "kontrol") return Mesaj.Hata("Yalnız kontrol bekleyen rapor yok sayılabilir.");
                lock (kilit)
                {
                    try
                    {
                        Directory.CreateDirectory(AtlananKlasor);
                        var kaynak = Path.Combine(Bekleyen, k.Dosya); var hedef = Path.Combine(AtlananKlasor, k.Id + ".pdf");
                        if (File.Exists(kaynak)) { if (File.Exists(hedef)) File.Replace(kaynak, hedef, null, true); else File.Move(kaynak, hedef); }
                        k.Dosya = k.Id + ".pdf";
                    }
                    catch (Exception e) { Gunluk("Yok sayılan dosya taşınamadı: " + e.Message); }
                    k.Durum = "yok"; k.Atlanan = true; k.YokSay = true; k.Neden = "panelde rapor değil denildi"; k.Silindi = DateTime.Today.ToString("yyyy-MM-dd");
                    if (k.MesajTarihi == "") k.MesajTarihi = k.Eklendi;
                }
                DizinKaydet();
                Olay("Rapor değil olarak işaretlendi (30 gün içinde Atlananlar'dan geri alınabilir)", 0);
                return Mesaj.Basari();
            }
            if (m["islem"] == "tamam")
            {
                lock (kilit) { k.Isaret = ""; k.Incelendi = true; }
                DizinKaydet();
                Olay("İncelendi: " + k.Ad + " · " + k.Tur, 0);
                return Mesaj.Basari();
            }
            var tur = m["tur"]; var ad = RaporOkuyucu.AdDuzelt(m["ad"].Trim()); var tc = m["tc"].Trim();
            if (tur != "ÇÖZGER" && tur != "RAM") return Mesaj.Hata("Tür seçin.");
            if (ad.Split(' ').Length < 2) return Mesaj.Hata("Ad soyad yazın.");
            if (tc != "" && !RaporOkuyucu.TcDogru(tc)) return Mesaj.Hata("TC kimlik numarası geçersiz.");
            if (tc == "")
            {
                // TC bilinmiyorsa aynı adlı öğrencinin TC'si (arşivden ya da öğrenci listesinden); o da yoksa ada göre anahtar
                var anahtar = RaporOkuyucu.AdAnahtar(ad);
                lock (kilit) tc = dizin.Where(x => x.Tc != "" && RaporOkuyucu.AdAnahtar(x.Ad) == anahtar).Select(x => x.Tc).FirstOrDefault() ?? "";
                if (tc == "") { var o = OgrenciListesi().Where(x => RaporOkuyucu.AdAnahtar(x.TamAd) == anahtar).ToList(); if (o.Count == 1) tc = o[0].Tc; }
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
                    }
                }
            }
            catch (Exception e) { return Mesaj.Hata("Dosya okunamadı: " + e.Message); }
            bool kontroldu = k.Durum == "kontrol";
            var eskiDosya = k.Dosya; var eskiDurum = k.Durum;
            lock (kilit)
            {
                k.Tur = tur; k.Ad = ad; k.Tc = tc; k.AdKaynak = "elle";
                k.AltTur = tur == "RAM" ? RaporOkuyucu.AltTurNormal(m["alt"]) : "";
                if (m.Alan.ContainsKey("no")) k.No = Mantik.Bicim.RaporNo(m["no"]);
                k.Tarih = m["tarih"]; k.Bitis = m["bitis"]; k.Surekli = m["surekli"] == "1";
                k.Neden = ""; k.Metin = ""; k.Durum = "";
                // Elle düzeltilen: liste uyuşmazlığı yeniden bakılır; tarih/süre eksikse işaret kalır
                k.Isaret = "";
                ListeyleKarsilastir(k, null);
                k.Isaret = Isaretler(k, null);
            }
            try
            {
                if (!kontroldu)
                {
                    // Eski dosya, yenisi yazıldıktan sonra silinir (yer değişmediyse Arsivle üstüne yazar)
                    Arsivle(k, pdf);
                    if (!eskiDosya.Equals(k.Dosya, StringComparison.OrdinalIgnoreCase)) try { File.Delete(Path.Combine(Kok(), eskiDosya)); } catch { }
                }
                else Arsivle(k, pdf);
            }
            catch (Exception e)
            {
                lock (kilit) { k.Durum = eskiDurum; k.Dosya = eskiDosya; }
                return Mesaj.Hata(e.Message);
            }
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

        /// <summary>Raporu arşivden kaldırır (yanlışlıkla gelen dosya). Dosya Sem'in silinenler klasörüne taşınır (30 gün).</summary>
        static Mesaj Kaldir(string id)
        {
            RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == id);
            if (k == null) return Mesaj.Hata("Rapor bulunamadı.");
            lock (kilit)
            {
                Directory.CreateDirectory(Silinen);
                var kaynak = k.Durum == "kontrol" ? Path.Combine(Bekleyen, k.Dosya) : Path.Combine(Kok(), k.Dosya);
                try
                {
                    if (File.Exists(kaynak))
                    {
                        File.Copy(kaynak, Path.Combine(Silinen, DateTime.Now.ToString("yyyyMMdd-HHmm") + " " + Path.GetFileName(kaynak)), true);
                        File.Delete(kaynak);
                    }
                }
                catch (Exception e) { return Mesaj.Hata("Dosya silinemedi (başka bir programda açık olabilir): " + e.Message); }
                bool guncelDi = k.Durum == "guncel";
                k.Durum = "yok"; k.Neden = "panelden kaldırıldı"; k.Silindi = DateTime.Today.ToString("yyyy-MM-dd");
                // Güncel rapor kaldırıldıysa aynı öğrencinin en yeni eski raporu tekrar güncel olur
                if (guncelDi)
                {
                    var anahtar = k.Anahtar();
                    var once = dizin.Where(x => x.Durum == "eski" && x.Anahtar() == anahtar && x.Tur == k.Tur && (k.Tur != "RAM" || AltTurAyni(x.AltTur, k.AltTur))).OrderByDescending(x => x.Tarih).FirstOrDefault();
                    if (once != null) { once.Durum = "guncel"; Tasi(once, Kok()); }
                }
                DizinKaydet();
            }
            Olay("Arşivden kaldırıldı: " + k.Ad + " · " + k.Tur, 0);
            return Mesaj.Basari();
        }

        /// <summary>Raporun dosyası (kontrol bekleyen ya da arşivdeki; yoksa gizli yedekten).</summary>
        static (string ad, byte[] veri) DosyaOku(RaporKayit k)
        {
            var yol = k.Durum == "kontrol" ? Path.Combine(Bekleyen, k.Dosya) : k.Durum == "yok" ? Path.Combine(AtlananKlasor, k.Dosya) : Path.Combine(Kok(), k.Dosya);
            if (k.Dosya == "" || !File.Exists(yol)) yol = Path.Combine(Yedek, k.Hash + ".pdf");
            if (!File.Exists(yol)) return (null, null);
            var uz = Path.GetExtension(yol); if (uz == "") uz = ".pdf";
            var ad = k.Durum == "kontrol" ? "Kontrol - " + (k.Ad != "" ? k.Ad : k.Id) + ".pdf" : k.Durum == "yok" ? "Atlanan - " + (k.DosyaAdi != "" ? Path.GetFileNameWithoutExtension(k.DosyaAdi) : k.Id) + uz : Path.GetFileName(k.Dosya);
            return (ad, File.ReadAllBytes(yol));
        }

        /// <summary>
        /// Kopyası saklanmamış atlanan dosya (eski sürümlerden kalanlar, büyük/OCR'siz atlananlar): önizleme istenince Telegram'dan
        /// mesaj numarasıyla yeniden indirilir; 5 MB'a kadar olanı 30 gün saklanır, bir daha indirilmez (Osman 1.9.8).
        /// </summary>
        static string AtlananiIndir(RaporKayit k)
        {
            if (k.Mesaj <= 0 || !bagli) return null;
            var ids = (k.Mesajlar != "" ? k.Mesajlar : k.Mesaj.ToString()).Split(',').Select(s => { int.TryParse(s, out var i); return i; }).Where(i => i > 0).Take(1).ToList();
            string gecici = null;
            try
            {
                Calistir(async () =>
                {
                    if (!await tgKilit.WaitAsync(TimeSpan.FromSeconds(40))) return;
                    try
                    {
                        if (tg == null) return;
                        var l = await tg.MesajlarAl(ids);
                        var o = l.FirstOrDefault(); if (o == null) return;
                        var veri = await tg.Indir(o);
                        if (veri == null || veri.Length == 0) return;
                        var uz = o.Pdf ? ".pdf" : Path.GetExtension(o.DosyaAdi ?? "").ToLowerInvariant();
                        if (uz != ".png" && uz != ".jpeg" && uz != ".jpg" && uz != ".pdf") uz = ".jpg";
                        Directory.CreateDirectory(AtlananKlasor);
                        var ad = k.Id + uz;
                        var yol = Path.Combine(AtlananKlasor, ad);
                        File.WriteAllBytes(yol, veri);
                        lock (kilit) k.Dosya = ad;
                        DizinKaydet();
                        // 5 MB'tan büyükse bu seferlik gösterilir, sonra silinir (disk dolmasın)
                        if (veri.Length > 5 * 1024 * 1024) gecici = yol;
                    }
                    finally { tgKilit.Release(); }
                });
            }
            catch (Exception e) { Gunluk("Atlanan önizleme indirilemedi (" + k.Id + "): " + e.Message); }
            return gecici;
        }

        static Mesaj DosyaVer(string id, string kim, string kullanici, string amac)
        {
            RaporKayit k; lock (kilit) k = dizin.FirstOrDefault(x => x.Id == id);
            if (k == null) return Mesaj.Hata("Rapor bulunamadı.");
            var (ad, veri) = DosyaOku(k);
            string gecici = null;
            if (veri == null && k.Durum == "yok") { gecici = AtlananiIndir(k); (ad, veri) = DosyaOku(k); }
            if (gecici != null)
            {
                try { File.Delete(gecici); } catch { }
                lock (kilit) if (k.Dosya != "" && gecici.EndsWith(k.Dosya)) k.Dosya = "";
                DizinKaydet();
            }
            if (veri == null) return Mesaj.Hata(k.Durum == "yok" ? (bagli ? "Dosya Telegram'da bulunamadı (mesaj silinmiş olabilir)." : "Dosya saklanmamış; Telegram bağlantısı kurulunca açılabilir.") : "Dosya bulunamadı.");
            var islem = amac == "yazdir" ? "yazdırdı" : amac == "kaydet" ? "masaüstüne kaydetti" : amac == "kontrol" ? "kontrol için açtı" : "açtı";
            ErisimYaz(kim, kullanici, islem, (k.Ad != "" ? k.Ad : "?") + " · " + (k.Tur != "" ? k.Tur : "?") + (k.Tc != "" ? " · TC " + k.Tc : "") + " (" + ad + ")");
            var r = Mesaj.Basari();
            r["ad"] = ad;
            r.Veri = veri;
            return r;
        }

        static Mesaj Kapat(bool cikis)
        {
            if (!DurdurVeKilitle()) return Mesaj.Hata("Rapor arşivi şu an meşgul; biraz sonra tekrar deneyin.");
            try
            {
                if (cikis) { try { Calistir(async () => { var t = tg ?? kurulumTg; if (t != null) await t.Cikis(); }); } catch { } }
                try { tg?.Dispose(); } catch { } tg = null;
                try { kurulumTg?.Dispose(); } catch { } kurulumTg = null;
                if (cikis) { try { File.Delete(Oturum); } catch { } }
                lock (kilit) { if (cikis) { ayar.Hesap = ""; ayar.ApiHashSifreli = ""; } ayar.Acik = false; }
                AyarKaydet();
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
        /// <summary>
        /// Kopyalanacak dosyalar: "yol|boyut|değişme". Silinenler, atlananlar, geçici dosyalar ve Telegram oturumu gönderilmez
        /// (oturum ve api_hash yalnız rapor bilgisayarında durur; yedekten kurulunca Telegram'a yeniden girilir).
        /// </summary>
        static List<string> VeriListesi(string kok)
        {
            var l = new List<string>();
            if (!Directory.Exists(kok)) return l;
            foreach (var f in Directory.GetFiles(kok, "*", SearchOption.AllDirectories))
            {
                var g = f.Substring(kok.Length).TrimStart('\\', '/');
                if (!YedeklenirMi(g)) continue;
                var fi = new FileInfo(f);
                l.Add(g + "|" + fi.Length + "|" + fi.LastWriteTimeUtc.Ticks / TimeSpan.TicksPerSecond); // saniye: dosya sistemlerinin hassasiyeti farklı
            }
            return l;
        }

        static bool YedeklenirMi(string g)
        {
            var k = g.ToLowerInvariant();
            return !(k.StartsWith("silinen") || k.StartsWith("atlanan") || k.EndsWith(".tmp") || k.EndsWith(".gelen") || k.StartsWith("tg.session") || k.StartsWith("erisim-"));
        }

        /// <summary>
        /// Rapor bilgisayarı: yeni ya da değişen dosyaları yedek bilgisayarına gönderir (10 dakikada bir, değişiklik yoksa yalnız liste).
        /// Kapalıysa sonraki tura kalır; adres değiştiyse adıyla bulunur. Yedek bilgisayarı artık kendisi rapor bilgisayarıysa
        /// (yedekten kurulmuş, sahiplik numarası büyük) bu bilgisayar durur.
        /// </summary>
        static void Yedekle()
        {
            bool acik; string yedekAd, ip; int sahiplik;
            lock (kilit) { acik = ayar.Acik; yedekAd = ayar.YedekAd; ip = ayar.YedekIp; sahiplik = ayar.Sahiplik; }
            if (!acik || string.IsNullOrEmpty(yedekAd)) return;
            var anahtar = AjanAyar.Oku().Anahtar;
            Mesaj c;
            var liste = new Mesaj("RAPOR_YEDEK_LISTE") { ["sahiplik"] = sahiplik.ToString() };
            try { c = Ag.Gonder(ip, anahtar, liste, 15000); }
            catch
            {
                var k = Kesif.Sor(1500).FirstOrDefault(x => x.Ad.Equals(yedekAd, StringComparison.OrdinalIgnoreCase));
                if (k == null) { yedekHata = yedekAd + " kapalı (açılınca yedeklenir)"; return; }
                ip = k.Ip; lock (kilit) ayar.YedekIp = ip; AyarKaydet();
                c = Ag.Gonder(ip, anahtar, liste, 15000);
            }
            if (!c.Tamam)
            {
                int s;
                if (c["aciklama"].StartsWith("SAHIPLIK:") && int.TryParse(c["aciklama"].Substring(9), out s)) { SahiplikGordu(s, yedekAd); return; }
                throw new Exception(c["aciklama"].Contains("Bilinmeyen") ? yedekAd + " bilgisayarındaki Sem güncellenmeli" : c["aciklama"]);
            }
            YedekErisimAl(ip, anahtar);
            var orada = new HashSet<string>(Encoding.UTF8.GetString(c.Veri ?? new byte[0]).Split('\n').Where(x => x != ""));
            var gidecek = VeriListesi(Veri).Where(x => !orada.Contains(x)).ToList();
            int n = 0;
            foreach (var x in gidecek)
            {
                if (!calisiyor) return;
                var p = x.Split('|'); var tam = Path.Combine(Veri, p[0]);
                byte[] b; try { lock (kilit) b = File.ReadAllBytes(tam); } catch { continue; }
                if (p[0].Equals("ayar.json", StringComparison.OrdinalIgnoreCase)) b = YedekAyari(); // api_hash'siz
                var y = Ag.Gonder(ip, anahtar, new Mesaj("RAPOR_YEDEK_YAZ") { ["yol"] = p[0], ["zaman"] = p[2], Veri = b }, 60000);
                if (!y.Tamam) throw new Exception(y["aciklama"]);
                n++;
            }
            lock (kilit) ayar.SonYedek = Simdi();
            yedekHata = ""; AyarKaydet();
            if (n > 0) Gunluk("Yedek: " + n + " dosya " + yedekAd + " bilgisayarına kopyalandı");
        }

        /// <summary>Yedeğe giden ayar: api kimliği ve şifreli api_hash çıkarılır (başka bilgisayarda zaten çözülemez).</summary>
        static byte[] YedekAyari()
        {
            RaporAyar kopya;
            lock (kilit) kopya = Json.Deserialize<RaporAyar>(Json.Serialize(ayar));
            kopya.ApiHash = ""; kopya.ApiHashSifreli = ""; kopya.ApiId = 0;
            return new UTF8Encoding(false).GetBytes(Json.Serialize(kopya));
        }

        static Mesaj YedekYaz(string g, byte[] veri, string zaman)
        {
            var kokTam = Path.GetFullPath(YedekKopya) + Path.DirectorySeparatorChar;
            var tam = Path.GetFullPath(Path.Combine(YedekKopya, g ?? ""));
            if (!tam.StartsWith(kokTam, StringComparison.OrdinalIgnoreCase) || veri == null) return Mesaj.Hata("Geçersiz yol");
            // Yasak dosya denetimi yol çözüldükten sonra yapılır (".\tg.session" ya da "a\..\erisim-..." gibi yazımlar atlatamasın)
            if (!YedeklenirMi(tam.Substring(kokTam.Length))) return Mesaj.Basari(); // oturum vb. yedeğe yazılmaz
            Directory.CreateDirectory(Path.GetDirectoryName(tam));
            File.WriteAllBytes(tam + ".tmp", veri);
            if (File.Exists(tam)) File.Replace(tam + ".tmp", tam, null, true); else File.Move(tam + ".tmp", tam);
            long t; if (long.TryParse(zaman, out t)) File.SetLastWriteTimeUtc(tam, new DateTime(t * TimeSpan.TicksPerSecond, DateTimeKind.Utc));
            return Mesaj.Basari();
        }

        /// <summary>Yedek bilgisayarı: kopyadaki bir dosya (rapor bilgisayarı bütünlük denetiminde bozuk/kayıp dosyayı buradan geri alır).</summary>
        static Mesaj YedekAl(string g)
        {
            var tam = Path.GetFullPath(Path.Combine(YedekKopya, g ?? ""));
            if (!tam.StartsWith(Path.GetFullPath(YedekKopya) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || !File.Exists(tam)) return Mesaj.Hata("Yedekte yok");
            var r = Mesaj.Basari(); r.Veri = File.ReadAllBytes(tam); return r;
        }

        static string YedekZamani() { var f = Path.Combine(YedekKopya, "dizin.json"); return File.Exists(f) ? File.GetLastWriteTime(f).ToString("yyyy-MM-dd HH:mm") : ""; }

        // ------------------------------------------------------------------ Başka bilgisayara taşıma
        /// <summary>Eski ana bilgisayar: taşınacak dosyaların listesi (ayar, dizin, oturum, yedekler, bekleyenler, erişim kaydı).</summary>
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
            var r = Mesaj.Basari();
            if (g.Equals("ayar.json", StringComparison.OrdinalIgnoreCase))
            {
                // api_hash bu bilgisayara bağlı şifreyle saklanıyor: yeni bilgisayar kendi şifresiyle saklasın diye (şifreli kanalda) açık gönderilir
                RaporAyar kopya; lock (kilit) kopya = Json.Deserialize<RaporAyar>(Json.Serialize(ayar));
                kopya.ApiHash = ApiHash(); kopya.ApiHashSifreli = ""; kopya.Sahiplik = ayar.Sahiplik + 1;
                r.Veri = new UTF8Encoding(false).GetBytes(Json.Serialize(kopya));
            }
            else
            {
                // Telegram bağlıyken oturum dosyası yazmaya açık durur: paylaşımlı okunur
                using (var fs = new FileStream(tam, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                using (var ms = new MemoryStream()) { fs.CopyTo(ms); r.Veri = ms.ToArray(); }
            }
            return r;
        }

        /// <summary>Eski ana bilgisayar: motoru durdurur; oturum dosyasını bırakır (artık yeni bilgisayar kullanır).</summary>
        static Mesaj Birak(bool kenara = false)
        {
            if (!DurdurVeKilitle()) return Mesaj.Hata("Rapor arşivi şu an meşgul; biraz sonra tekrar deneyin.");
            try
            {
                try { tg?.Dispose(); } catch { } tg = null;
                lock (kilit) ayar.Acik = false;
                AyarKaydet();
                try { File.Delete(Oturum); } catch { }
            }
            finally { tgKilit.Release(); }
            tasima = null;
            try { Komut("net", "share " + PaylasimAdi + " /delete /y"); } catch { }
            if (kenara) { KenaraAl(); Olay("Rapor arşivi önceki bilgisayara geri döndü; buradaki kopya ayrı klasörde saklandı.", 0); }
            else Olay("Rapor arşivi başka bilgisayara taşındı. Buradaki klasör yerinde bırakıldı (eski kopya).", 0);
            return Mesaj.Basari();
        }

        /// <summary>Veri klasörünün o anki hâlini silmeden ayrı klasöre kopyalar ("rapor-onceki-tarih"); yolunu döndürür.</summary>
        static string OncekiniSakla()
        {
            var hedef = Veri + "-onceki-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
            foreach (var f in Directory.GetFiles(Veri, "*", SearchOption.AllDirectories))
            {
                var y = Path.Combine(hedef, f.Substring(Veri.Length).TrimStart('\\', '/'));
                Directory.CreateDirectory(Path.GetDirectoryName(y));
                try { File.Copy(f, y, true); } catch (Exception e) { Gunluk("Önceki arşiv kopyalanamadı: " + f + " " + e.Message); }
            }
            try { KlasoruKoru(hedef); } catch { }
            return hedef;
        }

        /// <summary>
        /// Terk edilen arşiv (başka bilgisayardaki eski arşive geri dönüldü): silinmez, ayrı klasöre konur; burası boş arşiv olur.
        /// Böylece panel bu bilgisayarı "eski arşiv var" diye göstermez. Yedek bilgisayarı görevi (yedek kaynağı) korunur.
        /// </summary>
        static void KenaraAl()
        {
            try
            {
                lock (kilit)
                {
                    var eski = ayar;
                    var yol = OncekiniSakla();
                    foreach (var f in new[] { DizinDosya, AyarDosya, OlayDosya }) try { File.Delete(f); } catch { }
                    ayar = null; dizin = null; lock (olaylar) olaylar.Clear(); Yukle();
                    ayar.PanelAd = eski.PanelAd; ayar.YedekKaynak = eski.YedekKaynak; ayar.YedekSahiplik = eski.YedekSahiplik; ayar.Sahiplik = eski.Sahiplik;
                    AyarKaydet();
                    Gunluk("Terk edilen arşiv saklandı: " + yol);
                }
            }
            catch (Exception e) { Gunluk("Arşiv kenara alınamadı: " + e.Message); }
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
                    var geciciTam = Path.GetFullPath(gecici) + Path.DirectorySeparatorChar;
                    foreach (var g in dosyalar)
                    {
                        // Kaynaktan gelen yol geçici klasörün dışına çıkamaz ("..\" ile sistem dosyası yazılamasın)
                        var hedef = Path.GetFullPath(Path.Combine(gecici, g));
                        if (!hedef.StartsWith(geciciTam, StringComparison.OrdinalIgnoreCase)) throw new Exception("Geçersiz dosya yolu: " + g);
                        var c = Ag.Gonder(kaynak, anahtar, new Mesaj("RAPOR_TASI_AL") { ["yol"] = g }, 60000);
                        if (!c.Tamam) throw new Exception(g + ": " + c["aciklama"]);
                        Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                        File.WriteAllBytes(hedef, c.Veri);
                        ilerleme++;
                    }
                    var b = Ag.Gonder(kaynak, anahtar, new Mesaj("RAPOR_BIRAK"), 120000);
                    if (!b.Tamam) throw new Exception("Eski bilgisayar durdurulamadı: " + b["aciklama"]);
                    lock (kilit)
                    {
                        calisiyor = false; uyandir.Set();
                        // Bu bilgisayarda daha önceki bir arşiv varsa üzerine yazılmadan önce ayrı klasörde saklanır
                        if (dizin.Any(k => k.Durum == "guncel" || k.Durum == "eski")) { var y0 = OncekiniSakla(); Gunluk("Taşımadan önceki arşiv saklandı: " + y0); }
                        foreach (var f in Directory.GetFiles(gecici, "*", SearchOption.AllDirectories))
                        {
                            var hedef = Path.Combine(Veri, f.Substring(gecici.Length).TrimStart('\\', '/'));
                            Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                            File.Copy(f, hedef, true);
                        }
                        Directory.Delete(gecici, true);
                        ayar = null; lock (olaylar) olaylar.Clear(); Yukle(); // api_hash burada bu bilgisayarın şifresiyle saklanır
                        ayar.Klasor = VarsayilanKok(); ayar.Acik = true; kokKorundu = false; AyarKaydet();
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

        /// <summary>
        /// Yedek bilgisayarı: rapor bilgisayarı bozulunca arşivi kendi kopyasından kurar ve rapor bilgisayarı olur.
        /// Telegram oturumu yedekte olmadığından giriş panelden yeniden yapılır. Sahiplik numarası artar: eski rapor bilgisayarı
        /// açılırsa (yedeklemeye çalışınca ya da bu bilgisayar haber verince) bunu görüp durur; aynı oturum iki yerde kullanılmaz.
        /// </summary>
        static void YedektenKur()
        {
            if (!File.Exists(Path.Combine(YedekKopya, "dizin.json"))) throw new Exception("Bu bilgisayarda rapor yedeği yok");
            lock (kilit)
            {
                calisiyor = false; uyandir.Set();
                var eskiKaynak = ayar?.YedekKaynak ?? "";
                var l = Directory.GetFiles(YedekKopya, "*", SearchOption.AllDirectories).Where(f => YedeklenirMi(f.Substring(YedekKopya.Length).TrimStart('\\', '/'))).ToArray();
                toplam = l.Length; ilerleme = 0;
                foreach (var f in l)
                {
                    var hedef = Path.Combine(Veri, f.Substring(YedekKopya.Length).TrimStart('\\', '/'));
                    Directory.CreateDirectory(Path.GetDirectoryName(hedef));
                    File.Copy(f, hedef, true); ilerleme++;
                }
                foreach (var f in Directory.GetFiles(Veri, "tg.session*")) try { File.Delete(f); } catch { }
                ayar = null; lock (olaylar) olaylar.Clear(); Yukle();
                // Artık rapor bilgisayarı bu; kendine yedek tutmaz (yeni yedek bilgisayarı panelden seçilir)
                ayar.EskiRaporPc = eskiKaynak != "" ? eskiKaynak : ayar.EskiRaporPc;
                ayar.YedekAd = ""; ayar.YedekIp = ""; ayar.SonYedek = ""; ayar.YedekKaynak = "";
                ayar.ApiId = 0; ayar.ApiHash = ""; ayar.ApiHashSifreli = ""; ayar.Hesap = "";
                ayar.Sahiplik++;
                ayar.Klasor = VarsayilanKok(); ayar.Acik = true; kokKorundu = false; AyarKaydet();
            }
            asama = "Arşiv klasörü kuruluyor";
            ArsiviDenetle();
            lock (olaylar) olaylar.RemoveAll(x => x.Contains("silinmiş ya da taşınmıştı"));
            Olay("Rapor arşivi yedekten bu bilgisayara kuruldu (" + Kok() + "). Telegram'a panelden yeniden giriş yapılmalı.", 2);
            asama = "";
            if (is_ != null) is_.Join(3000);
            MotoruBaslat();
        }
    }
}
