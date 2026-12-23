// Bakım pencereleri: bilgisayar bilgileri (envanter), program kurma ve kaldırma (winget), masaüstü düzeni.
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Yonetici
{
    // ================================================================== Bilgiler
    /// <summary>Donanım, Windows, lisans ve diskler; kurulu programlar; bildirilen sorunların geçmişi.</summary>
    class BilgiForm : ModernForm
    {
        readonly Pc pc;
        readonly SekmeSeridi sekme = new SekmeSeridi("Genel", "Programlar", "Sorun geçmişi");
        readonly Panel genel = new Panel { AutoScroll = true, BackColor = Renk.Zemin }; readonly Control genelKutu;
        readonly TabloKutusu program = new TabloKutusu("Kurulu programlar", ("Program", .68f), ("Sürüm", .32f)), sorun = new TabloKutusu("Sorun geçmişi", ("Ne zaman", .24f), ("Durum", .18f), ("Not", .58f));
        readonly Giris ara = new Giris { Ara = true, Ipucu = "Program ara" };
        readonly BosDurum bos = new BosDurum();
        readonly Label durum; readonly Buton aktar, kapat;
        Mesaj veri; List<TabloSatiri> programlar = new List<TabloSatiri>();

        public BilgiForm(Pc pc) : base("Bilgiler", 500, 520)
        {
            this.pc = pc; AltBaslik = pc.Baslik; SabitBoyut = true;
            genelKutu = InceKaydirma.Sar(genel);
            foreach (var t in new[] { program, sorun }) t.Liste.SelectionMode = SelectionMode.One;
            program.Liste.BosIkon = Ik.Ara; program.Liste.BosBaslik = "Program bulunamadı";
            sorun.Liste.BosIkon = Ik.TikDaire; sorun.Liste.BosBaslik = "Bildirilmiş sorun yok"; sorun.Liste.BosAlt = "Bu bilgisayardan sorun bildirilince burada da kalır.";
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.TextAlign = ContentAlignment.MiddleLeft; durum.AutoEllipsis = true;
            aktar = new Buton("Excel'e aktar…", Ik.Indir, ButonTuru.Ikincil) { Enabled = false }; aktar.Click += (s, e) => DisaAktar();
            kapat = new Buton("Kapat", "", ButonTuru.Ikincil) { Width = Tema.S(84) }; kapat.Click += (s, e) => Close();
            Icerik.Controls.AddRange(new Control[] { sekme, ara, genelKutu, program, sorun, bos, durum, aktar, kapat });
            Icerik.Layout += (s, e) => Diz();
            sekme.Degisti += Goster; ara.TextChanged += (s, e) => ProgramYaz();
            bos.Dugme.Click += (s, e) => Al();
            var sg = Izleme.SorunGecmisi(pc.Ad); sekme.Sayi(2, sg.Count > 0 ? sg.Count.ToString() : "");
            sorun.Doldur(sg.Take(100).Select(x =>
            {
                DateTime z; bool var_ = Izleme.Zaman(x.Zaman, out z);
                return new TabloSatiri(null, new Hucre(var_ ? SaglikForm.Zaman(z) : x.Zaman, null, false, var_ ? z : (IComparable)null), new Hucre(x.Olay == "" ? "" : char.ToUpper(x.Olay[0], new CultureInfo("tr-TR")) + x.Olay.Substring(1), x.Olay == "bildirildi" ? Renk.TuruncuKoyu : x.Olay == "çözüldü" ? Renk.YesilKoyu : (Color?)null), x.Not == "" ? "Not yazılmamış" : x.Not);
            }));
            Goster(); Shown += (s, e) => Al();
        }

        void Diz()
        {
            if (kapat == null) return;
            int g = Icerik.Width, h = Icerik.Height;
            kapat.Location = new Point(g - kapat.Width, h - kapat.Height); aktar.Location = new Point(kapat.Left - aktar.Width - Tema.S(8), kapat.Top); durum.SetBounds(0, kapat.Top, aktar.Left - Tema.S(12), kapat.Height);
            int ust = sekme.Bottom + Tema.S(10), alt = kapat.Top - Tema.S(12);
            ara.SetBounds(0, ust, g, ara.Height);
            genelKutu.SetBounds(0, ust, g, alt - ust); sorun.SetBounds(0, ust, g, alt - ust); bos.SetBounds(0, ust, g, alt - ust);
            program.SetBounds(0, ara.Bottom + Tema.S(6), g, alt - ara.Bottom - Tema.S(6));
        }

        void Goster()
        {
            int i = sekme.Secili; bool dolu = veri != null;
            bos.Visible = !dolu && i < 2; genelKutu.Visible = dolu && i == 0; ara.Visible = program.Visible = dolu && i == 1; sorun.Visible = i == 2;
        }

        void Al()
        {
            veri = null; aktar.Enabled = false; bos.Kur(Ik.Masaustu, "Bilgiler alınıyor…", "Donanım ve program listesi okunuyor. Yarım dakika sürebilir.", "", true); Goster();
            Task.Run(() =>
            {
                Mesaj c = null; string hata = "";
                try { c = Baglanti.Gonder(pc.Ip, new Mesaj("ENVANTER"), 30000); if (!c.Tamam) hata = c["aciklama"]; } catch (Exception ex) { hata = ex.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed) return;
                        if (hata != "" || c == null) { bos.Kur(Ik.Kopuk, "Bilgiler alınamadı", hata, "Yeniden dene", false); return; }
                        veri = c; aktar.Enabled = true; Doldur(); Goster();
                    }));
                }
                catch { }
            });
        }

        void Doldur()
        {
            var l = new List<(string ad, string deger)>();
            void Satir(string ad, string deger) { if (!string.IsNullOrWhiteSpace(deger)) l.Add((ad, deger)); }
            Satir("Windows", veri["windows"]); Satir("Windows lisansı", veri["lisans"]); Satir("Office", veri["office"]);
            Satir("Model", veri["model"]); Satir("Seri no", veri["seri"]); Satir("İşlemci", veri["islemci"]); Satir("Bellek", veri["ram"]);
            foreach (var d in veri["diskler"].Split('\n').Where(x => x.Length > 2)) Satir("Disk", string.Join(", ", d.Split('|').Where(x => x != "")).Replace(":,", ":"));
            Satir("C: sürücüsü", veri["c_bos"]); Satir("IP adresi", pc.Ip); Satir("MAC adresi", pc.Mac);

            foreach (Control c in genel.Controls.Cast<Control>().ToList()) c.Dispose();
            int g = Icerik.Width - Tema.S(14), x2 = Tema.S(140), y = 0; var yer = new List<(string ad, string deger, int y, int h)>();
            var cizim = new CizPaneli { BackColor = Renk.Zemin };
            using (var gr = CreateGraphics())
                foreach (var (ad, deger) in l) { int h = Math.Max(Tema.S(20), Tema.OlcYukseklik(gr, deger, Tema.Yazi(Tema.Pt.Govde), g - x2)) + Tema.S(14); yer.Add((ad, deger, y, h)); y += h; }
            cizim.SetBounds(0, 0, g, y + 1); cizim.AccessibleName = string.Join(". ", l.Select(x => x.ad + ": " + x.deger)); cizim.AccessibleRole = AccessibleRole.StaticText;
            cizim.Ciz = gr =>
            {
                Tema.Ayrac(gr, 0, g, 0);
                foreach (var r in yer)
                {
                    Tema.YaziCiz(gr, r.ad, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, new RectangleF(0, r.y + Tema.S(6), x2 - Tema.S(8), r.h - Tema.S(10)));
                    Tema.YaziCiz(gr, r.deger, Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(x2, r.y + Tema.S(6), g - x2, r.h - Tema.S(10)), StringAlignment.Near, StringAlignment.Center, false);
                    Tema.Ayrac(gr, 0, g, r.y + r.h);
                }
            };
            // Seri no ve adresler sık kopyalanır: satıra sağ tık
            cizim.MouseUp += (s, e) => { if (e.Button != MouseButtons.Right) return; var r = yer.FirstOrDefault(v => e.Y >= v.y && e.Y < v.y + v.h); if (r.deger != null) new AcilirMenu().Ekle("Kopyala", Ik.Kopyala, () => { try { Clipboard.SetText(r.deger); durum.Text = r.ad + " kopyalandı."; } catch { } }).ImlecteGoster(cizim); };
            genel.Controls.Add(cizim);

            programlar = veri["programlar"].Split('\n').Where(x => x.Length > 1).Select(p => { var a = p.Split('|'); return new TabloSatiri(a[0], a[0], new Hucre(a.Length > 1 ? a[1] : "")); }).ToList();
            sekme.Sayi(1, programlar.Count.ToString()); ProgramYaz();
        }
        void ProgramYaz() { var q = ara.Text.Trim(); program.Doldur(programlar.Where(p => q == "" || CultureInfo.GetCultureInfo("tr-TR").CompareInfo.IndexOf(p.Hucreler[0].Metin, q, CompareOptions.IgnoreCase) >= 0)); }

        void DisaAktar()
        {
            if (veri == null) return;
            using (var d = new SaveFileDialog { Filter = "Excel (CSV)|*.csv", FileName = pc.Baslik + " bilgileri.csv" })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                string Q(string x)
                {
                    var s = x ?? "";
                    if (s.Length > 0 && (s[0] == '=' || s[0] == '+' || s[0] == '-' || s[0] == '@' || s[0] == '\t' || s[0] == '\r')) s = "'" + s;
                    return "\"" + s.Replace("\"", "\"\"") + "\"";
                }
                var sb = new StringBuilder("sep=;\r\n");
                foreach (var k in new[] { ("Bilgisayar", pc.Baslik), ("Windows", veri["windows"]), ("Windows lisansı", veri["lisans"]), ("Office", veri["office"]), ("Model", veri["model"]), ("Seri no", veri["seri"]),
                    ("İşlemci", veri["islemci"]), ("Bellek", veri["ram"]), ("Diskler", veri["diskler"].Replace("\n", " / ")), ("C:", veri["c_bos"]), ("IP", pc.Ip), ("MAC", pc.Mac) })
                    sb.Append(Q(k.Item1) + ";" + Q(k.Item2) + "\r\n");
                sb.Append("\r\n" + Q("Program") + ";" + Q("Sürüm") + "\r\n");
                foreach (var p in veri["programlar"].Split('\n').Where(x => x.Length > 1)) { var a = p.Split('|'); sb.Append(Q(a[0]) + ";" + Q(a.Length > 1 ? a[1] : "") + "\r\n"); }
                try { File.WriteAllText(d.FileName, sb.ToString(), new UTF8Encoding(true)); durum.ForeColor = Renk.YesilKoyu; durum.Text = "Kaydedildi: " + Path.GetFileName(d.FileName); }
                catch (Exception e) { durum.ForeColor = Renk.HataKoyu; durum.Text = "Kaydedilemedi: " + e.Message; }
            }
        }
        internal void OnizlemeSekme(int i) => sekme.Secili = i;
    }

    // ================================================================== Program ekle ya da kaldır
    /// <summary>Hazır listeden program kurma ve güncelleme (Windows'un winget paket sistemiyle), kurulu programları kaldırma. Kurulu olanlar önceden gösterilir.</summary>
    class ProgramForm : ModernForm
    {
        public static readonly (string Id, string Ad, string Desen, string Aciklama)[] Katalog =
        {
            ("Google.Chrome", "Google Chrome", "Google Chrome", "İnternet tarayıcısı"),
            ("Microsoft.Office", "Microsoft 365 (Office)", "Microsoft 365", "Word, Excel, PowerPoint"),
            ("Adobe.Acrobat.Reader.64-bit", "Adobe Acrobat Reader", "Adobe Acrobat", "PDF okuyucu"),
            ("Zoom.Zoom", "Zoom", "Zoom", "Görüntülü görüşme"),
            ("7zip.7zip", "7-Zip", "7-Zip", "Sıkıştırılmış dosyalar (zip, rar)"),
            ("VideoLAN.VLC", "VLC", "VLC media player", "Video ve müzik oynatıcı"),
        };

        public (string id, string ad, bool guncelle, List<Pc> hedefler, bool dosyadan)? Sonuc;
        public bool Kaldir;
        public List<(string id, string ad, List<Pc> hedefler)> Isler = new List<(string, string, List<Pc>)>();
        readonly List<Pc> hedefler;
        ConcurrentDictionary<Pc, HashSet<string>> tum = new ConcurrentDictionary<Pc, HashSet<string>>();
        ConcurrentDictionary<Pc, Dictionary<string, (string ad, string surum)>> kurulu = new ConcurrentDictionary<Pc, Dictionary<string, (string, string)>>();
        ConcurrentDictionary<Pc, string> hata = new ConcurrentDictionary<Pc, string>();
        Dictionary<string, string> surumler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        readonly SekmeSeridi sekme = new SekmeSeridi("Yeni kur", "Kurulu olanlar");
        readonly TabloKutusu yeni = new TabloKutusu("Kurulabilecek programlar", ("Program", .34f), ("Ne işe yarar", .36f), ("Durum", .30f)), eski = new TabloKutusu("Kurulu programlar", ("Program", .52f), ("Sürüm", .20f), ("Nerede", .28f));
        readonly Giris ara = new Giris { Ara = true, Ipucu = "Kurulu program ara" };
        readonly Panel ozet = new Panel { AutoScroll = true, BackColor = Renk.Zemin }; readonly Label ozetYazi; readonly Control ozetKutu;
        readonly Buton kur, guncelle, kaldir, dosyadan, yenile;
        List<TabloSatiri> kurulular = new List<TabloSatiri>(); bool yuklendi;

        public ProgramForm(List<Pc> hedefler) : base("Program ekle ya da kaldır", 560, 460)
        {
            this.hedefler = hedefler; SabitBoyut = true; AltBaslik = hedefler.Count == 1 ? hedefler[0].Baslik : hedefler.Count + " bilgisayar";
            yenile = new Buton("Yeniden tara", Ik.Yenile, ButonTuru.Sade) { Enabled = false }; yenile.Click += (s, e) => Tara();
            foreach (var t in new[] { yeni, eski }) { t.Liste.Kutulu = true; t.Liste.SelectionMode = SelectionMode.One; t.IsaretDegisti += Guncelle; }
            ara.TextChanged += (s, e) => EskiYaz();
            ozetYazi = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); ozet.Controls.Add(ozetYazi); ozetKutu = InceKaydirma.Sar(ozet);
            dosyadan = new Buton("Dosyadan kur…", Ik.Belge, ButonTuru.Ikincil); dosyadan.Click += (s, e) => { Sonuc = (null, null, false, null, true); Close(); };
            kur = new Buton("Kur", Ik.Indir, ButonTuru.Birincil) { Enabled = false }; kur.Click += (s, e) => Bitir(false);
            guncelle = new Buton("Güncelle", Ik.Yenile, ButonTuru.Ikincil) { Enabled = false }; guncelle.Click += (s, e) => Bitir(true);
            kaldir = new Buton("Kaldır", Ik.Sil, ButonTuru.Tehlike) { Enabled = false, Visible = false }; kaldir.Click += (s, e) => KaldirSor();
            Icerik.Controls.AddRange(new Control[] { sekme, yenile, ara, yeni, eski, ozetKutu, dosyadan, guncelle, kur, kaldir });
            Icerik.Layout += (s, e) => Diz();
            sekme.Degisti += Goster;
            yeni.Doldur(Katalog.Select(k => new TabloSatiri(k.Id, k.Ad, k.Aciklama, "Bakılıyor…")));
            Goster(); Shown += (s, e) => Tara();
        }

        bool KaldirModu => sekme.Secili == 1;

        void Diz()
        {
            if (kaldir == null) return;
            int g = Icerik.Width, h = Icerik.Height, ust = sekme.Bottom + Tema.S(8), ozH = Tema.S(66), alt = h - kur.Height - Tema.S(12) - ozH;
            yenile.Location = new Point(g - yenile.Width, 0);
            ara.SetBounds(0, ust, g, ara.Height); yeni.SetBounds(0, ust, g, alt - ust - Tema.S(8)); eski.SetBounds(0, ara.Bottom + Tema.S(6), g, alt - ara.Bottom - Tema.S(14));
            ozetKutu.SetBounds(0, alt, g, ozH);
            int oh; using (var gr = ozetYazi.CreateGraphics()) oh = Tema.OlcYukseklik(gr, ozetYazi.Text == "" ? " " : ozetYazi.Text, ozetYazi.Font, g - Tema.S(20)) + Tema.S(4);
            ozetYazi.SetBounds(0, 0, g - Tema.S(16), oh); ozet.AutoScrollMinSize = new Size(0, oh);
            dosyadan.Location = new Point(0, h - dosyadan.Height);
            kur.Location = new Point(g - kur.Width, h - kur.Height); guncelle.Location = new Point(kur.Left - guncelle.Width - Tema.S(8), kur.Top); kaldir.Location = new Point(g - kaldir.Width, h - kaldir.Height);
        }

        void Goster()
        {
            bool k = KaldirModu; ara.Visible = eski.Visible = kaldir.Visible = k; yeni.Visible = kur.Visible = guncelle.Visible = dosyadan.Visible = !k; Guncelle();
        }

        void Tara()
        {
            yuklendi = false; yenile.Enabled = false; tum = new ConcurrentDictionary<Pc, HashSet<string>>(); kurulu = new ConcurrentDictionary<Pc, Dictionary<string, (string, string)>>(); hata = new ConcurrentDictionary<Pc, string>(); surumler = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var s in yeni.Satirlar) s.Hucreler[2] = "Bakılıyor…"; yeni.Liste.Invalidate(); kurulular.Clear(); EskiYaz(); Guncelle();
            var adlar = string.Join("\n", Katalog.Select(k => k.Id + "=" + k.Desen));
            Task.Run(() =>
            {
                Parallel.ForEach(hedefler, p =>
                {
                    try
                    {
                        var m = new Mesaj("PROGRAM_DURUM"); m["adlar"] = adlar;
                        var c = Baglanti.Gonder(p.Ip, m, 15000);
                        if (!c.Tamam) { hata[p] = c["aciklama"]; return; }
                        if (c["winget"] == "0") hata[p] = "Windows paket yöneticisi (winget) yok";
                        var d = new Dictionary<string, (string, string)>();
                        foreach (var s in c["kurulu"].Split('\n').Where(x => x.Contains('|'))) { var a = s.Split('|'); d[a[0]] = (a[1], a.Length > 2 ? a[2] : ""); }
                        kurulu[p] = d;
                        var t = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                        foreach (var s in c["tum"].Split('\n').Where(x => x.Contains('|'))) { var a = s.Split('|'); t.Add(a[0]); lock (surumler) surumler[a[0]] = a[1]; }
                        tum[p] = t;
                    }
                    catch (Exception ex) { hata[p] = ex.Message.StartsWith("Bilgisayara") ? "kapalı" : ex.Message; }
                });
                try { BeginInvoke((Action)(() => { if (!IsDisposed) Tarandi(); })); } catch { }
            });
        }

        void Tarandi()
        {
            yuklendi = true; yenile.Enabled = true; int top = kurulu.Count;
            foreach (var s in yeni.Satirlar)
            {
                var id = (string)s.Etiket; var olan = kurulu.Values.Where(v => v.ContainsKey(id)).ToList(); int n = olan.Count;
                // Ulaşılamayan bilgisayar "kurulu değil" sayılmaz
                s.Hucreler[2] = top == 0 ? new Hucre("Bilinmiyor", Renk.TuruncuKoyu) : n == 0 ? new Hucre("Kurulu değil") : n < top ? new Hucre(n + "/" + top + " bilgisayarda kurulu") : new Hucre(top == 1 ? "Kurulu, " + (olan[0][id].surum == "" ? olan[0][id].ad : olan[0][id].surum) : "Hepsinde kurulu", Renk.YesilKoyu);
            }
            yeni.Liste.Invalidate();
            kurulular = tum.Values.SelectMany(x => x).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.Create(new CultureInfo("tr-TR"), true)).Select(ad =>
            {
                string sr; surumler.TryGetValue(ad, out sr); var olan = tum.Where(kv => kv.Value.Contains(ad)).Select(kv => kv.Key.Baslik).ToList();
                return new TabloSatiri(ad, ad, sr ?? "", new Hucre(olan.Count == 1 ? olan[0] : olan.Count == tum.Count ? "Hepsinde" : olan.Count + "/" + tum.Count + " bilgisayarda", null, false, olan.Count));
            }).ToList();
            EskiYaz(); Guncelle();
        }

        void EskiYaz()
        {
            var q = ara.Text.Trim(); var l = eski.Liste;
            l.BosIkon = yuklendi && tum.Count > 0 ? Ik.Ara : Ik.Masaustu;
            l.BosBaslik = !yuklendi ? "Kurulu programlara bakılıyor…" : tum.Count == 0 ? "Bilgisayarlara ulaşılamadı" : "Program bulunamadı"; l.BosAlt = "";
            // İşaretli olan, aramaya uymasa da görünür kalır: gizli bir seçim kaldırılmasın
            eski.Doldur(kurulular.Where(s => q == "" || s.Isaretli || CultureInfo.GetCultureInfo("tr-TR").CompareInfo.IndexOf((string)s.Etiket, q, CompareOptions.IgnoreCase) >= 0));
        }

        List<Pc> Hedef(string id, bool olan) => kurulu.Where(kv => kv.Value.ContainsKey(id) == olan && !hata.ContainsKey(kv.Key)).Select(kv => kv.Key).ToList();
        string Adlar(List<Pc> l) => string.Join(", ", l.OrderBy(p => hedefler.IndexOf(p)).Take(6).Select(p => p.Baslik)) + (l.Count > 6 ? " ve " + (l.Count - 6) + " bilgisayar daha" : "");

        void Guncelle()
        {
            string metin; var sorunlu = hata.OrderBy(kv => hedefler.IndexOf(kv.Key)).Select(kv => kv.Key.Baslik + " (" + kv.Value + ")").ToList(); string atla = sorunlu.Count > 0 ? "\r\nAtlanacak: " + string.Join(", ", sorunlu) : "";
            if (!yuklendi) { metin = "Bilgisayarlardaki programlara bakılıyor…"; kur.Enabled = guncelle.Enabled = kaldir.Enabled = false; }
            else if (KaldirModu)
            {
                var l = kurulular.Where(x => x.Isaretli).Select(x => (string)x.Etiket).ToList();
                metin = l.Count == 0 ? "Kaldırmak istediğiniz programları işaretleyin." + atla : string.Join("\r\n", l.Select(ad => ad + ": " + Adlar(tum.Where(kv => kv.Value.Contains(ad)).Select(kv => kv.Key).ToList())));
                kaldir.Text = l.Count > 1 ? l.Count + " programı kaldır…" : "Kaldır…"; kaldir.BoyutAyarla(); kaldir.Enabled = l.Count > 0;
            }
            else
            {
                var l = yeni.Isaretliler.Select(x => Katalog.First(k => k.Id == (string)x.Etiket)).ToList(); int kn = 0, gn = 0; var sb = new List<string>();
                foreach (var k in l)
                {
                    var yok = Hedef(k.Id, false); var var_ = Hedef(k.Id, true); if (yok.Count > 0) kn++; if (var_.Count > 0) gn++;
                    sb.Add(k.Ad + ": " + string.Join(", ", new[] { yok.Count > 0 ? "kurulacak " + Adlar(yok) : "", var_.Count > 0 ? "kurulu " + Adlar(var_) : "" }.Where(x => x != "")).Replace(", kurulu ", "; kurulu "));
                }
                metin = (kurulu.Count == 0 ? "Hiçbir bilgisayara ulaşılamadı." : l.Count == 0 ? "Kurmak ya da güncellemek istediğiniz programları işaretleyin." : string.Join("\r\n", sb)) + atla;
                kur.Text = kn > 1 ? kn + " programı kur" : "Kur"; kur.BoyutAyarla(); kur.Enabled = kn > 0; guncelle.Text = gn > 1 ? gn + " programı güncelle" : "Güncelle"; guncelle.BoyutAyarla(); guncelle.Enabled = gn > 0;
            }
            ozetYazi.Text = metin; ozet.AutoScrollPosition = Point.Empty; Diz();
        }

        void KaldirSor()
        {
            var l = kurulular.Where(x => x.Isaretli).Select(x => (string)x.Etiket).Select(ad => ((string)null, ad, tum.Where(kv => kv.Value.Contains(ad)).Select(kv => kv.Key).ToList())).Where(x => x.Item3.Count > 0).ToList();
            if (!KaldirModu || l.Count == 0) return;
            var pc = l.SelectMany(x => x.Item3).Distinct().ToList();
            if (MesajKutusu.Sor(this, l.Count == 1 ? l[0].ad + " kaldırılsın mı?" : l.Count + " program kaldırılsın mı?", (l.Count > 1 ? string.Join(", ", l.Take(6).Select(x => x.ad)) + (l.Count > 6 ? " ve " + (l.Count - 6) + " program daha" : "") + ". " : "") + "Bilgisayar: " + Adlar(pc) + ". Kaldırılan program geri gelmez, yeniden kurmak gerekir.", "Kaldır", true) != true) return;
            Isler = l; Kaldir = true; Sonuc = (null, null, false, null, false);
            Close();
        }

        void Bitir(bool guncelle_)
        {
            Isler = yeni.Isaretliler.Select(x => Katalog.First(k => k.Id == (string)x.Etiket)).Select(k => (k.Id, k.Ad, Hedef(k.Id, guncelle_))).Where(x => x.Item3.Count > 0).ToList();
            if (Isler.Count == 0) return;
            Sonuc = (null, null, guncelle_, null, false);
            Close();
        }

        internal void OnizlemeSec(int sekmeNo, params string[] adlar)
        {
            sekme.Secili = sekmeNo; var t = sekmeNo == 1 ? eski : yeni;
            foreach (var s in t.Satirlar) s.Isaretli = adlar.Contains(s.Hucreler[0].Metin);
            t.IsaretBildir(); t.Liste.Invalidate();
        }
    }

    // ================================================================== Masaüstü düzeni
    /// <summary>
    /// Masaüstü düzeni: seçilen bilgisayarların masaüstleri taranır, ne kalacağı / toplanacağı / kaldırılacağı önizlenir;
    /// onaylanınca işaretli olanlar taşınır. Tarama sonuçları %LocalAppData%\Sem\masaustu\ içine de yazılır.
    /// </summary>
    class MasaustuForm : ModernForm
    {
        public const int Gun = 2;

        class Bolum { public Pc Pc; public List<TabloSatiri> Ogeler = new List<TabloSatiri>(); public string Hata = "", Sonuc = "", Ayrinti = ""; public bool Suruyor, Eksik; }
        class Oge { public string Kod, Satir; }

        readonly List<Bolum> bolumler;
        readonly TabloKutusu liste = new TabloKutusu("Bilgisayarlar", ("Bilgisayar", .52f), ("Durum", .48f)), tablo = new TabloKutusu("Masaüstündeki dosyalar", ("Dosya", .42f), ("Ne olacak", .42f), ("Boyut", .16f));
        readonly Label durum, sonuc; readonly Buton uygula, tara, hepsi; readonly ToolTip sonucIpucu = new ToolTip { ShowAlways = true, AutoPopDelay = 30000 };
        bool calisiyor;

        public MasaustuForm(List<Pc> pcler) : base("Masaüstü düzeni", 820, 500)
        {
            SabitBoyut = true; bolumler = pcler.Select(p => new Bolum { Pc = p }).ToList();
            var acik = Yazi.Etiket("Öğretmen klasörleri, kısayollar ve son " + Gun + " günde açılan dosyalar kalır. Eski dosyalar masaüstündeki Materyaller klasöründe türüne göre toplanır. Gereksizler C:\\Sem Silinenler klasörüne taşınır ve 30 gün sonra silinir.", Tema.Pt.Govde, false, Renk.Yazi2, false);
            liste.Liste.SelectionMode = SelectionMode.One; liste.Liste.SelectedIndexChanged += (s, e) => Goster();
            tablo.Liste.Kutulu = true; tablo.Liste.SelectionMode = SelectionMode.One; tablo.IsaretDegisti += Say;
            sonuc = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); sonuc.TextAlign = ContentAlignment.MiddleLeft; sonuc.AutoEllipsis = true;
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.TextAlign = ContentAlignment.MiddleLeft; durum.AutoEllipsis = true;
            hepsi = new Buton("Hiçbirini seçme", "", ButonTuru.Sade) { Height = Tema.S(Olcu.ButonKucuk), Visible = false }; hepsi.Click += (s, e) => { var l = Isaretlenebilir(Secili); bool ac = !l.Any(x => x.Isaretli); foreach (var x in l) x.Isaretli = ac; tablo.Liste.Invalidate(); Say(); };
            tara = new Buton("Yeniden tara", Ik.Yenile, ButonTuru.Ikincil); tara.Click += (s, e) => Tara();
            uygula = new Buton("Uygula…", Ik.Tik, ButonTuru.Birincil) { Enabled = false }; uygula.Click += (s, e) => Uygula();
            Icerik.Controls.AddRange(new Control[] { acik, liste, sonuc, hepsi, tablo, durum, tara, uygula });
            Icerik.Layout += (s, e) =>
            {
                int g = Icerik.Width, h = Icerik.Height, x2 = Tema.S(320), ust = Tema.S(48), alt;
                acik.SetBounds(0, 0, g, Tema.S(38)); uygula.Location = new Point(g - uygula.Width, h - uygula.Height); tara.Location = new Point(uygula.Left - tara.Width - Tema.S(8), uygula.Top);
                durum.SetBounds(0, uygula.Top, tara.Left - Tema.S(12), uygula.Height); alt = uygula.Top - Tema.S(12);
                liste.SetBounds(0, ust, x2 - Tema.S(12), alt - ust); hepsi.Location = new Point(g - hepsi.Width, alt - Tema.S(21) - hepsi.Height / 2); sonuc.SetBounds(x2 + Tema.S(12), alt - Tema.S(42), (Tema.KendiGorunur(hepsi) ? hepsi.Left : g) - x2 - Tema.S(20), Tema.S(42));
                tablo.SetBounds(x2, ust, g - x2, sonuc.Top - ust - Tema.S(4));
            };
            Shown += (s, e) => Tara();
        }

        Bolum Secili => liste.Secili?.Etiket as Bolum;
        static List<TabloSatiri> Isaretlenebilir(Bolum b) => b == null ? new List<TabloSatiri>() : b.Ogeler.Where(x => !x.IsaretYok).ToList();
        static int Sayi(Bolum b, string kod) => b.Ogeler.Count(x => ((Oge)x.Etiket).Kod == kod);

        void ListeYaz()
        {
            var sec = Secili;
            liste.Doldur(bolumler.Select(b =>
            {
                int is_ = Isaretlenebilir(b).Count;
                var (m, r, n) = b.Suruyor ? ("Taranıyor…", (Color?)null, Renk.Yazi3) : b.Hata != "" ? ("Yapılamadı", Renk.HataKoyu, Renk.Hata) : b.Eksik ? ("Eksik kaldı", Renk.TuruncuKoyu, Renk.Turuncu) : b.Sonuc != "" ? ("Düzenlendi", Renk.YesilKoyu, Renk.Yesil) : is_ > 0 ? (is_ + " dosya", (Color?)null, Renk.Mavi) : ("Düzenli", (Color?)null, Renk.Yesil);
                return new TabloSatiri(b, b.Pc.Baslik, new Hucre(m, r)) { Nokta = n };
            }));
            if (liste.Liste.SelectedIndex < 0 && liste.Liste.Items.Count > 0) liste.Liste.SelectedIndex = 0;
            Goster();
        }

        void Goster()
        {
            var b = Secili; if (b == null) return; var l = tablo.Liste;
            l.BosIkon = b.Hata != "" ? Ik.Kopuk : b.Suruyor ? Ik.Masaustu : Ik.TikDaire; l.BosBaslik = b.Suruyor ? "Masaüstü taranıyor…" : b.Hata != "" ? "Masaüstü okunamadı" : "Masaüstünde dosya yok"; l.BosAlt = b.Hata;
            sonuc.ForeColor = b.Hata != "" ? Renk.HataKoyu : b.Eksik ? Renk.TuruncuKoyu : b.Sonuc != "" ? Renk.YesilKoyu : Renk.Yazi2;
            sonuc.Text = b.Suruyor ? "" : b.Hata != "" ? (b.Ogeler.Count > 0 ? b.Hata : "") : b.Sonuc != "" ? b.Sonuc + (b.Ayrinti != "" ? ": " + b.Ayrinti : "") : Isaretlenebilir(b).Count == 0 ? (b.Ogeler.Count > 0 ? "Taşınacak dosya yok." : "") : Sayi(b, "T") + " toplanacak, " + Sayi(b, "S") + " kaldırılacak, " + Sayi(b, "K") + " kalacak";
            sonucIpucu.SetToolTip(sonuc, sonuc.Text); tablo.Doldur(b.Ogeler); Say();
        }

        void Say()
        {
            var b = Secili; var s = Isaretlenebilir(b); hepsi.Visible = s.Count > 0 && !calisiyor; hepsi.Text = s.Any(x => x.Isaretli) ? "Hiçbirini seçme" : "Hepsini seç"; hepsi.BoyutAyarla(); hepsi.Height = Tema.S(Olcu.ButonKucuk);
            int n = bolumler.Sum(x => Isaretlenebilir(x).Count(o => o.Isaretli));
            uygula.Text = n > 0 ? n + " dosyayı düzenle…" : "Uygula…"; uygula.BoyutAyarla(); uygula.Enabled = n > 0 && !calisiyor; tara.Enabled = !calisiyor; tablo.Enabled = !calisiyor; Icerik.PerformLayout();
        }

        void Tara()
        {
            if (calisiyor) return;
            calisiyor = true; durum.ForeColor = Renk.Yazi2; durum.Text = "Masaüstleri taranıyor…";
            foreach (var b in bolumler) { b.Ogeler.Clear(); b.Hata = b.Sonuc = b.Ayrinti = ""; b.Eksik = false; b.Suruyor = true; }
            ListeYaz();
            Task.Run(() =>
            {
                Parallel.ForEach(bolumler, b =>
                {
                    var l = new List<TabloSatiri>(); string hata = "";
                    try
                    {
                        var m = new Mesaj("MASAUSTU_TARA"); m["gun"] = Gun.ToString();
                        var c = Baglanti.Gonder(b.Pc.Ip, m, 60000);
                        if (!c.Tamam) hata = c["aciklama"] == "" ? "Bu bilgisayardaki Sem Ajan eski, önce güncellenmeli" : c["aciklama"];
                        else
                        {
                            foreach (var satir in c["plan"].Split('\n')) { var o = Satir(satir); if (o != null) l.Add(o); }
                            try
                            {
                                var k = Path.Combine(Depo.Klasor, "masaustu"); Directory.CreateDirectory(k);
                                File.WriteAllText(Path.Combine(k, b.Pc.Ad + ".txt"), DateTime.Now.ToString("dd.MM.yyyy HH:mm") + "\r\n" + c["plan"].Replace("\n", "\r\n"), new UTF8Encoding(true));
                            }
                            catch { }
                        }
                    }
                    catch (Exception e) { hata = e.Message; }
                    try { BeginInvoke((Action)(() => { if (IsDisposed) return; b.Ogeler = l.OrderBy(x => "STK".IndexOf(((Oge)x.Etiket).Kod)).ToList(); b.Hata = hata; b.Suruyor = false; ListeYaz(); })); } catch { }
                });
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed) return; calisiyor = false; int h = bolumler.Count(b => b.Hata != "");
                        durum.Text = (bolumler.Any(b => Isaretlenebilir(b).Count > 0) ? "Kalacak dosyanın işaretini kaldırın." : h == bolumler.Count ? "" : "Düzenlenecek dosya yok.") + (h > 0 ? " " + h + " bilgisayar okunamadı." : ""); Say();
                    }));
                }
                catch { }
            });
        }

        /// <summary>Plan satırı "kod|yol|bayt|neden|hedef": S kaldırılacak, T toplanacak, K kalacak.</summary>
        static TabloSatiri Satir(string satir)
        {
            var a = satir.Split('|'); if (a.Length < 5) return null; long boy; long.TryParse(a[2], out boy); string kod = a[0];
            string neden = a[3].Trim(); if (neden.Length > 1 && !char.IsUpper(neden[1])) neden = char.ToLower(neden[0], new CultureInfo("tr-TR")) + neden.Substring(1);
            var ne = kod == "S" ? new Hucre("Kaldırılacak" + (neden != "" ? ", " + neden : ""), Renk.HataKoyu, false, "1" + neden) : kod == "T" ? new Hucre("Toplanacak, " + (a[4].StartsWith("Materyaller\\") ? a[4].Substring(12) : a[4]).Replace("\\", " › "), Renk.Yazi, false, "2" + a[4]) : new Hucre("Kalacak" + (neden != "" ? ", " + neden : ""), null, false, "3" + neden);
            return new TabloSatiri(new Oge { Kod = kod, Satir = satir }, Path.GetFileName(a[1]), ne, new Hucre(boy <= 0 ? "" : boy < 1024 * 1024 ? Math.Max(1, boy / 1024) + " KB" : (boy / 1048576.0).ToString("0.0") + " MB", null, false, boy)) { Isaretli = kod != "K", IsaretYok = kod == "K", Soluk = kod == "K" };
        }

        void Uygula()
        {
            if (calisiyor) return;
            var isler = bolumler.Select(b => (b, l: Isaretlenebilir(b).Where(o => o.Isaretli).ToList())).Where(x => x.l.Count > 0).ToList(); if (isler.Count == 0) return;
            int t = isler.Sum(x => x.l.Count(o => ((Oge)o.Etiket).Kod == "T")), s = isler.Sum(x => x.l.Count) - t;
            var parca = new[] { t > 0 ? t + " dosya masaüstündeki Materyaller klasöründe toplanır" : "", s > 0 ? s + " dosya C:\\Sem Silinenler klasörüne taşınır ve 30 gün sonra silinir" : "" }.Where(x => x != "");
            if (MesajKutusu.Sor(this, isler.Count + " bilgisayarın masaüstü düzenlensin mi?", string.Join(", ", parca) + ". Bilgisayar: " + string.Join(", ", isler.Select(x => x.b.Pc.Baslik)) + ".", "Düzenle") != true) return;
            calisiyor = true; durum.ForeColor = Renk.Yazi2; durum.Text = "Dosyalar taşınıyor…"; Say();
            Task.Run(() =>
            {
                Parallel.ForEach(isler, x =>
                {
                    string hata = "", ozet = "", ayrinti = ""; bool eksik = false;
                    try
                    {
                        var m = new Mesaj("MASAUSTU_DUZENLE"); m["plan"] = string.Join("\n", x.l.Select(o => ((Oge)o.Etiket).Satir));
                        var c = Baglanti.Gonder(x.b.Pc.Ip, m, 300000);
                        if (!c.Tamam) hata = c["aciklama"]; else { ozet = c["aciklama"]; eksik = c["hata"] != "" && c["hata"] != "0"; ayrinti = eksik ? c["hatalar"].Trim().Replace("\r", "").Replace("\n", ", ") : ""; }
                    }
                    catch (Exception e) { hata = e.Message; }
                    try { BeginInvoke((Action)(() => { if (IsDisposed) return; x.b.Hata = hata; x.b.Sonuc = ozet; x.b.Eksik = eksik; x.b.Ayrinti = ayrinti; if (hata == "") x.b.Ogeler = x.b.Ogeler.Except(x.l).ToList(); ListeYaz(); })); } catch { }
                });
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        if (IsDisposed) return; calisiyor = false; int h = isler.Count(x => x.b.Hata != ""), ek = isler.Count(x => x.b.Eksik), iyi = isler.Count - h - ek;
                        durum.ForeColor = h > 0 ? Renk.HataKoyu : ek > 0 ? Renk.TuruncuKoyu : Renk.YesilKoyu;
                        durum.Text = string.Join(", ", new[] { iyi > 0 ? iyi + " bilgisayar düzenlendi" : "", ek > 0 ? ek + " bilgisayarda bazı dosyalar taşınamadı" : "", h > 0 ? h + " bilgisayarda yapılamadı" : "" }.Where(y => y != "")) + "."; Say();
                    }));
                }
                catch { }
            });
        }
    }
}
