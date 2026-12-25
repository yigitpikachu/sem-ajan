// Notların saklanması: her not ayrı dosya (%LocalAppData%\Sem\notlar). Yarım yazılan bir dosya öbür notları etkilemez.
// Yazış sırası: ".yeni" diske işlenir, tek adımda yerine konur, önceki hâli ".yedek" kalır. Okurken en yeni sağlam kopya alınır.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;

namespace Sem.Mantik
{
    /// <summary>Not kartının bu kullanıcıdaki durumu ve yönetimden gelen notlar için seçimler.</summary>
    public class NotKartDurumu
    {
        public bool Acik; public int? X, Y;
        /// <summary>Hızlı not kısayolu (WinForms Keys değeri; 0 = kapalı). Hata: başka program kullandığı için alınamadı.</summary>
        public int Kisayol { get => KisayolSecimi ?? NotDeposu.VarsayilanKisayol(); set => KisayolSecimi = value; }
        /// <summary>Kullanıcının seçimi; null: hiç seçilmedi, bilgisayarın varsayılanı geçerli.</summary>
        public int? KisayolSecimi; public bool KisayolHata;
        public const int F8 = 0x77; // tek tuş, Office ve tarayıcıda pek kullanılmaz
        /// <summary>Yönetimden gelen notlardan: daha önce haber verilenler, kaldırılanlar, masaüstünde gösterilmeyenler.</summary>
        public HashSet<string> Gorulen = new HashSet<string>(), Kaldirilan = new HashSet<string>(), Gizli = new HashSet<string>();
    }

    /// <summary>Notun hiçbir kopyası sağlam değil (kilitli olmaktan farklı: beklemek düzeltmez).</summary>
    public class NotBozukHatasi : IOException { public NotBozukHatasi() : base("Not okunamadı.") { } }

    public static class NotDeposu
    {
        /// <summary>Kullanıcının Sem klasörü ve yönetimin gönderdiği notların dosyası (program açılırken verilir; önizleme ve testte başka klasör).</summary>
        public static Func<string> AnaKlasor = () => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sem");
        public static Func<string> GelenDosya = () => null;
        /// <summary>Hiç seçilmemişken hızlı not tuşu. 0: kapalı, tuş alınmaz ve başka programlar kullanır.</summary>
        public static Func<int> VarsayilanKisayol = () => 0;

        static string Klasor => Path.Combine(AnaKlasor(), "notlar");
        static string Yol(string id) => Path.Combine(Klasor, id + ".not");
        static string KartDosya => Path.Combine(AnaKlasor(), "not-kart.txt");
        static string TeslimDosya => Path.Combine(AnaKlasor(), "not-teslim.txt");
        const string Yeni = ".yeni", Yedek = ".yedek";
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false);

        public static bool Var => Directory.Exists(Klasor);
        public static string YeniId() => Guid.NewGuid().ToString("N");

        /// <summary>Kart, pencere ve panel ayrı süreçlerdir: aynı anda yazıp birbirinin değişikliğini silmesinler.</summary>
        static T Kilitli<T>(Func<T> f)
        {
            using (var m = new Mutex(false, @"Local\SemNotlar"))
            {
                bool alindi; try { alindi = m.WaitOne(3000); } catch (AbandonedMutexException) { alindi = true; }
                if (!alindi) throw new IOException("Notlar şu an kullanılıyor.");
                try { return f(); } finally { m.ReleaseMutex(); }
            }
        }

        // ------------------------------------------------------------------ Dosya
        /// <summary>Dosya yoksa null. Başka programca tutuluyorsa kısa süre yeniden dener, sonra IOException: "okunamadı", "yok" ya da "bozuk" sanılmasın.</summary>
        static string MetinOku(string yol)
        {
            for (int i = 0; ; i++)
                try { using (var f = new FileStream(yol, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var r = new StreamReader(f, Utf8)) return r.ReadToEnd(); }
                catch (FileNotFoundException) { return null; } catch (DirectoryNotFoundException) { return null; }
                catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { if (i >= 4) throw new IOException("Dosya şu an okunamıyor: " + Path.GetFileName(yol), e); Thread.Sleep(20 << i); }
        }

        /// <summary>Elektrik kesilse de ya eski ya yeni hâli tam kalır. Dosya o an başka programca (ör. virüs tarayıcı) tutuluyorsa kısa süre yeniden dener.</summary>
        static void DiskeYaz(string yol, string icerik)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(yol));
            for (int i = 0; ; i++)
                try
                {
                    using (var f = new FileStream(yol + Yeni, FileMode.Create, FileAccess.Write, FileShare.None)) { var b = Utf8.GetBytes(icerik); f.Write(b, 0, b.Length); f.Flush(true); }
                    if (File.Exists(yol)) File.Replace(yol + Yeni, yol, yol + Yedek, true); else File.Move(yol + Yeni, yol);
                    return;
                }
                catch (Exception e) when (i < 4 && (e is IOException || e is UnauthorizedAccessException)) { Thread.Sleep(20 << i); }
        }

        /// <summary>Kopya yoksa ya da içeriği bozuksa null; o an okunamıyorsa hata.</summary>
        static NotKaydi KopyaOku(string id, string ek) => NotMantik.Oku(id, MetinOku(Yol(id) + ek));

        /// <summary>
        /// En yeni sağlam kopya; hiç yoksa null. Yedeğe yalnız asıl dosya yoksa ya da bozuksa bakılır: dosya o an kilitliyse hata verir,
        /// yoksa eski yazı yenisinin üstüne yazılırdı. Bütün kopyalar bozuksa da hata verir (üstüne boş not yazılmasın).
        /// </summary>
        static NotKaydi Bul(string id)
        {
            if (!NotMantik.IdUygun(id)) return null;
            var n = KopyaOku(id, "");
            if (File.Exists(Yol(id) + Yeni)) { var y = KopyaOku(id, Yeni); if (y != null && (n == null || y.Surum > n.Surum)) n = y; }
            if (n == null) n = KopyaOku(id, Yedek);
            if (n == null && File.Exists(Yol(id))) throw new NotBozukHatasi();
            return n;
        }

        /// <summary>Silinenler dahil bütün notlar. okunamayan: hiçbir kopyası açılamayan dosya sayısı.</summary>
        public static List<NotKaydi> Hepsi(out int okunamayan) { int o = 0; var l = Kilitli(() => HepsiOku(false, out o)); okunamayan = o; return l; }

        /// <summary>Gösterilecek liste: bir not o an kilitliyse eksik liste yerine hata verir, çağıran elindekini gösterip yeniden dener. Bozuk dosya listeyi durdurmaz.</summary>
        static List<NotKaydi> Gosterilecek() => Kilitli(() => HepsiOku(true, out _));

        static string bellekDamga; static List<NotKaydi> bellek;
        /// <summary>Panel için: notlar değişmediyse diske bakılmaz. Bir not bile okunamadıysa null.</summary>
        public static List<NotKaydi> HepsiBellekten()
        {
            lock (Utf8)
            {
                var d = Klasor + Directory.GetLastWriteTimeUtc(Klasor).Ticks; if (bellek != null && d == bellekDamga) return bellek;
                var l = Hepsi(out int okunamayan); if (okunamayan > 0) return null;
                bellek = l; bellekDamga = d; return l;
            }
        }

        static List<NotKaydi> HepsiOku(bool kilitlideDur, out int okunamayan)
        {
            okunamayan = 0; var l = new List<NotKaydi>(); if (!Var) return l;
            // Yalnız ".yedek" kalmış olabilir (yerine koyma yarıda kesildiyse)
            foreach (var id in Directory.EnumerateFiles(Klasor, "*.not*").Select(f => Path.GetFileName(f)).Select(f => f.Substring(0, f.IndexOf(".not", StringComparison.Ordinal))).Distinct().Where(NotMantik.IdUygun).ToList())
                try { var n = Bul(id); if (n != null) l.Add(n); } catch (IOException e) when (!kilitlideDur || e is NotBozukHatasi) { okunamayan++; }
            return l;
        }

        /// <summary>Kullanıcının notları ile yönetimin gönderdikleri (kaldırılanlar dışında), sıralı.</summary>
        public static List<NotKaydi> Liste()
        {
            var l = Gosterilecek().Where(n => n.Silinme == null).ToList(); var gelen = GelenOku();
            if (gelen.Count > 0) { var d = Kart(); foreach (var n in gelen.Where(n => !d.Kaldirilan.Contains(n.Id))) { n.Masaustu = !d.Gizli.Contains(n.Id); l.Add(n); } }
            return NotMantik.Sirala(l);
        }

        public static List<NotKaydi> Silinenler() => Gosterilecek().Where(n => n.Silinme != null).OrderByDescending(n => n.Silinme).ToList();
        public static NotKaydi Getir(string id) => Kilitli(() => Bul(id)) ?? GelenOku().FirstOrDefault(n => n.Id == id);

        static List<NotKaydi> GelenOku()
        {
            var y = GelenDosya(); if (y == null || !File.Exists(y)) return new List<NotKaydi>();
            var s = MetinOku(y); return s == null ? new List<NotKaydi>() : NotMantik.GonderilenOku(s.Split('\n').Skip(1));
        }

        // ------------------------------------------------------------------ Değiştirme
        static void Kaydet(NotKaydi n) { n.Surum++; DiskeYaz(Yol(n.Id), NotMantik.Yaz(n)); }

        /// <summary>Bu süreçte yazılmak istenip yarım kalan metinler: ".yeni" dosyasında durur, başka pencerenin değişikliği sanılmasın.</summary>
        static readonly Dictionary<string, string> yarimKalan = new Dictionary<string, string>();

        /// <summary>
        /// Notun metnini yazar; not yoksa oluşturur. onceki: düzenlemeye başlanan ya da son kaydedilen metin (yeni notta null).
        /// Not bu arada başka pencerede değiştiyse oradaki hâli ayrı not olarak saklanır: iki yazı da kaybolmaz.
        /// </summary>
        public static void MetinYaz(string id, string metin, string onceki) => Kilitli(() =>
        {
            metin = NotMantik.Duzelt(metin); var n = Bul(id) ?? new NotKaydi { Id = id };
            if (n.Surum == 0 && !Directory.EnumerateFileSystemEntries(Directory.CreateDirectory(Klasor).FullName).Any()) KartDegistir(k => k.Acik = true); // ilk not: kart kendiliğinden açılır, sonra kapatılırsa kapalı kalır
            if (n.Surum > 0 && n.Metin == metin && n.Silinme == null) return 0;
            if (n.Surum > 0 && onceki != null && n.Metin != NotMantik.Duzelt(onceki) && !(yarimKalan.TryGetValue(id, out var y) && y == n.Metin) && n.Metin.Trim() != "") { var k = n.Kopya(); k.Id = YeniId(); k.Pcler.Clear(); k.Surum = 0; Kaydet(k); }
            n.Metin = metin; n.Degisme = DateTime.UtcNow; n.Silinme = null; yarimKalan[id] = metin; Kaydet(n); yarimKalan.Remove(id); return 0;
        });

        static bool Degistir(string id, Action<NotKaydi> f) => Kilitli(() => { var n = Bul(id); if (n == null) return false; f(n); Kaydet(n); return true; });

        /// <summary>30 gün saklanmak üzere siler. metin: içi boşaltılıp kapatılan notta geri alınacak eski metin.</summary>
        public static void Sil(string id, string metin = null)
        {
            if (!Degistir(id, n => { n.Silinme = DateTime.UtcNow; if (metin != null) n.Metin = NotMantik.Duzelt(metin); })) KartDegistir(d => d.Kaldirilan.Add(id));
        }
        public static void GeriAl(string id) { if (!Degistir(id, n => n.Silinme = null)) KartDegistir(d => d.Kaldirilan.Remove(id)); }
        public static void MasaustuYaz(string id, bool goster) { if (!Degistir(id, n => n.Masaustu = goster)) KartDegistir(d => { if (goster) d.Gizli.Remove(id); else d.Gizli.Add(id); }); }
        public static void IsGunuYaz(string id, DateTime? gun) => Degistir(id, n => n.IsGunu = gun);
        public static void PclerYaz(string id, IEnumerable<string> pcler) { var l = pcler.ToList(); Degistir(id, n => n.Pcler = l); }

        public static void KaliciSil(string id) => Kilitli(() => { DosyaSil(id); return 0; });
        // Asıl dosya en son silinir: yarıda kesilirse not eski bir yedekten "silinmemiş" olarak geri dönmesin
        static void DosyaSil(string id) { File.Delete(Yol(id) + Yeni); File.Delete(Yol(id) + Yedek); File.Delete(Yol(id)); }

        /// <summary>30 günü dolan silinmiş notları kaldırır.</summary>
        public static void Temizle(DateTime simdiUtc)
        {
            if (!Var) return;
            Kilitli(() => { foreach (var n in Hepsi(out _).Where(n => n.Silinme != null && (simdiUtc - n.Silinme.Value).TotalDays >= NotMantik.SaklamaGunu)) DosyaSil(n.Id); return 0; });
        }

        // ------------------------------------------------------------------ Kart
        /// <summary>Dosya o an okunamıyorsa hata verir: seçimlerin üstüne varsayılanlar yazılmasın, kart boş yere kapanmasın.</summary>
        public static NotKartDurumu Kart()
        {
            var d = new NotKartDurumu();
            foreach (var s in (MetinOku(KartDosya) ?? "").Split('\n'))
            {
                int e = s.IndexOf('='), n; if (e < 0) continue; string a = s.Substring(0, e), v = s.Substring(e + 1); bool sayi = int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out n);
                if (a == "acik") d.Acik = v == "1"; else if (a == "x" && sayi) d.X = n; else if (a == "y" && sayi) d.Y = n; else if (a == "kisayol" && sayi) d.Kisayol = n; else if (a == "kisayol_hata") d.KisayolHata = v == "1";
                else if (a == "gorulen") d.Gorulen = Kume(v); else if (a == "kaldirilan") d.Kaldirilan = Kume(v); else if (a == "gizli") d.Gizli = Kume(v);
            }
            return d;
        }
        static HashSet<string> Kume(string v) => new HashSet<string>(v.Split(';').Where(x => x != ""));

        public static void KartDegistir(Action<NotKartDurumu> f) => Kilitli(() =>
        {
            var d = Kart(); f(d); Func<int?, string> s = i => i?.ToString(CultureInfo.InvariantCulture) ?? "";
            DiskeYaz(KartDosya, string.Join("\n", "acik=" + (d.Acik ? 1 : 0), "x=" + s(d.X), "y=" + s(d.Y), "kisayol=" + s(d.KisayolSecimi), "kisayol_hata=" + (d.KisayolHata ? 1 : 0), "gorulen=" + string.Join(";", d.Gorulen), "kaldirilan=" + string.Join(";", d.Kaldirilan), "gizli=" + string.Join(";", d.Gizli), "")); return 0;
        });

        /// <summary>Kartın okuduğu yerlerin değişme zamanı: değişmediyse hiçbir not açılmaz (her yazış klasörün zamanını da değiştirir).</summary>
        public static string Damga()
        {
            var g = GelenDosya(); return Directory.GetLastWriteTimeUtc(Klasor).Ticks + "|" + File.GetLastWriteTimeUtc(KartDosya).Ticks + "|" + (g == null ? 0 : File.GetLastWriteTimeUtc(g).Ticks);
        }

        /// <summary>Yönetimden ilk kez gelen notlar. Görüldü sayılır ve kart açılır; yönetimin geri çektiği notların seçimleri unutulur.</summary>
        public static List<NotKaydi> YeniGelenler()
        {
            var g = GelenDosya(); var d = Kart(); if (g == null || !File.Exists(g) && d.Gorulen.Count == 0) return new List<NotKaydi>();
            var l = GelenOku(); var idler = new HashSet<string>(l.Select(n => n.Id)); if (d.Gorulen.SetEquals(idler)) return new List<NotKaydi>();
            var yeni = l.Where(n => !d.Gorulen.Contains(n.Id)).ToList();
            KartDegistir(k => { k.Gorulen = idler; k.Kaldirilan.IntersectWith(idler); k.Gizli.IntersectWith(idler); if (yeni.Count > 0) k.Acik = true; });
            return yeni;
        }

        // ------------------------------------------------------------------ Gönderilen notların ulaşma durumu (yönetim bilgisayarı)
        /// <summary>Bilgisayar → ulaşan notlar (kimlik ve metnin değişme anı).</summary>
        public static Dictionary<string, HashSet<string>> Teslim()
        {
            var r = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in (MetinOku(TeslimDosya) ?? "").Split('\n')) { var a = s.Split('\t'); if (a.Length == 2 && a[0] != "") r[a[0]] = Kume(a[1]); }
            return r;
        }
        public static string TeslimAnahtari(NotKaydi n) => n.Id + ":" + n.Degisme.Ticks.ToString(CultureInfo.InvariantCulture);

        public static void TeslimYaz(string pc, IEnumerable<NotKaydi> ulasan)
        {
            var yeni = new HashSet<string>(ulasan.Select(TeslimAnahtari)); var t = Teslim(); if (t.TryGetValue(pc, out var eski) ? eski.SetEquals(yeni) : yeni.Count == 0) return;
            Kilitli(() => { t = Teslim(); if (yeni.Count == 0) t.Remove(pc); else t[pc] = yeni; DiskeYaz(TeslimDosya, string.Join("\n", t.Select(x => x.Key + "\t" + string.Join(";", x.Value))) + "\n"); return 0; });
        }
    }
}
