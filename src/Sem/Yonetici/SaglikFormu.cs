// Merkez > Bilgisayar sağlığı: her bilgisayarın Teşhis özeti tek ekranda; seçilenlere toplu bakım.
// Arka planda 6 saatte bir açık bilgisayarlar taranır, yeni ciddi sorun Etkinlik'e düşer.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    class SaglikDurumu
    {
        public DateTime Zaman; public List<Bulgu> Bulgular = new List<Bulgu>(); public List<IslemKaydi> Islemler = new List<IslemKaydi>(); public string Hata = "";
        /// <summary>Kural kimliği → bu taramada bulunan seviye (Ham) ve rozete yansıyan, iki taramada doğrulanmış seviye (Etkin).</summary>
        public Dictionary<string, int> Ham = new Dictionary<string, int>(), Etkin = new Dictionary<string, int>();
        /// <summary>Panel yeniden açıldığında dosyadan gelen son özet (bulgu listesi yoksa gösterilir).</summary>
        public string KayitliOzet = "";
        /// <summary>Rozet seviyesi: yalnızca art arda iki taramada görülen bulgular (Bilgi sayılmaz). -1 bulgu yok.</summary>
        public int Seviye => Etkin.Values.Where(v => v >= 1).DefaultIfEmpty(-1).Max();
        int EtkinSeviye(Bulgu b) => Etkin.TryGetValue(b.Id, out var e) ? e : -1;
        public Bulgu EnOnemli => Bulgular.Where(b => b.Olasilik >= 1).OrderByDescending(EtkinSeviye).ThenByDescending(b => b.Olasilik).FirstOrDefault();
    }

    static class SaglikTarama
    {
        public static readonly ConcurrentDictionary<string, SaglikDurumu> Son = new ConcurrentDictionary<string, SaglikDurumu>(StringComparer.OrdinalIgnoreCase);

        static SaglikTarama() { try { Yukle(); } catch { } }

        /// <summary>Ajanın hata yanıtını düz Türkçeye çevirir (eski sürüm komutu tanımıyorsa "Sem güncellenmeli").</summary>
        public static string HataMetni(string aciklama) => (aciklama ?? "").Contains("Bilinmeyen") ? "Sem güncellenmeli" : aciklama ?? "";

        public static SaglikDurumu Tara(Pc p)
        {
            var d = new SaglikDurumu { Zaman = DateTime.Now };
            Son.TryGetValue(p.Ad, out var once);
            try
            {
                var sw = System.Diagnostics.Stopwatch.StartNew();
                var m = Baglanti.Gonder(p.Ip, new Mesaj("PERF_VERI"), 60000);
                sw.Stop();
                if (!m.Tamam) d.Hata = HataMetni(m["aciklama"]);
                else { SaatIsle(p, m, sw.ElapsedMilliseconds); d.Bulgular = Teshis.Incele(m, PerfOlcum.Coz(m.Veri), "", null, null); }
                try { var r = Baglanti.Gonder(p.Ip, new Mesaj("ISLEMLER"), 15000); if (r.Tamam) d.Islemler = IslemKaydi.Coz(r.Veri); } catch { }
            }
            catch (Exception e) { d.Hata = "Ulaşılamadı: " + e.Message; }
            if (d.Hata != "" && once != null)
            {
                // Okunamadıysa önceki sonuç korunur (tek başarısız okuma rozeti değiştirmez)
                d.Bulgular = once.Bulgular; d.Ham = once.Ham; d.Etkin = once.Etkin; d.KayitliOzet = once.KayitliOzet;
            }
            else if (d.Hata == "") Dogrula(d, once);
            Son[p.Ad] = d;
            Kaydet();
            return d;
        }

        /// <summary>Rozet ancak art arda iki taramada aynı sonuç çıkınca değişir: her kural için bu taramanın seviyesi
        /// öncekiyle aynıysa geçerli olur, değilse önceki geçerli seviye korunur.</summary>
        static void Dogrula(SaglikDurumu d, SaglikDurumu once)
        {
            foreach (var b in d.Bulgular.Where(x => x.Olasilik >= 0))
                d.Ham[b.Id] = Math.Max(b.Olasilik, d.Ham.TryGetValue(b.Id, out var v) ? v : -1);
            var oncekiHam = once?.Ham ?? new Dictionary<string, int>(); var oncekiEtkin = once?.Etkin ?? new Dictionary<string, int>();
            foreach (var id in d.Ham.Keys.Concat(oncekiHam.Keys).Concat(oncekiEtkin.Keys).Distinct().ToList())
            {
                int h = d.Ham.TryGetValue(id, out var a) ? a : -1, hp = oncekiHam.TryGetValue(id, out var c) ? c : -1, ep = oncekiEtkin.TryGetValue(id, out var e) ? e : -1;
                int etkin = h == hp ? h : ep;
                if (etkin >= 0) d.Etkin[id] = etkin;
            }
            foreach (var b in d.Bulgular) b.Yeni = b.Olasilik >= 1 && (!d.Etkin.TryGetValue(b.Id, out var e) || e != b.Olasilik);
        }

        /// <summary>Teşhis penceresi için: önceki taramada doğrulanmamış bulgular "yeni" işaretlenir (durum değişmez).</summary>
        public static void Isaretle(Pc p, List<Bulgu> l)
        {
            Son.TryGetValue(p.Ad, out var d);
            foreach (var b in l) b.Yeni = b.Olasilik >= 1 && (d == null || !d.Ham.TryGetValue(b.Id, out var h) || h != b.Olasilik);
        }

        // ---- Saat: her bilgisayarın saat farkı panelin saatine göre ölçülür (ağ gecikmesi düşülür);
        // karşılaştırma bütün bilgisayarların ortancasına göre yapılır (panelin kendi saati yanlış olsa da yanıltmaz).
        static readonly ConcurrentDictionary<string, (double fark, DateTime zaman)> saatFark = new ConcurrentDictionary<string, (double, DateTime)>(StringComparer.OrdinalIgnoreCase);

        public static void SaatIsle(Pc p, Mesaj m, long gidisDonusMs)
        {
            DateTime ajan;
            if (!DateTime.TryParseExact(m["saat_utc"], "yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out ajan)) return;
            long islem; long.TryParse(m["islem_ms"], out islem);
            double ag = Math.Max(0, gidisDonusMs - islem) / 2.0;
            // Ajan saati yazdıktan sonra yanıt yaklaşık "ag" ms yolda kaldı
            double fark = (ajan - DateTime.UtcNow.AddMilliseconds(-ag)).TotalSeconds;
            saatFark[p.Ad] = (fark, DateTime.Now);
            var l = saatFark.Values.Where(x => (DateTime.Now - x.zaman).TotalHours < 24).Select(x => x.fark).OrderBy(x => x).ToList();
            if (l.Count < 3) return; // en az 3 bilgisayar ölçülmeden karar verilmez
            double orta = l.Count % 2 == 1 ? l[l.Count / 2] : (l[l.Count / 2 - 1] + l[l.Count / 2]) / 2;
            m["_saat_fark_sn"] = (fark - orta).ToString("0.0", CultureInfo.InvariantCulture);
        }

        // ---- Kalıcı özet: panel kapanıp açılınca kapalı bilgisayarların son durumu ve iki tarama doğrulaması sürer
        static string DurumDosya => Path.Combine(Depo.Klasor, "saglik_son.txt");
        static readonly object dk = new object();

        static void Yukle()
        {
            if (!File.Exists(DurumDosya)) return;
            foreach (var x in File.ReadAllLines(DurumDosya, System.Text.Encoding.UTF8))
            {
                var a = x.Split('\t'); if (a.Length < 4) continue;
                DateTime z; if (!DateTime.TryParse(a[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out z)) continue;
                var d = new SaglikDurumu { Zaman = z, KayitliOzet = a[2] };
                foreach (var g in a[3].Split(';'))
                {
                    var p = g.Split(','); int i = p[0].LastIndexOf('=');
                    if (p.Length != 2 || i <= 0 || !int.TryParse(p[0].Substring(i + 1), out var h) || !int.TryParse(p[1], out var e)) continue;
                    var id = p[0].Substring(0, i);
                    if (h >= 0) d.Ham[id] = h;
                    if (e >= 0) d.Etkin[id] = e;
                }
                Son.TryAdd(a[0], d);
            }
        }

        static void Kaydet()
        {
            lock (dk)
                try
                {
                    string Temiz(string t) => (t ?? "").Replace("\t", " ").Replace("\n", " ").Replace(";", " ").Replace(",", " ");
                    var satirlar = Son.Where(x => x.Value.Zaman > DateTime.MinValue).Select(x =>
                    {
                        var d = x.Value; var en = d.EnOnemli;
                        string ozet = en == null ? (d.Bulgular.Count > 0 ? "" : d.KayitliOzet) : en.Baslik;
                        var idler = d.Ham.Keys.Concat(d.Etkin.Keys).Distinct().Select(id => Temiz(id) + "=" + (d.Ham.TryGetValue(id, out var h) ? h : -1) + "," + (d.Etkin.TryGetValue(id, out var e) ? e : -1));
                        return Temiz(x.Key) + "\t" + d.Zaman.ToString("o", CultureInfo.InvariantCulture) + "\t" + ozet.Replace("\t", " ") + "\t" + string.Join(";", idler);
                    }).ToList();
                    File.WriteAllLines(DurumDosya, satirlar, System.Text.Encoding.UTF8);
                }
                catch { }
        }

        // Aynı sorun (kural kimliğiyle) 7 günde bir bildirilir
        static string BildirimDosya => Path.Combine(Depo.Klasor, "saglik_bildirim.txt");
        static readonly object k = new object();

        /// <summary>İki taramada doğrulanmış, daha önce bildirilmemiş "Sorun" bulgularını döner ve kaydeder.</summary>
        public static List<string> YeniCiddi(Pc p, SaglikDurumu d)
        {
            var yeni = new List<string>();
            if (d.Hata != "") return yeni;
            lock (k)
            {
                var eski = new Dictionary<string, DateTime>();
                try { foreach (var x in File.ReadAllLines(BildirimDosya)) { var a = x.Split('|'); DateTime z; if (a.Length == 2 && DateTime.TryParse(a[1], CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out z)) eski[a[0]] = z; } } catch { }
                foreach (var b in d.Bulgular.Where(x => x.Olasilik == 2 && d.Etkin.TryGetValue(x.Id, out var e) && e == 2))
                {
                    var anahtar = p.Ad + ":" + b.Id;
                    DateTime z;
                    if (eski.TryGetValue(anahtar, out z) && (DateTime.Now - z).TotalDays < 7) continue;
                    eski[anahtar] = DateTime.Now; yeni.Add(b.Baslik);
                }
                if (yeni.Count > 0)
                    try { Directory.CreateDirectory(Depo.Klasor); File.WriteAllLines(BildirimDosya, eski.Where(x => (DateTime.Now - x.Value).TotalDays < 30).Select(x => x.Key + "|" + x.Value.ToString("o", CultureInfo.InvariantCulture))); } catch { }
            }
            return yeni;
        }

        /// <summary>Menü rozeti: doğrulanmış "Sorun"u olan açık bilgisayarlar (kapalılar sayılmaz).</summary>
        public static int SorunluSayisi(IEnumerable<Pc> pcler) => pcler.Count(p => p.Acik && Son.TryGetValue(p.Ad, out var d) && d.Seviye == 2);
    }

    class SaglikForm : ModernForm
    {
        readonly List<Pc> pcler; readonly Action<string, int> kaydet; readonly Action degisti;
        readonly SatirListesi liste = new SatirListesi();
        readonly HashSet<string> secili = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> taraniyor = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Label durum; readonly Panel arac;
        readonly System.Windows.Forms.Timer canli = new System.Windows.Forms.Timer { Interval = 5000 };

        public SaglikForm(List<Pc> pcler, Action<string, int> kaydet, Action degisti) : base("Bilgisayar sağlığı", 760, 580)
        {
            SabitBoyut = true; this.pcler = pcler.OrderBy(p => p.Baslik).ToList(); this.kaydet = kaydet; this.degisti = degisti;
            int g = Icerik.Width;
            arac = new Panel { BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            arac.SetBounds(0, 0, g, Tema.S(84));
            Icerik.Resize += (s, e) => AraclariDiz();
            liste.Kutu.SetBounds(0, Tema.S(92), g, Icerik.Height - Tema.S(92) - Tema.S(36));
            durum = Yazi.Etiket("", 9.5f, false, Renk.Yazi2, false); durum.SetBounds(0, Icerik.Height - Tema.S(30), g, Tema.S(28));
            liste.Kutu.Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right; durum.Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right;
            Icerik.Controls.AddRange(new Control[] { arac, liste.Kutu, durum });
            AraclariKur();
            Shown += (s, e) => { Ciz(); Yenile(false); };
            // Süren işlem varken satırlar 5 sn'de bir güncellenir
            canli.Tick += (s, e) => { if (!Gorunurluk.Gizli(this)) CanliGuncelle(); }; canli.Start(); FormClosed += (s, e) => canli.Dispose();
        }

        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        readonly List<Control> aracSirasi = new List<Control>();

        void AraclariKur()
        {
            Buton B(string metin, string ikon, ButonTuru tur, Action tik)
            {
                var b = new Buton(metin, ikon, tur);
                b.Click += (s, e) => tik();
                arac.Controls.Add(b); aracSirasi.Add(b); return b;
            }
            taraDugme = B("Hepsini yeniden tara", Ik.Esitle, ButonTuru.Birincil, () => Yenile(true));
            B("Tümünü seç", Ik.Tik, ButonTuru.Ikincil, () => { var acik = pcler.Where(p => p.Acik).Select(p => p.Ad).ToList(); if (acik.All(secili.Contains)) secili.Clear(); else foreach (var a in acik) secili.Add(a); foreach (var sk in satirlar.Values) sk.Daire.Invalidate(); });
            var l = Yazi.Etiket("Seçilenlere:", 9.5f, true, Renk.Yazi2, false); l.Size = new Size(Tema.S(92), Tema.S(24)); l.TextAlign = ContentAlignment.MiddleLeft;
            arac.Controls.Add(l); aracSirasi.Add(null); aracSirasi.Add(l);
            foreach (var (islem, metin, ikon) in new[] { ("checkup", "Check-up", Ik.Kalp), ("defender", "Virüs taraması", Ik.Kalkan), ("temp", "Geçici dosyalar", Ik.Sil), ("saat", "Saati eşitle", Ik.Takvim), ("sicaklik", "Sıcaklık ölçümü", Ik.Kalp) })
            {
                var isl = islem;
                B(metin, ikon, ButonTuru.Ikincil, () => Toplu(isl));
            }
            arac.Resize += (s, e) => AraclariDiz();
            AraclariDiz();
        }

        /// <summary>Düğmeler pencere genişliğine göre alt satıra kayar; liste aracın altından başlar.</summary>
        void AraclariDiz()
        {
            int x = 0, y = 0, satirH = 0, w = arac.Width;
            foreach (var c in aracSirasi)
            {
                if (c == null) { x = 0; y += satirH + Tema.S(10); satirH = 0; continue; }
                if (x > 0 && x + c.Width > w) { x = 0; y += satirH + Tema.S(8); satirH = 0; }
                satirH = Math.Max(satirH, c.Height);
                c.Location = new Point(x, y); x += c.Width + Tema.S(8);
            }
            // Etiket düğme satırının ortasında
            foreach (var c in aracSirasi.OfType<Label>()) c.Height = aracSirasi[0].Height;
            int h = y + satirH;
            if (arac.Height != h) arac.Height = h;
            int ust = h + Tema.S(10);
            if (liste.Kutu.Top != ust) liste.Kutu.SetBounds(0, ust, liste.Kutu.Width, Icerik.ClientSize.Height - ust - Tema.S(36));
        }

        Buton taraDugme;
        bool topluSuruyor, yenileSuruyor; // aynı işlem cevap gelmeden ikinci kez başlatılmaz

        void Toplu(string islem)
        {
            if (topluSuruyor) { durum.Text = "Önceki işlem başlatılıyor, biraz bekleyin…"; return; }
            var hedef = pcler.Where(p => p.Acik && secili.Contains(p.Ad)).ToList();
            if (hedef.Count == 0) { MK.Bilgi(this, "Bilgisayar seçin", "Önce listeden bir ya da daha fazla açık bilgisayarı seçin (satırın solundaki daireye tıklayın)."); return; }
            string metin; TeshisForm.Onayli.TryGetValue(islem, out metin);
            if (islem == "sicaklik") metin = "Seçilen bilgisayarlara açık kaynaklı LibreHardwareMonitor'un imzalı sürücüsü (PawnIO) kurulur; işlemci sıcaklığı ve fan devri ölçülmeye başlar. Her bilgisayarda Geri al ile kaldırılabilir.";
            if (MK.Sor(this, IslemKaydi.Adi(islem, "") + " · " + hedef.Count + " bilgisayar", (metin ?? "İşlem seçilen bilgisayarlarda başlatılır.") + "\n\nİlerleme bu listede ve her bilgisayarın Teşhis'inde görünür.", "Başlat") != true) return;
            durum.Text = hedef.Count + " bilgisayarda başlatılıyor…";
            topluSuruyor = true;
            Task.Run(() =>
            {
                int ok = 0; var hatalar = new ConcurrentBag<string>();
                Parallel.ForEach(hedef, new ParallelOptions { MaxDegreeOfParallelism = 4 }, p =>
                {
                    try
                    {
                        var r = Baglanti.Gonder(p.Ip, new Mesaj("PERF_COZ") { ["islem"] = islem, ["ad"] = "" }, 120000);
                        if (r.Tamam || r["id"] != "") Interlocked.Increment(ref ok); else hatalar.Add(p.Baslik + ": " + SaglikTarama.HataMetni(r["aciklama"]));
                    }
                    catch (Exception e) { hatalar.Add(p.Baslik + ": " + SaglikTarama.HataMetni(e.Message)); }
                    IslemleriAl(p);
                });
                Ui(() =>
                {
                    topluSuruyor = false;
                    durum.Text = ok + " bilgisayarda başladı" + (hatalar.Count > 0 ? " · olmayanlar: " + string.Join(", ", hatalar) : "") + ".";
                    Ciz();
                });
            });
        }

        void IslemleriAl(Pc p)
        {
            try
            {
                var r = Baglanti.Gonder(p.Ip, new Mesaj("ISLEMLER"), 15000);
                if (r.Tamam && SaglikTarama.Son.TryGetValue(p.Ad, out var d)) d.Islemler = IslemKaydi.Coz(r.Veri);
                else if (r.Tamam) SaglikTarama.Son[p.Ad] = new SaglikDurumu { Zaman = DateTime.MinValue, Islemler = IslemKaydi.Coz(r.Veri) };
            }
            catch { }
        }

        bool soruluyor;
        void CanliGuncelle()
        {
            if (soruluyor) return;
            var suren = pcler.Where(p => p.Acik && SaglikTarama.Son.TryGetValue(p.Ad, out var d) && d.Islemler.Any(i => i.Suruyor)).ToList();
            if (suren.Count == 0) return;
            soruluyor = true;
            Task.Run(() =>
            {
                try
                {
                    Parallel.ForEach(suren, IslemleriAl);
                    // İşi biten bilgisayar yeniden taranır: onarımın sonucu satırda hemen görünür
                    foreach (var p in suren.Where(p => SaglikTarama.Son.TryGetValue(p.Ad, out var d) && !d.Islemler.Any(i => i.Suruyor)))
                    {
                        var d = SaglikTarama.Tara(p);
                        foreach (var b in SaglikTarama.YeniCiddi(p, d)) kaydet?.Invoke(p.Baslik + ": " + b, 2);
                    }
                }
                finally { soruluyor = false; Ui(() => { Ciz(); degisti?.Invoke(); }); }
            });
        }

        void Yenile(bool hepsi)
        {
            var hedef = pcler.Where(p => p.Acik && (hepsi || !SaglikTarama.Son.TryGetValue(p.Ad, out var d) || (DateTime.Now - d.Zaman).TotalMinutes > 30)).ToList();
            if (hedef.Count == 0) { durum.Text = SonTaramaMetni(); return; }
            if (yenileSuruyor) { durum.Text = "Tarama sürüyor, bitmesini bekleyin…"; return; }
            yenileSuruyor = true; if (taraDugme != null) taraDugme.Enabled = false;
            foreach (var p in hedef) taraniyor.Add(p.Ad);
            Ciz();
            durum.Text = hedef.Count + " bilgisayar taranıyor…";
            Task.Run(() =>
            {
                Parallel.ForEach(hedef, new ParallelOptions { MaxDegreeOfParallelism = 3 }, p =>
                {
                    var d = SaglikTarama.Tara(p);
                    foreach (var b in SaglikTarama.YeniCiddi(p, d)) kaydet?.Invoke(p.Baslik + ": " + b, 2);
                    Ui(() => { taraniyor.Remove(p.Ad); Guncelle(p); });
                });
                Ui(() => { yenileSuruyor = false; if (taraDugme != null) taraDugme.Enabled = true; durum.Text = SonTaramaMetni(); degisti?.Invoke(); });
            });
        }

        string SonTaramaMetni()
        {
            var z = SaglikTarama.Son.Values.Where(d => d.Zaman > DateTime.MinValue).Select(d => d.Zaman).DefaultIfEmpty(DateTime.MinValue).Max();
            return z == DateTime.MinValue ? "" : "Son tarama " + z.ToString("HH:mm") + ". Açık bilgisayarlar 6 saatte bir kendiliğinden taranır; durum art arda iki taramada görülünce değişir, ciddi sorun Etkinlik'e düşer.";
        }

        class SatirKontrol { public Panel Pn, Daire; public Label Ad, Rozet, Alt; public Buton Teshis; public Color Renk; }
        readonly Dictionary<string, SatirKontrol> satirlar = new Dictionary<string, SatirKontrol>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Satırlar bir kez kurulur; sonra yalnızca yazı ve renkleri güncellenir (yanıp sönmez).</summary>
        void Ciz()
        {
            if (satirlar.Count == 0)
            {
                liste.Temizle();
                foreach (var p in pcler) liste.EklePx(Satir(p));
                liste.Bitir();
            }
            foreach (var p in pcler) Guncelle(p);
        }

        Control Satir(Pc p)
        {
            int w = liste.Genislik;
            var kap = new Panel { Width = w, Height = Tema.S(72), BackColor = Renk.Zemin, Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            var pn = new Panel { Width = w, Height = Tema.S(64), BackColor = Renk.Yuzey, Anchor = kap.Anchor, Cursor = Cursors.Hand };
            kap.Controls.Add(pn);
            var sk = new SatirKontrol { Pn = pn, Renk = Renk.Yazi3 };
            var daire = new Panel { BackColor = Renk.Yuzey };
            daire.SetBounds(Tema.S(12), (pn.Height - Tema.S(20)) / 2, Tema.S(20), Tema.S(20));
            daire.Paint += (s, e) =>
            {
                bool sec = secili.Contains(p.Ad);
                Tema.Kaliteli(e.Graphics);
                using (var pen = new Pen(p.Acik ? (sec ? Renk.Mavi : Renk.CizgiKoyu) : Renk.Cizgi, Tema.S(2) / 1.5f)) e.Graphics.DrawEllipse(pen, 1, 1, daire.Width - 3, daire.Height - 3);
                if (sec) using (var br = new SolidBrush(Renk.Mavi)) e.Graphics.FillEllipse(br, Tema.S(5), Tema.S(5), daire.Width - Tema.S(10) - 1, daire.Height - Tema.S(10) - 1);
            };
            daire.Click += (s, e) => { if (!p.Acik) return; if (!secili.Remove(p.Ad)) secili.Add(p.Ad); daire.Invalidate(); };
            sk.Daire = daire;
            sk.Ad = Yazi.Etiket(p.Baslik, 10.5f, true, Renk.Yazi, false); sk.Ad.SetBounds(Tema.S(44), Tema.S(10), w - Tema.S(320), Tema.S(24)); sk.Ad.AutoEllipsis = true; sk.Ad.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            sk.Teshis = new Buton("Teşhis", Ik.Kalp, ButonTuru.Sade);
            sk.Teshis.Location = new Point(w - sk.Teshis.Width - Tema.S(12), (pn.Height - sk.Teshis.Height) / 2); sk.Teshis.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            // Durum yazısı Teşhis düğmesiyle aynı hizada, dikeyde ortalı
            sk.Rozet = Yazi.Etiket("", 9.5f, true, Renk.Yazi3, false);
            sk.Rozet.SetBounds(sk.Teshis.Left - Tema.S(126), (pn.Height - Tema.S(24)) / 2, Tema.S(118), Tema.S(24)); sk.Rozet.TextAlign = ContentAlignment.MiddleRight; sk.Rozet.Anchor = AnchorStyles.Top | AnchorStyles.Right;
            sk.Alt = Yazi.Etiket("", 9.25f, false, Renk.Yazi2, false); sk.Alt.SetBounds(Tema.S(44), Tema.S(36), sk.Rozet.Left - Tema.S(52), Tema.S(20)); sk.Alt.AutoEllipsis = true; sk.Alt.Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right;
            Action ac = () =>
            {
                if (!p.Acik) { durum.Text = p.Baslik + " kapalı; teşhis için açık olmalı."; return; }
                using (var f = new TeshisForm(p, pcler, kaydet)) f.ShowDialog(Sahip);
                Task.Run(() => { SaglikTarama.Tara(p); Ui(() => { Guncelle(p); degisti?.Invoke(); }); });
            };
            sk.Teshis.Click += (s, e) => ac();
            foreach (var c in new Control[] { pn, sk.Ad, sk.Alt, sk.Rozet }) c.Click += (s, e) => ac();
            pn.Controls.AddRange(new Control[] { daire, sk.Ad, sk.Rozet, sk.Alt, sk.Teshis });
            pn.Paint += (s, e) => { using (var pen = new Pen(Renk.Cizgi)) e.Graphics.DrawRectangle(pen, 0, 0, pn.Width - 1, pn.Height - 1); };
            satirlar[p.Ad] = sk;
            return kap;
        }

        void Guncelle(Pc p)
        {
            if (!satirlar.TryGetValue(p.Ad, out var sk)) return;
            SaglikTarama.Son.TryGetValue(p.Ad, out var d);
            var tr = new CultureInfo("tr-TR");
            bool tar = taraniyor.Contains(p.Ad);
            int sv = d == null || d.Zaman == DateTime.MinValue ? -2 : d.Seviye;
            Color renk; string rozet;
            string SeviyeAdi(int v) => v == 2 ? "Sorun var" : v == 1 ? "Dikkat" : "İyi";
            if (!p.Acik) { renk = Renk.Yazi3; rozet = "Kapalı"; }
            else if (tar) { renk = Renk.Mavi; rozet = "Taranıyor…"; }
            else if (d != null && d.Hata != "" && sv < 1) { renk = Renk.Yazi3; rozet = "Okunamadı"; }
            else if (sv == 2) { renk = Renk.HataKoyu; rozet = "Sorun var"; }
            else if (sv == 1) { renk = Renk.Turuncu; rozet = "Dikkat"; }
            else if (d != null && d.Zaman > DateTime.MinValue) { renk = Renk.YesilKoyu; rozet = "İyi"; }
            else { renk = Renk.Yazi3; rozet = "Taranmadı"; }
            string alt;
            // Kapalı bilgisayarın işlemi "sürüyor" görünmez (bilgisayar açılınca yarıda kaldı olarak işaretlenir)
            var sur = p.Acik ? d?.Islemler.FirstOrDefault(i => i.Suruyor) : null;
            if (sur != null) alt = "Sürüyor: " + IslemKaydi.Adi(sur.Islem, sur.Ad) + (sur.Ilerleme >= 0 ? " %" + sur.Ilerleme : "") + (sur.Asama != "" ? " · " + sur.Asama : "") + " · " + IslemKaydi.Sure(DateTime.Now - sur.Bas);
            else if (d == null || d.Zaman == DateTime.MinValue)
            {
                alt = p.Acik ? (tar ? "Bilgiler alınıyor…" : "Henüz taranmadı") : "Bilgisayar kapalı";
                var son0 = d?.Islemler.FirstOrDefault();
                if (son0 != null && !son0.Suruyor) alt += " · son işlem: " + IslemKaydi.Adi(son0.Islem, son0.Ad) + (son0.Durum == "t" ? " (tamam)" : " (sorunlu: " + son0.Sonuc + ")");
            }
            else if (!p.Acik)
            {
                var en = d.EnOnemli; var baslik = en != null ? en.Baslik : d.KayitliOzet;
                alt = "Kapalı · son durum: " + SeviyeAdi(sv) + (sv >= 1 && baslik != "" ? " · " + baslik : "") + " · " + d.Zaman.ToString("d MMM HH:mm", tr);
            }
            else if (d.Hata != "") alt = d.Hata + (sv >= 1 ? " · önceki taramaya göre: " + (d.EnOnemli?.Baslik ?? d.KayitliOzet) : "");
            else
            {
                var en = d.EnOnemli; int adet = d.Bulgular.Count(b => b.Olasilik >= 1);
                alt = en == null ? (sv >= 1 ? "Önceki sorun bu taramada görünmüyor (sonraki taramada doğrulanınca durum düzelir)" : "Belirgin bir sorun görünmüyor") : en.Baslik + (en.Yeni ? " (ilk kez görüldü, sonraki taramada doğrulanır)" : "") + (adet > 1 ? " · ve " + (adet - 1) + " konu daha" : "");
                alt += " · " + d.Zaman.ToString("d MMM HH:mm", tr);
                var son = d.Islemler.FirstOrDefault(i => !i.Suruyor && (DateTime.Now - i.Bit).TotalHours < 24);
                if (son != null) alt += " · son işlem: " + IslemKaydi.Adi(son.Islem, son.Ad) + (son.Durum == "t" ? " (tamam)" : son.Durum == "y" ? " (yarıda kaldı)" : " (sorunlu)");
            }
            // Yalnızca değişen yazı/renk güncellenir
            if (sk.Rozet.Text != rozet) sk.Rozet.Text = rozet;
            if (sk.Rozet.ForeColor != renk) sk.Rozet.ForeColor = renk;
            if (sk.Alt.Text != alt) sk.Alt.Text = alt;
            var altRenk = sur != null ? Renk.Mavi : p.Acik ? Renk.Yazi2 : Renk.Yazi3;
            if (sk.Alt.ForeColor != altRenk) sk.Alt.ForeColor = altRenk;
            var adRenk = p.Acik ? Renk.Yazi : Renk.Yazi3;
            if (sk.Ad.ForeColor != adRenk) sk.Ad.ForeColor = adRenk;
            sk.Teshis.Enabled = p.Acik; sk.Pn.Cursor = sk.Daire.Cursor = p.Acik ? Cursors.Hand : Cursors.Default;
            sk.Renk = renk;
        }
    }
}
