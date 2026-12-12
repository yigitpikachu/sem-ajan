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
        /// <summary>Son taramadaki son ölçüm (işlemci, bellek, disk); ayrıntı panelinde gösterilir.</summary>
        public PerfOlcum Olcum;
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
                else { SaatIsle(p, m, sw.ElapsedMilliseconds); var ol = PerfOlcum.Coz(m.Veri); d.Olcum = ol.LastOrDefault(); d.Bulgular = Teshis.Incele(m, ol, "", null, null); }
                try { var r = Baglanti.Gonder(p.Ip, new Mesaj("ISLEMLER"), 15000); if (r.Tamam) d.Islemler = IslemKaydi.Coz(r.Veri); } catch { }
            }
            catch (Exception e) { d.Hata = "Ulaşılamadı: " + e.Message; }
            if (d.Hata != "" && once != null)
            {
                // Okunamadıysa önceki sonuç korunur (tek başarısız okuma rozeti değiştirmez)
                d.Bulgular = once.Bulgular; d.Olcum = once.Olcum; d.Ham = once.Ham; d.Etkin = once.Etkin; d.KayitliOzet = once.KayitliOzet;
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

    /// <summary>
    /// Merkez > Sağlık (B05): solda bilgisayar listesi (Ad · Durum · Son işlem), sağda seçilenin ayrıntısı: bulgu kutusu, çözüm düğmeleri,
    /// ölçümler ve diğer onarımlar. Ctrl/Shift ile birden çok bilgisayar seçilir; onarımlar seçilenlerin hepsine uygulanır.
    /// </summary>
    class SaglikForm : ModernForm
    {
        readonly List<Pc> pcler; readonly Action<string, int> kaydet; readonly Action degisti;
        readonly HashSet<string> secili = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> taraniyor = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly Label durum;
        readonly SaglikListesi liste; readonly Panel listeKutu; readonly TabloBasligi baslik;
        readonly SaglikDenetci denetci;
        readonly System.Windows.Forms.Timer canli = new System.Windows.Forms.Timer { Interval = 5000 };

        public SaglikForm(List<Pc> pcler, Action<string, int> kaydet, Action degisti) : base("Bilgisayar sağlığı", 1000, 600)
        {
            SabitBoyut = true; this.pcler = pcler.OrderBy(p => p.Acik ? 0 : 1).ThenBy(p => p.Baslik).ToList(); this.kaydet = kaydet; this.degisti = degisti;
            durum = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); durum.AutoEllipsis = true; durum.TextAlign = ContentAlignment.MiddleLeft;
            taraDugme = new Buton("Hepsini yeniden tara", Ik.Yenile, ButonTuru.Ikincil);
            taraDugme.Click += (s, e) => Yenile(true);
            baslik = new TabloBasligi(("Ad", 0.38f), ("Durum", 0.42f), ("Son işlem", 0.20f)) { Sol = Tema.S(64) };
            liste = new SaglikListesi(this);
            listeKutu = InceKaydirma.Sar(liste);
            liste.SelectedIndexChanged += (s, e) => { secili.Clear(); foreach (Pc p in liste.SelectedItems) secili.Add(p.Ad); DenetciGuncelle(); };
            liste.DoubleClick += (s, e) => { if (liste.SelectedItem is Pc p) TeshisAc(p); };
            liste.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter && liste.SelectedItem is Pc p) TeshisAc(p); };
            denetci = new SaglikDenetci();
            denetci.Teshis += TeshisAc;
            denetci.Islem += (islem, ad) => Toplu(islem, ad);
            foreach (var p in this.pcler) liste.Items.Add(p);
            Icerik.Controls.AddRange(new Control[] { durum, taraDugme, baslik, listeKutu, denetci });
            Icerik.Resize += (s, e) => Diz();
            Diz();
            Shown += (s, e) => { Ciz(); if (liste.Items.Count > 0 && liste.SelectedIndex < 0) liste.SelectedIndex = IlkSorunlu(); Yenile(false); };
            // Süren işlem varken satırlar 5 sn'de bir güncellenir
            canli.Tick += (s, e) => { if (!Gorunurluk.Gizli(this)) CanliGuncelle(); }; canli.Start(); FormClosed += (s, e) => canli.Dispose();
        }

        internal void OnizlemeSec(params string[] adlar)
        {
            liste.ClearSelected();
            for (int i = 0; i < pcler.Count; i++) if (adlar.Contains(pcler[i].Ad)) liste.SetSelected(i, true);
        }

        int IlkSorunlu()
        {
            for (int i = 0; i < pcler.Count; i++) if (pcler[i].Acik && SaglikTarama.Son.TryGetValue(pcler[i].Ad, out var d) && d.Seviye >= 1) return i;
            return 0;
        }

        void Diz()
        {
            int w = Icerik.ClientSize.Width, h = Icerik.ClientSize.Height;
            int ustH = Tema.S(Olcu.Buton);
            taraDugme.Location = new Point(w - taraDugme.Width, 0);
            int dw = w >= Tema.S(760) ? Tema.S(Olcu.Denetci + 20) : 0;
            int lw = w - dw - (dw > 0 ? Tema.S(20) : 0);
            durum.SetBounds(0, 0, Math.Max(0, taraDugme.Left - Tema.S(12)), ustH);
            int y = ustH + Tema.S(10);
            baslik.SetBounds(0, y, lw, Tema.S(30)); y += Tema.S(32);
            listeKutu.SetBounds(0, y, lw, Math.Max(Tema.S(40), h - y));
            if (dw > 0) denetci.SetBounds(w - dw, ustH + Tema.S(10), dw, h - ustH - Tema.S(10)); else denetci.SetBounds(-Tema.S(3000), 0, Tema.S(300), Tema.S(100));
        }

        void Ui(Action a) { try { if (!IsDisposed && IsHandleCreated) BeginInvoke(a); } catch { } }

        void TeshisAc(Pc p)
        {
            if (!p.Acik) { durum.Text = p.Baslik + " kapalı; teşhis için açık olmalı."; return; }
            using (var f = new TeshisForm(p, pcler, kaydet)) f.ShowDialog(Sahip);
            Task.Run(() => { SaglikTarama.Tara(p); Ui(() => { Guncelle(p); degisti?.Invoke(); }); });
        }

        void Toplu(string islem) => Toplu(islem, "");
        Buton taraDugme;
        bool topluSuruyor, yenileSuruyor; // aynı işlem cevap gelmeden ikinci kez başlatılmaz

        void Toplu(string islem, string ad)
        {
            if (topluSuruyor) { durum.Text = "Önceki işlem başlatılıyor, biraz bekleyin…"; return; }
            var hedef = pcler.Where(p => p.Acik && secili.Contains(p.Ad)).ToList();
            if (hedef.Count == 0) { MK.Bilgi(this, "Açık bilgisayar seçin", "Listeden bir ya da daha fazla açık bilgisayar seçin (Ctrl ile birden çok)."); return; }
            string metin; TeshisForm.Onayli.TryGetValue(islem, out metin);
            if (islem == "sicaklik") metin = "Seçilen bilgisayarlara açık kaynaklı LibreHardwareMonitor'un imzalı sürücüsü (PawnIO) kurulur; işlemci sıcaklığı ve fan devri ölçülmeye başlar. Her bilgisayarda Geri al ile kaldırılabilir.";
            if (MK.Sor(this, IslemKaydi.Adi(islem, ad) + " · " + (hedef.Count == 1 ? hedef[0].Baslik : hedef.Count + " bilgisayar"), (metin ?? "İşlem seçilen bilgisayarlarda başlatılır.") + "\n\nİlerleme bu listede ve bilgisayarın Teşhis'inde görünür.", "Başlat") != true) return;
            durum.Text = hedef.Count + " bilgisayarda başlatılıyor…";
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
            return z == DateTime.MinValue ? "" : "Son tarama " + z.ToString("HH:mm") + " · açık bilgisayarlar 6 saatte bir taranır, ciddi sorun Etkinlik'e düşer";
        }

        void Ciz()
        {
            foreach (var p in pcler) Guncelle(p);
        }

        void Guncelle(Pc p)
        {
            liste.Invalidate();
            if (secili.Contains(p.Ad)) DenetciGuncelle();
            int sorun = pcler.Count(x => x.Acik && SaglikTarama.Son.TryGetValue(x.Ad, out var d) && d.Seviye >= 1);
            var z = SaglikTarama.Son.Values.Where(d => d.Zaman > DateTime.MinValue).Select(d => d.Zaman).DefaultIfEmpty(DateTime.MinValue).Max();
            AltBaslik = (sorun > 0 ? sorun + " sorun" : "Sorun yok") + (z > DateTime.MinValue ? " · son tarama " + z.ToString("HH:mm") : "");
        }

        void DenetciGuncelle()
        {
            var l = pcler.Where(p => secili.Contains(p.Ad)).ToList();
            if (l.Count == 1) { var p = l[0]; var (renk, _, durumYazi, _) = Satir(p); SaglikTarama.Son.TryGetValue(p.Ad, out var d); denetci.Goster(p, d, renk, durumYazi, taraniyor.Contains(p.Ad)); }
            else denetci.Coklu(l);
        }

        /// <summary>Satırın renk, durum ve son işlem yazıları (liste ve ayrıntı aynı hesabı kullanır).</summary>
        internal (Color renk, string seviye, string durum, string son) Satir(Pc p)
        {
            SaglikTarama.Son.TryGetValue(p.Ad, out var d);
            var tr = new CultureInfo("tr-TR");
            bool tar = taraniyor.Contains(p.Ad);
            int sv = d == null || d.Zaman == DateTime.MinValue ? -2 : d.Seviye;
            Color renk; string seviye;
            if (!p.Acik) { renk = Renk.Yazi3; seviye = "Kapalı"; }
            else if (tar) { renk = Renk.Mavi; seviye = "Taranıyor"; }
            else if (d != null && d.Hata != "" && sv < 1) { renk = Renk.Yazi3; seviye = "Okunamadı"; }
            else if (sv == 2) { renk = Renk.Hata; seviye = "Sorun var"; }
            else if (sv == 1) { renk = Renk.Turuncu; seviye = "Dikkat"; }
            else if (d != null && d.Zaman > DateTime.MinValue) { renk = Renk.Yesil; seviye = "İyi"; }
            else { renk = Renk.Yazi3; seviye = "Taranmadı"; }
            string yazi;
            // Kapalı bilgisayarın işlemi "sürüyor" görünmez (bilgisayar açılınca yarıda kaldı olarak işaretlenir)
            var sur = p.Acik ? d?.Islemler.FirstOrDefault(i => i.Suruyor) : null;
            if (sur != null) yazi = IslemKaydi.Adi(sur.Islem, sur.Ad) + " sürüyor" + (sur.Ilerleme >= 0 ? " · %" + sur.Ilerleme : "") + (sur.Asama != "" ? " · " + sur.Asama : "");
            else if (!p.Acik) yazi = "Kapalı" + (d != null && d.Zaman > DateTime.MinValue && sv >= 1 ? " · son durum: " + (d.EnOnemli?.Baslik ?? d.KayitliOzet) : "");
            else if (tar) yazi = "Bilgiler alınıyor…";
            else if (d == null || d.Zaman == DateTime.MinValue) yazi = "Henüz taranmadı";
            else if (d.Hata != "") yazi = d.Hata;
            else
            {
                var en = d.EnOnemli; int adet = d.Bulgular.Count(b => b.Olasilik >= 1);
                yazi = en == null ? (sv >= 1 ? "Önceki sorun bu taramada görünmüyor" : "Belirgin bir sorun görünmüyor") : en.Baslik + (adet > 1 ? " · ve " + (adet - 1) + " konu daha" : "");
            }
            string son = "—";
            if (sur != null) son = IslemKaydi.Adi(sur.Islem, sur.Ad);
            else
            {
                var bit = d?.Islemler.FirstOrDefault(i => !i.Suruyor);
                if (bit != null)
                    son = (bit.Bit.Date == DateTime.Today ? "Bugün " + bit.Bit.ToString("HH:mm") : bit.Bit.Date == DateTime.Today.AddDays(-1) ? "Dün " + bit.Bit.ToString("HH:mm") : bit.Bit.ToString("dd.MM", tr))
                          + (bit.Durum == "t" ? "" : bit.Durum == "y" ? " · yarıda" : " · sorunlu");
            }
            return (renk, seviye, yazi, son);
        }

        /// <summary>Bilgisayar satırları (40 px): ikon, durum noktası, ad · durum · son işlem. Seçili satır vurgu rengiyle dolar.</summary>
        class SaglikListesi : ListBox
        {
            readonly SaglikForm f; int uzerinde = -1;
            public SaglikListesi(SaglikForm f)
            {
                this.f = f;
                DrawMode = DrawMode.OwnerDrawFixed; ItemHeight = Tema.S(Olcu.ListeSatiri + 2); BorderStyle = BorderStyle.None;
                BackColor = Renk.Zemin; IntegralHeight = false; SelectionMode = SelectionMode.MultiExtended;
                SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            }
            protected override void OnMouseMove(MouseEventArgs e) { int i = IndexFromPoint(e.Location); if (i != uzerinde) { uzerinde = i; Invalidate(); } base.OnMouseMove(e); }
            protected override void OnMouseLeave(EventArgs e) { uzerinde = -1; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnDrawItem(DrawItemEventArgs e)
            {
                if (e.Index < 0 || e.Index >= Items.Count) return;
                var p = (Pc)Items[e.Index]; var g = e.Graphics; Tema.Kaliteli(g);
                var b = e.Bounds;
                using (var z = new SolidBrush(Renk.Zemin)) g.FillRectangle(z, b);
                b.Width = Math.Min(b.Width, Parent?.Width ?? b.Width); // başlıkla aynı sütunlar
                bool sec = (e.State & DrawItemState.Selected) != 0;
                var sat = new RectangleF(b.X, b.Y + Tema.S(1), b.Width, b.Height - Tema.S(2));
                if (sec) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Renk.Mavi);
                else if (e.Index == uzerinde) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Renk.Hover);
                else if (e.Index % 2 == 1) Tema.Doldur(g, sat, Tema.S(Olcu.Yaricap), Color.FromArgb(0xF7, 0xF7, 0xF8));
                var (renk, _, durumYazi, son) = f.Satir(p);
                var s = TabloBasligi.Sutunlar(b.Width, Tema.S(64), new[] { 0.38f, 0.42f, 0.20f });
                var ana = sec ? Color.White : p.Acik ? Renk.Yazi : Renk.Yazi2;
                var ikinci = sec ? Color.FromArgb(230, 255, 255, 255) : Renk.Yazi2;
                Tema.Ikon(g, Ik.Ekran, new RectangleF(b.X + Tema.S(12), b.Y, Tema.S(18), b.Height), 16, sec ? Color.White : Renk.Yazi2);
                Tema.Nokta(g, b.X + Tema.S(46), b.Y + b.Height / 2f, renk, 8, sec && renk != Renk.Yazi3 ? (Color?)Color.White : null);
                Tema.YaziCiz(g, p.Baslik, Tema.Yazi(Tema.Pt.Govde), ana, new RectangleF(s[0].X, b.Y, s[0].Width, b.Height));
                Tema.YaziCiz(g, durumYazi, Tema.Yazi(Tema.Pt.Ikincil + 0.4f), ikinci, new RectangleF(s[1].X, b.Y, s[1].Width, b.Height));
                Tema.YaziCiz(g, son, Tema.Yazi(Tema.Pt.Ikincil + 0.4f), ikinci, new RectangleF(s[2].X, b.Y, s[2].Width, b.Height));
            }
        }
    }

    /// <summary>Sağlık ayrıntı paneli: ad + durum noktası, bulgu kutusu, çözüm / Teşhis düğmeleri, ölçümler, diğer onarımlar.</summary>
    class SaglikDenetci : Control
    {
        Pc pc; SaglikDurumu d; Color renk; string durumYazi = ""; bool taraniyor; List<Pc> coklu;
        readonly Buton birincil, ikincil;
        readonly KutuListesi onarimlar = new KutuListesi();
        public event Action<Pc> Teshis;
        public event Action<string, string> Islem; // (işlem, ad) seçilenlere
        string birincilIslem = "", birincilAd = "";
        float onarimY;

        public SaglikDenetci()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin;
            birincil = new Buton("", "", ButonTuru.Birincil); ikincil = new Buton("", "", ButonTuru.Ikincil);
            birincil.Click += (s, e) => { if (birincilIslem != "") Islem?.Invoke(birincilIslem, birincilAd); else if (pc != null) Teshis?.Invoke(pc); };
            ikincil.Click += (s, e) => { if (birincilIslem != "" && pc != null) Teshis?.Invoke(pc); else Islem?.Invoke("checkup", ""); };
            foreach (var (islem, metin, ikon, ipucu) in new[] { ("defender", "Virüs taraması", Ik.Kalkan, ""), ("temp", "Geçici dosyaları temizle", Ik.Sil, ""), ("saat", "Saati eşitle", Ik.Saat, ""), ("sicaklik", "Sıcaklık ölçümü", Ik.Aktivite, "sürücü kurar"), ("checkup", "Check-up", Ik.Kalp, "uzun sürer") })
            { var isl = islem; onarimlar.Ekle(metin, ikon, () => Islem?.Invoke(isl, ""), ipucu); }
            Controls.Add(birincil); Controls.Add(ikincil); Controls.Add(onarimlar);
            Goster(null, null, Renk.Yazi3, "", false);
        }

        public void Goster(Pc p, SaglikDurumu d, Color renk, string durumYazi, bool taraniyor)
        {
            pc = p; this.d = d; this.renk = renk; this.durumYazi = durumYazi; this.taraniyor = taraniyor; coklu = null;
            var en = d?.EnOnemli;
            if (p != null && p.Acik && en != null && en.Coz != "") { birincilIslem = en.Coz; birincilAd = en.CozAd; birincil.Text = en.CozMetin != "" && en.CozMetin != "Çöz" ? en.CozMetin : IslemKaydi.Adi(en.Coz, en.CozAd); birincil.Ikon = Ik.IngilizAnahtari; ikincil.Text = "Teşhis"; ikincil.Ikon = Ik.Kalp; }
            else { birincilIslem = ""; birincil.Text = "Teşhis"; birincil.Ikon = Ik.Kalp; ikincil.Text = "Check-up"; ikincil.Ikon = Ik.Kalp; }
            birincil.Enabled = ikincil.Enabled = p != null && p.Acik;
            for (int i = 0; i < 5; i++) onarimlar.Etkin(i, p != null && p.Acik);
            Duzen(null); Invalidate();
        }

        public void Coklu(List<Pc> l)
        {
            coklu = l; pc = null; d = null;
            for (int i = 0; i < 5; i++) onarimlar.Etkin(i, l.Any(p => p.Acik));
            Duzen(null); Invalidate();
        }

        protected override void OnResize(EventArgs e) { base.OnResize(e); Duzen(null); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            using (var p = new Pen(Renk.Cizgi)) g.DrawLine(p, 0, 0, 0, Height);
            if (pc == null && (coklu == null || coklu.Count == 0)) { Tema.BosCiz(g, ClientRectangle, Ik.Kalp, "Bilgisayar seçin", "Durumu, bulunan sorun ve onarımlar burada görünür."); return; }
            Duzen(g);
        }

        void Duzen(Graphics g)
        {
            bool ciz = g != null;
            float pay = Tema.S(20), x = pay, w = Width - pay * 2, y = Tema.S(4);
            if (pc == null && (coklu == null || coklu.Count == 0)) { birincil.Visible = ikincil.Visible = onarimlar.Visible = false; return; }
            var olc = g ?? CreateGraphics();
            try
            {
                if (coklu != null)
                {
                    birincil.Visible = ikincil.Visible = false;
                    if (ciz)
                    {
                        Tema.YaziCiz(g, coklu.Count + " bilgisayar seçili", Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(x, y, w, Tema.S(28)));
                        Tema.YaziCiz(g, string.Join(", ", coklu.Select(p => p.Baslik)), Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(x, y + Tema.S(32), w, Tema.S(36)), StringAlignment.Near, StringAlignment.Near, false);
                    }
                    y += Tema.S(80);
                    Onarimlar(g, x, w, ref y, "Seçilenlere uygula");
                    return;
                }
                // Başlık + durum noktası
                var fb = Tema.YaziKalin(Tema.Pt.Baslik);
                float bw = Math.Min(Tema.Olc(olc, pc.Baslik, fb) + Tema.S(2), w - Tema.S(20));
                if (ciz) { Tema.YaziCiz(g, pc.Baslik, fb, Renk.Yazi, new RectangleF(x, y, bw, Tema.S(28))); Tema.Nokta(g, x + bw + Tema.S(10), y + Tema.S(14), renk, 8); }
                y += Tema.S(38);

                // Bulgu kutusu
                var en = d?.EnOnemli;
                if (en != null || (d != null && d.Hata != "") || taraniyor)
                {
                    string bb = taraniyor ? "Taranıyor" : en != null ? en.Baslik : "Okunamadı";
                    string ba = taraniyor ? "Bilgiler alınıyor…" : en != null ? (en.Kanit + (en.Yeni ? " İlk kez görüldü; sonraki taramada doğrulanır." : "")).Trim() : d.Hata;
                    var ton = taraniyor ? Renk.Mavi : en == null ? Renk.Yazi3 : en.Olasilik >= 2 ? Renk.Hata : Renk.Turuncu;
                    var fa = Tema.Yazi(Tema.Pt.Ikincil + 0.4f);
                    float th = ba == "" ? 0 : (float)Math.Ceiling(olc.MeasureString(ba, fa, (int)(w - Tema.S(52))).Height);
                    float kh = Tema.S(12) + Tema.S(20) + (th > 0 ? th + Tema.S(4) : 0) + Tema.S(12);
                    if (ciz)
                    {
                        Tema.Doldur(g, new RectangleF(x, y, w, kh), Tema.S(Olcu.KartYaricap), Renk.Ton(ton, 0.10));
                        var koyu = Renk.Karistir(ton, Color.Black, 0.25);
                        Tema.Ikon(g, taraniyor ? Ik.Yenile : Ik.Uyari, new RectangleF(x + Tema.S(12), y + Tema.S(12), Tema.S(20), Tema.S(20)), 16, koyu);
                        Tema.YaziCiz(g, bb, Tema.YaziKalin(Tema.Pt.Govde), koyu, new RectangleF(x + Tema.S(40), y + Tema.S(12), w - Tema.S(52), Tema.S(20)));
                        if (th > 0) Tema.YaziCiz(g, ba, fa, koyu, new RectangleF(x + Tema.S(40), y + Tema.S(34), w - Tema.S(52), th + Tema.S(2)), StringAlignment.Near, StringAlignment.Near, false);
                    }
                    y += kh + Tema.S(14);
                }
                else if (d != null && d.Zaman > DateTime.MinValue && pc.Acik)
                {
                    if (ciz) Tema.YaziCiz(g, durumYazi, Tema.Yazi(Tema.Pt.Govde), durumYazi.Contains("sürüyor") ? Renk.MaviKoyu : Renk.YesilKoyu, new RectangleF(x, y, w, Tema.S(20)));
                    y += Tema.S(30);
                }

                // Düğmeler
                birincil.Visible = ikincil.Visible = true;
                y += IkiDugme(birincil, ikincil, x, y, w) + Tema.S(22);

                // Durum: ölçümler
                var o = d?.Olcum;
                var kv = new List<(string, string, Color?)>();
                if (!pc.Acik) kv.Add(("Durum", "Kapalı" + (pc.SonGorulme > DateTime.MinValue ? " · son görülme " + pc.SonGorulme.ToString("dd.MM HH:mm") : ""), Renk.Yazi2));
                if (o != null)
                {
                    kv.Add(("İşlemci", "%" + o.Cpu + (o.Sicaklik > 0 ? " · " + o.Sicaklik + " °C" : ""), null));
                    kv.Add(("Bellek", "%" + o.Ram + (o.RamMb > 0 ? " · " + (o.RamMb / 1024.0).ToString("0.0", new CultureInfo("tr-TR")) + " GB kullanılıyor" : ""), null));
                    kv.Add(("Disk", "%" + o.Disk + " meşgul", null));
                }
                if (d != null && d.Zaman > DateTime.MinValue) kv.Add(("Son tarama", d.Zaman.ToString(d.Zaman.Date == DateTime.Today ? "'Bugün' HH:mm" : "dd.MM HH:mm"), null));
                if (d != null) { int n = d.Bulgular.Count(b => b.Olasilik >= 1); if (d.Zaman > DateTime.MinValue) kv.Add(("Bulgular", n == 0 ? "Yok" : n + " konu", null)); }
                var sur = d?.Islemler.FirstOrDefault(i => i.Suruyor);
                if (sur != null && pc.Acik) kv.Add(("Sürüyor", IslemKaydi.Adi(sur.Islem, sur.Ad) + (sur.Ilerleme >= 0 ? " · %" + sur.Ilerleme : ""), Renk.MaviKoyu));
                if (kv.Count > 0)
                {
                    if (ciz) Tema.YaziCiz(g, "Durum", Tema.YaziKalin(Tema.Pt.Etiket), Renk.Yazi3, new RectangleF(x, y, w, Tema.S(16)));
                    y += Tema.S(22);
                    if (ciz) Tema.AnahtarDeger(g, new RectangleF(x, y, w, 0), kv, Tema.S(96));
                    y += kv.Count * Tema.S(24) + Tema.S(14);
                }
                Onarimlar(g, x, w, ref y, "Diğer onarımlar");
            }
            finally { if (g == null) olc.Dispose(); }
        }

        /// <summary>Yan yana iki düğme: birincil yazısı sığacak kadar geniş, ikincisi kalanı alır; sığmazsa alt alta. Yüksekliği döndürür.</summary>
        internal static int IkiDugme(Buton a, Buton b, float x, float y, float w)
        {
            a.BoyutAyarla(); b.BoyutAyarla();
            int yarim = (int)((w - Tema.S(10)) / 2), aw = Math.Max(yarim, a.Width + Tema.S(8)), bw = (int)w - aw - Tema.S(10);
            int h = Tema.S(Olcu.Buton);
            if (bw >= b.Width) { a.SetBounds((int)x, (int)y, aw, h); b.SetBounds((int)x + aw + Tema.S(10), (int)y, bw, h); return h; }
            a.SetBounds((int)x, (int)y, (int)w, h); b.SetBounds((int)x, (int)y + h + Tema.S(8), (int)w, h); return h * 2 + Tema.S(8);
        }

        void Onarimlar(Graphics g, float x, float w, ref float y, string baslik)
        {
            if (g != null) Tema.YaziCiz(g, baslik, Tema.YaziKalin(Tema.Pt.Etiket), Renk.Yazi3, new RectangleF(x, y, w, Tema.S(16)));
            y += Tema.S(22);
            onarimlar.Visible = true;
            if (g == null) onarimlar.SetBounds((int)x, (int)y, (int)w, onarimlar.Height);
            onarimY = y;
        }
    }

    /// <summary>Basit tablo başlığı (B05/B06): soluk 12 px sütun adları, altında ince çizgi. Sütunlar oranla bölünür.</summary>
    class TabloBasligi : Control
    {
        readonly (string ad, float oran)[] sutun;
        public int Sol;
        public TabloBasligi(params (string ad, float oran)[] sutun)
        {
            this.sutun = sutun;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
            BackColor = Renk.Zemin; Height = Tema.S(30);
        }
        public static RectangleF[] Sutunlar(int genislik, int sol, float[] oran)
        {
            float x = sol, w = genislik - sol - Tema.S(12);
            var r = new RectangleF[oran.Length];
            for (int i = 0; i < oran.Length; i++) { r[i] = new RectangleF(x, 0, w * oran[i] - Tema.S(10), 0); x += w * oran[i]; }
            return r;
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics; Tema.Kaliteli(g);
            var s = Sutunlar(Width, Sol, sutun.Select(x => x.oran).ToArray());
            for (int i = 0; i < s.Length; i++) Tema.YaziCiz(g, sutun[i].ad, Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi3, new RectangleF(s[i].X, 0, s[i].Width, Height));
            Tema.Ayrac(g, 0, Width, Height - 1);
        }
    }
}
