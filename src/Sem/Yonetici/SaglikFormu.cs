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
    /// <summary>Arama kutusunu ve düğmelerini ana pencerenin üst şeridine veren sayfa (gövde sayfayı kenarına kadar doldurur).</summary>
    interface IUstluSayfa
    {
        IEnumerable<Control> UstDenetimler { get; }
        string BaslikBilgi { get; }
        event Action BaslikDegisti;
    }

    class SaglikDurumu
    {
        /// <summary>Son taramadaki son ölçüm (işlemci, bellek, disk); ayrıntı panelinde gösterilir.</summary>
        public PerfOlcum Olcum;
        /// <summary>Bilgilerin gerçekten okunduğu son tarama; okuma başarısız olunca değişmez.</summary>
        public DateTime SonOkuma;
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

    /// <summary>"Bu uyarıyı gösterme": yalnız bu paneldeki görünümü etkiler, bilgisayarda bir şey değiştirmez.</summary>
    static class SaglikYoksay
    {
        static readonly object k = new object();
        static string Dosya => Path.Combine(Depo.Klasor, "saglik_yoksay.txt");

        // Satır: bilgisayar, kural, başlık, gizlendiği andaki seviye
        static List<string[]> Oku() => Depo.GuvenliOku(Dosya).Select(x => x.Split('\t')).Where(x => x.Length == 4).ToList();
        static void Yaz(List<string[]> l)
        {
            try { Directory.CreateDirectory(Depo.Klasor); Depo.GuvenliYaz(Dosya, new[] { "# gizlenen uyarılar" }.Concat(l.Select(x => string.Join("\t", x)))); } catch { } // başlık: liste boşalınca dosya boş kalmasın (boş dosya yerine .yedek okunur)
        }
        static bool Bu(string[] x, string pc) => x[0].Equals(pc, StringComparison.OrdinalIgnoreCase);

        /// <summary>"Sorun" düzeyindeki hiçbir uyarı gizlenemez.</summary>
        public static bool Gizlenebilir(Bulgu b) => b.Olasilik >= 0 && b.Olasilik < 2;

        public static void Ekle(string pc, string id, string baslik, int seviye)
        {
            lock (k) { var l = Oku(); l.RemoveAll(x => Bu(x, pc) && x[1] == id); l.Add(new[] { pc, id, (baslik ?? "").Replace("\t", " ").Replace("\n", " "), seviye.ToString() }); Yaz(l); }
        }
        public static void Kaldir(string pc, string id) { lock (k) { var l = Oku(); l.RemoveAll(x => Bu(x, pc) && x[1] == id); Yaz(l); } }
        public static List<(string id, string baslik)> Liste(string pc) { lock (k) return Oku().Where(x => Bu(x, pc)).Select(x => (x[1], x[2])).ToList(); }
        static Dictionary<string, int> Seviyeler(string pc)
        {
            lock (k) return Oku().Where(x => Bu(x, pc)).GroupBy(x => x[1]).ToDictionary(x => x.Key, x => { int n; return int.TryParse(x.Last()[3], out n) ? n : -1; });
        }
        /// <summary>Gizlendiği andakinden ağırlaşan uyarı geri gelir.</summary>
        static bool Gizli(Dictionary<string, int> gizli, Bulgu b) { int s; return Gizlenebilir(b) && gizli.TryGetValue(b.Id, out s) && b.Olasilik <= s; }

        public static List<Bulgu> Suz(string pc, List<Bulgu> b)
        {
            var gizli = Seviyeler(pc);
            return gizli.Count == 0 ? b : b.Where(x => !Gizli(gizli, x)).ToList();
        }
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
                else { SaatIsle(p, m, sw.ElapsedMilliseconds); var ol = PerfOlcum.Coz(m.Veri); d.Olcum = ol.LastOrDefault(); d.Bulgular = Teshis.Incele(m, ol, "", null, null); } // gizlenenler doğrulamadan sonra süzülür (rozetten de düşsün)
                try { var r = Baglanti.Gonder(p.Ip, new Mesaj("ISLEMLER"), 15000); if (r.Tamam) d.Islemler = IslemKaydi.Coz(r.Veri); } catch { }
            }
            catch (Exception e) { d.Hata = "Ulaşılamadı: " + e.Message; }
            if (d.Hata != "" && once != null)
            {
                // Okunamadıysa önceki sonuç korunur (tek başarısız okuma rozeti değiştirmez)
                d.Bulgular = once.Bulgular; d.Olcum = once.Olcum; d.Ham = once.Ham; d.Etkin = once.Etkin; d.KayitliOzet = once.KayitliOzet; d.SonOkuma = once.SonOkuma;
            }
            else if (d.Hata == "") { d.SonOkuma = d.Zaman; Dogrula(d, once); }
            // Gizlenen uyarı rozet ve özetten de hemen düşer
            var kalan = SaglikYoksay.Suz(p.Ad, d.Bulgular);
            foreach (var x in d.Bulgular.Except(kalan)) { d.Ham.Remove(x.Id); d.Etkin.Remove(x.Id); }
            d.Bulgular = kalan;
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
                var d = new SaglikDurumu { Zaman = z, SonOkuma = z, KayitliOzet = a[2] };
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

    /// <summary>
    /// Merkez > Sağlık: solda bilgisayarlar (sorunlular üstte), sağda seçilenin durumu, bulgusu, ölçümleri ve onarımlar.
    /// Ctrl/Shift ile birden çok bilgisayar seçilir; onarımlar seçilen açık bilgisayarların hepsine uygulanır.
    /// </summary>
    class SaglikForm : ModernForm, IUstluSayfa
    {
        readonly List<Pc> pcler; readonly Action<string, int> kaydet; readonly Action degisti;
        readonly HashSet<string> secili = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> taraniyor = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly SaglikListesi liste; readonly Panel listeKutu; readonly TabloBaslik baslik;
        readonly RaporAlt alt = new RaporAlt();
        readonly Denetci denetci = new Denetci();
        readonly Buton taraDugme;
        readonly System.Windows.Forms.Timer canli = new System.Windows.Forms.Timer { Interval = 5000 };
        const int SAd = 0, SDurum = 1, SAciklama = 2, SSon = 3;
        int siraSutun = -1; bool siraTers, dolduruluyor;

        public IEnumerable<Control> UstDenetimler => new Control[] { taraDugme };
        public string BaslikBilgi { get; private set; } = "";
        public event Action BaslikDegisti;

        public SaglikForm(List<Pc> pcler, Action<string, int> kaydet, Action degisti) : base("Bilgisayar sağlığı", 880, 540)
        {
            SabitBoyut = true; this.pcler = pcler.ToList(); this.kaydet = kaydet; this.degisti = degisti;
            taraDugme = new Buton("Yeniden tara", Ik.Yenile, ButonTuru.Ikincil) { Height = Tema.S(Olcu.ButonKucuk) };
            taraDugme.Click += (s, e) => Yenile(true);
            baslik = new TabloBaslik { Sutunlar = Sutunlar, KendiSirasi = SDurum };
            baslik.Tikla += k =>
            {
                if (k == SAciklama) k = SDurum;
                if (siraSutun == k) { if (siraTers) { siraSutun = -1; siraTers = false; } else siraTers = true; } else { siraSutun = k; siraTers = false; }
                baslik.SiraSutun = siraSutun; baslik.SiraTers = siraTers; baslik.Invalidate(); Sirala();
            };
            liste = new SaglikListesi(this);
            listeKutu = InceKaydirma.Sar(liste);
            liste.SelectedIndexChanged += (s, e) => { if (dolduruluyor) return; secili.Clear(); foreach (Pc p in liste.SelectedItems) secili.Add(p.Ad); DenetciGuncelle(); };
            liste.DoubleClick += (s, e) => { int i = liste.IndexFromPoint(liste.PointToClient(Cursor.Position)); if (i >= 0 && i < liste.Items.Count) TeshisAc((Pc)liste.Items[i]); };
            liste.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Enter && liste.SelectedItem is Pc p) { TeshisAc(p); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.A) { dolduruluyor = true; for (int i = 0; i < liste.Items.Count; i++) liste.SetSelected(i, true); dolduruluyor = false; foreach (var q in this.pcler) secili.Add(q.Ad); DenetciGuncelle(); e.Handled = e.SuppressKeyPress = true; }
                else if (e.KeyCode == Keys.F5) { Yenile(true); e.Handled = true; }
                else if ((e.KeyCode == Keys.Apps || e.KeyCode == Keys.F10 && e.Shift) && liste.SelectedIndex >= 0)
                { var r = liste.GetItemRectangle(liste.SelectedIndex); Menu(liste.PointToScreen(new Point(Tema.S(28), r.Bottom))); e.Handled = true; }
            };
            liste.MouseUp += (s, e) =>
            {
                if (e.Button != MouseButtons.Right) return;
                int i = liste.IndexFromPoint(e.Location); if (i < 0 || i >= liste.Items.Count) return;
                if (!liste.GetSelected(i)) { liste.ClearSelected(); liste.SetSelected(i, true); }
                Menu(liste.PointToScreen(e.Location));
            };
            Icerik.Controls.AddRange(new Control[] { baslik, listeKutu, alt, denetci });
            Icerik.Resize += (s, e) => Diz();
            Diz(); Sirala(); BaslikYaz(); AltYaz();
            Shown += (s, e) =>
            {
                Sirala(); if (liste.Items.Count > 0 && liste.SelectedIndex < 0) liste.SelectedIndex = 0;
                Yenile(false);
            };
            // Süren işlem varken satırlar 5 sn'de bir güncellenir
            canli.Tick += (s, e) => { if (!Gorunurluk.Gizli(this)) CanliGuncelle(); }; canli.Start(); FormClosed += (s, e) => canli.Dispose();
        }

        internal void OnizlemeSec(params string[] adlar)
        {
            liste.ClearSelected();
            for (int i = 0; i < liste.Items.Count; i++) if (adlar.Contains(((Pc)liste.Items[i]).Ad)) liste.SetSelected(i, true);
        }
        internal void OnizlemeTaraniyor(params string[] adlar) { foreach (var a in adlar) taraniyor.Add(a); yenileSuruyor = true; taraDugme.Enabled = false; Ciz(); AltYaz(); }

        internal static List<(int kod, string ad, RectangleF alan)> Sutunlar(int genislik)
        {
            float x = Tema.S(28), w = genislik - x - Tema.S(12);
            var r = new List<(int, string, RectangleF)>();
            foreach (var (kod, ad, oran) in new[] { (SAd, "Bilgisayar", .23f), (SDurum, "Durum", .16f), (SAciklama, "Açıklama", .44f), (SSon, "Son işlem", .17f) }) { r.Add((kod, ad, new RectangleF(x, 0, w * oran - Tema.S(8), 0))); x += w * oran; }
            return r;
        }

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height, pay = Tema.S(16);
            int dw = w >= Tema.S(760) ? Tema.S(Olcu.Denetci) : 0, lw = w - dw, altH = Tema.S(36);
            int y = Tema.S(6);
            baslik.SetBounds(pay, y, Math.Max(0, lw - pay - Tema.S(16)), Tema.S(30)); y += Tema.S(30);
            listeKutu.SetBounds(pay, y, Math.Max(0, lw - pay - Tema.S(4)), Math.Max(Tema.S(40), h - y - altH));
            alt.SetBounds(0, h - altH, lw, altH);
            // Dar pencerede ayrıntı paneli kalkar; Teşhis ve onarımlar sağ tık menüsündedir
            Tema.KendiGorunur(denetci); denetci.Visible = dw > 0;
            if (dw > 0) denetci.SetBounds(w - dw, 0, dw, h);
        }

        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        void Sirala()
        {
            var l = pcler.OrderBy(p => 0);
            switch (siraSutun)
            {
                case SAd: l = siraTers ? pcler.OrderByDescending(p => p.Baslik, StringComparer.CurrentCulture) : pcler.OrderBy(p => p.Baslik, StringComparer.CurrentCulture); break;
                case SSon: l = siraTers ? pcler.OrderBy(SonIslemZamani) : pcler.OrderByDescending(SonIslemZamani); break;
                default: l = siraTers ? pcler.OrderByDescending(Sira) : pcler.OrderBy(Sira); break;
            }
            var yeni = l.ThenBy(p => p.Baslik, StringComparer.CurrentCulture).ToList();
            if (liste.Items.Count == yeni.Count && yeni.SequenceEqual(liste.Items.Cast<Pc>())) { liste.Invalidate(); return; }
            dolduruluyor = true; liste.BeginUpdate(); int ust = liste.TopIndex;
            liste.Items.Clear(); foreach (var p in yeni) liste.Items.Add(p);
            for (int i = 0; i < yeni.Count; i++) if (secili.Contains(yeni[i].Ad)) liste.SetSelected(i, true);
            if (ust >= 0 && ust < yeni.Count) liste.TopIndex = ust;
            liste.EndUpdate(); dolduruluyor = false; liste.Invalidate();
        }

        /// <summary>Kendi sırası: sorunlular, dikkat isteyenler, okunamayanlar, taranmayanlar, iyiler, kapalılar.</summary>
        static int Sira(Pc p)
        {
            if (!p.Acik) return 9;
            SaglikTarama.Son.TryGetValue(p.Ad, out var d);
            if (d == null || d.Zaman == DateTime.MinValue) return 3;
            return d.Seviye == 2 ? 0 : d.Seviye == 1 ? 1 : d.Hata != "" ? 2 : 4;
        }
        static DateTime SonIslemZamani(Pc p) => SaglikTarama.Son.TryGetValue(p.Ad, out var d) ? d.Islemler.Select(i => i.Suruyor ? DateTime.MaxValue : i.Bit).DefaultIfEmpty(DateTime.MinValue).Max() : DateTime.MinValue;

        void TeshisAc(Pc p)
        {
            if (!p.Acik) { alt.Mesaj(p.Baslik + " kapalı. Teşhis için açık olmalı.", true); return; }
            using (var f = new TeshisForm(p, pcler, kaydet)) f.ShowDialog(Sahip);
            Task.Run(() => { SaglikTarama.Tara(p); Ui(() => { Guncelle(p); degisti?.Invoke(); }); });
        }

        static readonly (string islem, string ikon, string ipucu)[] onarimlar =
        { ("temp", Ik.Sil, ""), ("defender", Ik.Kalkan, ""), ("saat", Ik.Saat, ""), ("sicaklik", Ik.Aktivite, "sürücü kurar"), ("checkup", Ik.Kalp, "uzun sürer") };

        void Menu(Point ekran)
        {
            var l = SeciliPcler(); if (l.Count == 0) return;
            var m = new AcilirMenu();
            if (l.Count == 1) { var p = l[0]; m.Ekle("Teşhis", Ik.Kalp, () => TeshisAc(p)); m.Ayrac(); }
            if (l.Any(p => p.Acik)) foreach (var o in onarimlar) { var isl = o.islem; m.Ekle(IslemKaydi.Adi(isl, ""), o.ikon, () => Toplu(isl, ""), false, o.ipucu); }
            m.Ayrac(); m.Ekle("Hepsini yeniden tara", Ik.Yenile, () => Yenile(true), false, "F5");
            m.NoktadaGoster(this, ekran);
        }

        bool topluSuruyor, yenileSuruyor; // aynı işlem cevap gelmeden ikinci kez başlatılmaz

        void Toplu(string islem, string ad)
        {
            if (topluSuruyor) { alt.Mesaj("Önceki işlem başlatılıyor, biraz bekleyin."); return; }
            var hedef = pcler.Where(p => p.Acik && secili.Contains(p.Ad)).ToList();
            int kapali = secili.Count - hedef.Count;
            if (hedef.Count == 0) { MK.Bilgi(this, "Açık bilgisayar seçin", "Listeden bir ya da daha fazla açık bilgisayar seçin (Ctrl ile birden çok)."); return; }
            if (hedef.Count == 1 && Suruyor(hedef[0], islem, ad)) { alt.Mesaj(IslemKaydi.Adi(islem, ad) + " bu bilgisayarda zaten sürüyor."); return; }
            string metin = TeshisForm.OnayMetni(islem, ad) + (kapali > 0 ? "\n\nSeçilen " + kapali + " kapalı bilgisayar atlanır." : "") + "\n\nPencereyi kapatabilirsiniz, iş bilgisayarda sürer.";
            if (MK.Sor(this, IslemKaydi.Adi(islem, ad) + ", " + (hedef.Count == 1 ? hedef[0].Baslik : hedef.Count + " bilgisayar"), metin, "Başlat") != true) return;
            alt.Mesaj(hedef.Count == 1 ? hedef[0].Baslik + ": başlatılıyor…" : hedef.Count + " bilgisayarda başlatılıyor…");
            topluSuruyor = true;
            Task.Run(() =>
            {
                int ok = 0; var hatalar = new ConcurrentBag<string>();
                Parallel.ForEach(hedef, new ParallelOptions { MaxDegreeOfParallelism = 4 }, p =>
                {
                    try
                    {
                        var r = Baglanti.Gonder(p.Ip, new Mesaj("PERF_COZ") { ["islem"] = islem, ["ad"] = ad }, 120000);
                        if (r.Tamam || r["id"] != "") Interlocked.Increment(ref ok); else hatalar.Add(p.Baslik + ": " + SaglikTarama.HataMetni(r["aciklama"]));
                    }
                    catch (Exception e) { hatalar.Add(p.Baslik + ": " + SaglikTarama.HataMetni(e.Message)); }
                    IslemleriAl(p);
                });
                Ui(() =>
                {
                    topluSuruyor = false;
                    var ne = IslemKaydi.Adi(islem, ad);
                    alt.Mesaj((ok == 0 ? ne + " başlatılamadı" : hedef.Count == 1 ? hedef[0].Baslik + ": " + ne + " başladı" : ne + " " + ok + " bilgisayarda başladı") + (hatalar.Count > 0 ? ". Olmayanlar: " + string.Join(", ", hatalar) : ""), hatalar.Count > 0);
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
            if (hedef.Count == 0) { if (hepsi) alt.Mesaj("Açık bilgisayar yok.", true); else AltYaz(); return; }
            if (yenileSuruyor) return;
            yenileSuruyor = true; taraDugme.Enabled = false; alt.Mesaj("");
            foreach (var p in hedef) taraniyor.Add(p.Ad);
            Ciz(); AltYaz();
            Task.Run(() =>
            {
                Parallel.ForEach(hedef, new ParallelOptions { MaxDegreeOfParallelism = 3 }, p =>
                {
                    var d = SaglikTarama.Tara(p);
                    foreach (var b in SaglikTarama.YeniCiddi(p, d)) kaydet?.Invoke(p.Baslik + ": " + b, 2);
                    Ui(() => { taraniyor.Remove(p.Ad); Guncelle(p); AltYaz(); });
                });
                Ui(() => { yenileSuruyor = false; taraDugme.Enabled = true; Sirala(); AltYaz(); degisti?.Invoke(); });
            });
        }

        void AltYaz()
        {
            int acik = pcler.Count(p => p.Acik);
            alt.Sag = acik + " açık" + (acik < pcler.Count ? ", " + (pcler.Count - acik) + " kapalı" : "");
            if (taraniyor.Count > 0) { alt.Durum("Taranıyor, " + taraniyor.Count + " bilgisayar kaldı", Renk.Mavi, Renk.Yazi2, ""); return; }
            var z = SaglikTarama.Son.Values.Select(d => d.SonOkuma).DefaultIfEmpty(DateTime.MinValue).Max();
            alt.Durum(z == DateTime.MinValue ? "Henüz tarama yapılmadı" : "Son tarama " + Zaman(z) + ". Açık bilgisayarlar 6 saatte bir taranır.", Color.Empty, Renk.Yazi2, "Yeni bir ciddi sorun çıkarsa Etkinlik sayfasına da yazılır.");
        }

        void BaslikYaz()
        {
            int sorun = pcler.Count(p => Sira(p) == 0), dikkat = pcler.Count(p => Sira(p) == 1);
            var y = sorun > 0 ? sorun + " bilgisayarda sorun var" + (dikkat > 0 ? ", " + dikkat + " dikkat istiyor" : "") : dikkat > 0 ? dikkat + " bilgisayar dikkat istiyor" : pcler.Any(p => Sira(p) == 4) ? "Sorun görünmüyor" : "Bilgisayarların durumu ve bakımı";
            if (y == BaslikBilgi) return;
            BaslikBilgi = y; AltBaslik = y; BaslikDegisti?.Invoke();
        }

        void Ciz() { liste.Invalidate(); DenetciGuncelle(); BaslikYaz(); }
        void Guncelle(Pc p) { liste.Invalidate(); if (secili.Contains(p.Ad)) DenetciGuncelle(); BaslikYaz(); }

        List<Pc> SeciliPcler() => liste.Items.Cast<Pc>().Where(p => secili.Contains(p.Ad)).ToList();
        static bool Suruyor(Pc p, string islem, string ad) => SaglikTarama.Son.TryGetValue(p.Ad, out var d) && d.Islemler.Any(i => i.Suruyor && i.Islem == islem && (ad == "" || i.Ad == ad));

        /// <summary>"bugün 16:40", "dün 09:05", "18 Ara 10:20".</summary>
        internal static string Zaman(DateTime z) => (z.Date == DateTime.Today ? "bugün " : z.Date == DateTime.Today.AddDays(-1) ? "dün " : z.ToString("d MMM ", new CultureInfo("tr-TR"))) + z.ToString("HH:mm");
        static string Bas(string s) => s == "" ? "" : char.ToUpper(s[0], new CultureInfo("tr-TR")) + s.Substring(1);

        void DenetciGuncelle()
        {
            var l = SeciliPcler(); var ic = new DenetciIcerik();
            if (l.Count == 0) { ic.Baslik = pcler.Count == 0 ? "Bilgisayar yok" : "Bilgisayar seçin"; ic.Aciklama = pcler.Count == 0 ? "Bilgisayarlar sayfasından ekleyin." : "Durumu, bulunan sorun ve onarımlar burada görünür."; ic.Imza = "bos"; denetci.Kur(ic); return; }
            if (l.Count > 1)
            {
                int kapali = l.Count(p => !p.Acik);
                ic.Baslik = l.Count + " bilgisayar seçili"; ic.Liste = l;
                ic.Aciklama = kapali == l.Count ? "Hepsi kapalı. Onarım için açık olmalılar." : kapali > 0 ? "İşlemler açık olan " + (l.Count - kapali) + " bilgisayarda yapılır." : "";
                if (kapali < l.Count) Onarimlar(ic, null, "");
                ic.Imza = "cok" + (kapali < l.Count);
                denetci.Kur(ic); return;
            }
            var pc = l[0]; SaglikTarama.Son.TryGetValue(pc.Ad, out var d); var s = Satir(pc);
            bool tar = taraniyor.Contains(pc.Ad), okundu = d != null && d.SonOkuma > DateTime.MinValue;
            var en = d?.EnOnemli; int adet = d?.Bulgular.Count(b => b.Olasilik >= 1) ?? 0;
            var sur = pc.Acik ? d?.Islemler.FirstOrDefault(i => i.Suruyor) : null;
            ic.Baslik = pc.Baslik; ic.DurumRenk = s.renk == Renk.Yazi3 ? Renk.Yazi2 : Renk.Metin(s.renk);
            ic.Durum = (!pc.Acik ? "Kapalı" : s.seviye == "İyi" ? "Sorun görünmüyor" : s.seviye + (adet > 1 ? ", " + adet + " konu" : "")) + (tar && s.seviye != "Taranıyor" ? ", yeniden taranıyor" : "");
            if (sur != null) ic.Not = new DenetciNotu { Baslik = IslemKaydi.Adi(sur.Islem, sur.Ad) + " sürüyor" + (sur.Ilerleme >= 0 ? ", %" + sur.Ilerleme : ""), Metin = (sur.Asama != "" ? sur.Asama + ". " : "") + "Pencereyi kapatabilirsiniz, iş sürer.", Renk = Renk.Vurgu, Zemin = Renk.VurguZemin, Ikon = Ik.Yenile, Ilerleme = sur.Ilerleme };
            else if (pc.Acik && !tar && d != null && d.Hata != "") ic.Not = new DenetciNotu { Baslik = "Şimdi okunamadı", Metin = (d.Hata.StartsWith("Ulaşılamadı: ") ? d.Hata.Substring(13) : d.Hata).TrimEnd('.') + "." + (okundu ? " Aşağıdakiler " + Zaman(d.SonOkuma) + " taramasından." : ""), Renk = Renk.TuruncuKoyu, Zemin = Renk.TuruncuZemin, Ikon = Ik.Kopuk };
            else if (en != null) ic.Not = new DenetciNotu
            {
                Baslik = en.Baslik, Metin = (en.Kanit + (en.Yeni ? " İlk kez görüldü, sonraki taramada doğrulanır." : "")).Trim(), Ikon = Ik.Uyari,
                Renk = en.Olasilik >= 2 ? Renk.HataKoyu : Renk.TuruncuKoyu, Zemin = en.Olasilik >= 2 ? Renk.Ton(Renk.Hata, 0.08) : Renk.TuruncuZemin
            };
            // Süren iş ya da okuma hatası kutuyu aldıysa bulgu bilgilerde kalır
            if (en != null && ic.Not != null && ic.Not.Baslik != en.Baslik) ic.Bilgiler.Add((pc.Acik ? "Bulgu" : "Son bulgu", en.Baslik, null));
            if (!pc.Acik && PcBilgi.SonGorulme(pc) != "") ic.Bilgiler.Add(("Son görülme", Bas(PcBilgi.SonGorulme(pc)), null));
            var o = d?.Olcum;
            if (o != null && pc.Acik)
            {
                ic.Bilgiler.Add(("İşlemci", "%" + o.Cpu + (o.Sicaklik > 0 ? ", " + o.Sicaklik + " °C" : ""), null));
                ic.Bilgiler.Add(("Bellek", "%" + o.Ram + (o.RamMb > 0 ? ", " + (o.RamMb / 1024.0).ToString("0.0", new CultureInfo("tr-TR")) + " GB kullanılıyor" : ""), null));
                ic.Bilgiler.Add(("Disk etkinliği", "%" + o.Disk, null));
            }
            if (okundu) ic.Bilgiler.Add(("Son tarama", Bas(Zaman(d.SonOkuma)), null));
            var bit = d?.Islemler.FirstOrDefault(i => !i.Suruyor);
            if (bit != null) ic.Bilgiler.Add(("Son işlem", IslemKaydi.Adi(bit.Islem, bit.Ad), null));
            string coz = "", cozAd = "";
            if (pc.Acik)
            {
                if (en != null && en.Coz != "" && sur == null) { coz = en.Coz; cozAd = en.CozAd; var m = en.CozMetin != "" && en.CozMetin != "Çöz" ? en.CozMetin : IslemKaydi.Adi(coz, cozAd); ic.Birincil = (m, "", () => Toplu(coz, cozAd)); ic.Ikincil = ("Teşhisi aç", Ik.Kalp, () => TeshisAc(pc)); }
                else ic.Birincil = ("Teşhisi aç", Ik.Kalp, () => TeshisAc(pc));
                Onarimlar(ic, pc, coz);
            }
            else ic.Aciklama = "Teşhis ve onarım için bilgisayar açık olmalı.";
            ic.Imza = "tek|" + pc.Ad + "|" + pc.Acik + "|" + coz + "|" + cozAd + "|" + string.Join(",", d?.Islemler.Where(i => i.Suruyor).Select(i => i.Islem) ?? new string[0]);
            denetci.Kur(ic);
        }

        /// <summary>Onarım satırları; ana düğmede olan ayrıca yazılmaz, süren iş "sürüyor" görünür.</summary>
        void Onarimlar(DenetciIcerik ic, Pc tek, string haric)
        {
            foreach (var o in onarimlar.Where(x => x.islem != haric))
            {
                var isl = o.islem; bool sur = tek != null && Suruyor(tek, isl, "");
                ic.Islemler.Add((IslemKaydi.Adi(isl, ""), o.ikon, () => Toplu(isl, ""), sur ? "sürüyor" : o.ipucu, false, false));
            }
        }

        /// <summary>Satırın renk, durum, açıklama ve son işlem yazıları (liste ve ayrıntı aynı hesabı kullanır).</summary>
        internal (Color renk, string seviye, string aciklama, string son) Satir(Pc p)
        {
            SaglikTarama.Son.TryGetValue(p.Ad, out var d);
            bool tar = taraniyor.Contains(p.Ad), hic = d == null || d.Zaman == DateTime.MinValue;
            int sv = hic ? -2 : d.Seviye;
            Color renk; string seviye;
            if (!p.Acik) { renk = Renk.Yazi3; seviye = "Kapalı"; }
            else if (tar && (hic || d.SonOkuma == DateTime.MinValue)) { renk = Renk.Mavi; seviye = "Taranıyor"; }
            else if (sv == 2) { renk = Renk.Hata; seviye = "Sorun"; }
            else if (sv == 1) { renk = Renk.Turuncu; seviye = "Dikkat"; }
            else if (!hic && d.Hata != "") { renk = Renk.Yazi3; seviye = "Okunamadı"; }
            else if (!hic) { renk = Renk.Yesil; seviye = "İyi"; }
            else { renk = Renk.Yazi3; seviye = "Taranmadı"; }
            string yazi, enBaslik = d?.EnOnemli?.Baslik ?? d?.KayitliOzet ?? "";
            // Kapalı bilgisayarın işlemi "sürüyor" görünmez (bilgisayar açılınca yarıda kaldı olarak işaretlenir)
            var sur = p.Acik ? d?.Islemler.FirstOrDefault(i => i.Suruyor) : null;
            if (sur != null) yazi = IslemKaydi.Adi(sur.Islem, sur.Ad) + " sürüyor" + (sur.Ilerleme >= 0 ? ", %" + sur.Ilerleme : "");
            else if (!p.Acik) yazi = sv >= 1 && enBaslik != "" ? "Son bulgu: " + enBaslik : PcBilgi.SonGorulme(p) == "" ? "" : "Son görülme " + PcBilgi.SonGorulme(p);
            else if (seviye == "Taranıyor") yazi = "Bilgiler alınıyor…";
            else if (hic) yazi = "Henüz taranmadı";
            else if (d.Hata != "") yazi = sv >= 1 && enBaslik != "" ? enBaslik + " (şimdi okunamadı)" : d.Hata.StartsWith("Ulaşılamadı") ? "Bilgisayara ulaşılamadı" : d.Hata;
            else
            {
                int adet = d.Bulgular.Count(b => b.Olasilik >= 1);
                yazi = d.EnOnemli == null ? (sv >= 1 ? "Önceki sorun bu taramada görünmüyor" : "Sorun görünmüyor") : enBaslik + (adet > 1 ? ", " + (adet - 1) + " konu daha" : "");
            }
            string son = "";
            if (sur != null) son = "Sürüyor";
            else if (d?.Islemler.FirstOrDefault(i => !i.Suruyor) is IslemKaydi bit) son = Bas(Zaman(bit.Bit)) + (bit.Durum == "t" ? "" : bit.Durum == "y" ? ", yarıda" : ", olmadı");
            return (renk, seviye, yazi, son);
        }

        /// <summary>Bilgisayar satırları: durum noktası, ad, durum sözcüğü, açıklama, son işlem. Seçili satır açık mavi, solunda vurgu çubuğu.</summary>
        class SaglikListesi : CizimListesi
        {
            readonly SaglikForm f;
            public SaglikListesi(SaglikForm f) { this.f = f; ItemHeight = Tema.S(Olcu.ListeSatiri); SelectionMode = SelectionMode.MultiExtended; AccessibleName = "Bilgisayarlar"; }
            int Gen => Math.Min(Width, Parent?.Width ?? Width) - Tema.S(12);
            protected override void BosCiz(Graphics g) { Tema.Kaliteli(g); Tema.BosCiz(g, new Rectangle(0, 0, Gen, ClientSize.Height), Ik.Masaustu, "Bilgisayar yok", "Bilgisayarlar sayfasından ekleyin."); }
            protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
            protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }
            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= Items.Count) return;
                if (Tema.Mono) { SatirCiz(e); return; }
                using (var bg = BufferedGraphicsManager.Current.Allocate(e.Graphics, e.Bounds)) { SatirCiz(new DrawItemEventArgs(bg.Graphics, e.Font, e.Bounds, e.Index, e.State, e.ForeColor, e.BackColor)); bg.Render(e.Graphics); }
            }
            void SatirCiz(DrawItemEventArgs e)
            {
                var p = (Pc)Items[e.Index]; var g = e.Graphics; Tema.Kaliteli(g); var b = e.Bounds;
                using (var z = new SolidBrush(Renk.Zemin)) g.FillRectangle(z, b);
                bool sec = (e.State & DrawItemState.Selected) != 0;
                var r = new RectangleF(b.X, b.Y, Gen, b.Height);
                if (sec) Tema.SeciliSatir(g, r); else if (e.Index == Uzerinde) Tema.Doldur(g, r, Tema.S(4), Renk.Hover);
                if (Focused && ShowFocusCues && (e.State & DrawItemState.Focus) != 0) Tema.OdakCiz(g, r, Tema.S(4));
                var (renk, seviye, yazi, son) = f.Satir(p); var s = Sutunlar(Gen);
                bool dikkat = p.Acik && (seviye == "Sorun" || seviye == "Dikkat");
                Tema.Nokta(g, b.X + Tema.S(14), b.Y + b.Height / 2f, renk, 8);
                var fn = Tema.Yazi(Tema.Pt.Govde); var fk = Tema.YaziKalin(Tema.Pt.Govde);
                RectangleF H(int i) => new RectangleF(b.X + s[i].alan.X, b.Y, s[i].alan.Width, b.Height);
                Tema.YaziCiz(g, p.Baslik, sec ? fk : fn, p.Acik || sec ? Renk.Yazi : Renk.Yazi2, H(0));
                Tema.YaziCiz(g, seviye, dikkat ? fk : fn, dikkat ? Renk.Metin(renk) : Renk.Yazi2, H(1));
                Tema.YaziCiz(g, yazi, fn, dikkat ? Renk.Yazi : Renk.Yazi2, H(2));
                Tema.YaziCiz(g, son == "" ? "—" : son, fn, son == "" ? Renk.Yazi3 : Renk.Yazi2, H(3));
            }
        }
    }
}
