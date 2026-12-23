// Başka bir bilgisayarın klasörlerinde gezme, dosya indirme ve o klasöre dosya gönderme.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Yonetici
{
    /// <summary>Uzaktaki bilgisayarın klasörlerinde gezip dosya indirmeye ve göndermeye yarar. Aktarımda sıradaki dosya yazar, iptal edilebilir.</summary>
    class DosyaTarayici : ModernForm
    {
        class Oge { public bool Klasor; public string Yol, Ad; }
        readonly Pc pc;
        readonly CizPaneli yolYazi = new CizPaneli { BackColor = Renk.Zemin };
        readonly TabloKutusu tablo = new TabloKutusu("Dosyalar", ("Ad", .60f), ("Boyut", .14f), ("Değiştirilme", .26f));
        readonly BosDurum bos = new BosDurum { Visible = false };
        readonly Label durum; readonly InceCubuk cubuk = new InceCubuk { Visible = false };
        readonly Buton geri, ev, indir, gonder, iptal, klasorAc;
        string mevcut = "", istenen = "", inenKlasor = ""; int sira; bool yukleniyor, aktariliyor; volatile bool iptalIstendi;

        public DosyaTarayici(Pc pc) : base("Dosyalar", 640, 460)
        {
            this.pc = pc; AltBaslik = pc.Baslik; SabitBoyut = true;
            var ip = new ToolTip { ShowAlways = true };
            geri = new Buton("", Ik.Yukari, ButonTuru.Ikincil) { Size = Tema.S(32, 32), AccessibleName = "Üst klasör" }; ip.SetToolTip(geri, "Üst klasör (Geri tuşu)");
            ev = new Buton("", Ik.Ev, ButonTuru.Ikincil) { Size = Tema.S(32, 32), AccessibleName = "Kısayollar" }; ip.SetToolTip(ev, "Kısayollar");
            yolYazi.Ciz = g => Tema.YaziCiz(g, Tema.OrtadanKisalt(g, YolAdi(istenen), Tema.Yazi(Tema.Pt.Govde), yolYazi.Width, 30), Tema.Yazi(Tema.Pt.Govde), Renk.Yazi, new RectangleF(0, 0, yolYazi.Width, yolYazi.Height));
            indir = new Buton("İndir…", Ik.Indir, ButonTuru.Birincil) { Enabled = false }; gonder = new Buton("Buraya gönder…", Ik.Yukle, ButonTuru.Ikincil) { Enabled = false };
            iptal = new Buton("İptal", "", ButonTuru.Ikincil) { Visible = false, Width = Tema.S(84) }; klasorAc = new Buton("Klasörü aç", Ik.KlasorAc, ButonTuru.Ikincil) { Visible = false };
            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.TextAlign = ContentAlignment.MiddleLeft; durum.AutoEllipsis = true;
            Icerik.Controls.AddRange(new Control[] { geri, ev, yolYazi, tablo, bos, cubuk, durum, klasorAc, gonder, indir, iptal });
            Icerik.Layout += (s, e) => Diz();

            var l = tablo.Liste; l.SelectionMode = SelectionMode.MultiExtended; l.BosIkon = Ik.Klasor; l.BosBaslik = "Bu klasör boş"; l.BosAlt = "Dosyaları buraya sürükleyerek gönderebilirsiniz.";
            l.AllowDrop = true;
            l.DragEnter += (s, e) => e.Effect = Gonderilebilir && e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None;
            l.DragDrop += (s, e) => { if (e.Data.GetData(DataFormats.FileDrop) is string[] f) Yukle(f); };
            l.SelectedIndexChanged += (s, e) => Dugmeler();
            l.DoubleClick += (s, e) => Ac();
            l.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { Ac(); e.Handled = true; } else if (e.KeyCode == Keys.Back) { Yukari(); e.Handled = true; } };
            geri.Click += (s, e) => Yukari(); ev.Click += (s, e) => Git(""); bos.Dugme.Click += (s, e) => Git(istenen);
            gonder.Click += (s, e) =>
            {
                using (var o = new OpenFileDialog { Multiselect = true, Title = "Bu klasöre gönderilecek dosyaları seçin" })
                    if (o.ShowDialog(this) == DialogResult.OK) Yukle(o.FileNames);
            };
            indir.Click += (s, e) => Indir();
            iptal.Click += (s, e) => { iptalIstendi = true; iptal.Enabled = false; durum.Text = "Bu dosya bitince durdurulacak…"; };
            klasorAc.Click += (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + inenKlasor + "\""); } catch { } };
            Shown += (s, e) => Git("");
            FormClosing += (s, e) =>
            {
                if (!aktariliyor) return;
                if (MesajKutusu.Sor(this, "Aktarım durdurulsun mu?", "Dosyalar hâlâ aktarılıyor. Kapatırsanız kalan dosyalar aktarılmaz.", "Durdur ve kapat", true) == true) iptalIstendi = true;
                else e.Cancel = true;
            };
        }

        bool Gonderilebilir => mevcut != "" && !yukleniyor && !aktariliyor;
        List<Oge> SeciliDosyalar => tablo.Secilenler.Select(x => (Oge)x.Etiket).Where(o => !o.Klasor).ToList();
        static string YolAdi(string p) => p == "" ? "Kısayollar" : p;

        void Diz()
        {
            if (iptal == null) return;
            int g = Icerik.Width, h = Icerik.Height, x = g;
            geri.Location = new Point(0, 0); ev.Location = new Point(geri.Right + Tema.S(6), 0); yolYazi.SetBounds(ev.Right + Tema.S(12), 0, g - ev.Right - Tema.S(12), geri.Height);
            foreach (var b in new[] { iptal, indir, gonder, klasorAc }) if (Tema.KendiGorunur(b)) { b.Location = new Point(x - b.Width, h - b.Height); x = b.Left - Tema.S(8); }
            durum.SetBounds(0, indir.Top, Math.Max(10, x - Tema.S(4)), indir.Height);
            tablo.SetBounds(0, geri.Bottom + Tema.S(8), g, h - indir.Height - Tema.S(14) - geri.Bottom - Tema.S(8)); bos.Bounds = tablo.Bounds;
            cubuk.SetBounds(0, tablo.Bottom + Tema.S(4), g, Tema.S(4));
        }

        void Dugmeler()
        {
            int n = SeciliDosyalar.Count;
            indir.Text = n > 1 ? n + " dosyayı indir…" : "İndir…"; indir.BoyutAyarla(); indir.Enabled = n > 0 && !yukleniyor && !aktariliyor;
            gonder.Enabled = Gonderilebilir; geri.Enabled = istenen != "" && !aktariliyor; ev.Enabled = !aktariliyor;
            tablo.Enabled = !aktariliyor; indir.Visible = gonder.Visible = !aktariliyor; iptal.Visible = aktariliyor; klasorAc.Visible = !aktariliyor && inenKlasor != "";
            Diz();
        }
        void DurumYaz(string m, bool hata = false) { durum.ForeColor = hata ? Renk.HataKoyu : Renk.Yazi2; durum.Text = m; }

        void Ac() { if (tablo.Secili?.Etiket is Oge o && !aktariliyor) if (o.Klasor) Git(o.Yol); else Indir(); }
        void Yukari()
        {
            if (istenen == "" || aktariliyor) return;
            var p = Path.GetDirectoryName(istenen.TrimEnd('\\')); Git(string.IsNullOrEmpty(p) || istenen.TrimEnd('\\').Length <= 2 ? "" : p);
        }

        /// <summary>Klasörü açar. Art arda tıklanınca yalnız son istenen klasörün cevabı gösterilir.</summary>
        void Git(string p, string sonra = "", bool hata = false)
        {
            int no = ++sira; istenen = p; yukleniyor = true; yolYazi.AccessibleName = YolAdi(p); yolYazi.Invalidate(); Dugmeler();
            if (sonra == "") { inenKlasor = ""; DurumYaz("Yükleniyor…"); }
            Task.Run(() =>
            {
                Mesaj c = null; string sorun = "";
                try { var m = new Mesaj("DOSYA_LISTE"); m["yol"] = p; c = Baglanti.Gonder(pc.Ip, m, 10000); if (!c.Tamam) sorun = c["aciklama"]; } catch (Exception e) { sorun = e.Message; }
                try { BeginInvoke((Action)(() => { if (no == sira && !IsDisposed) Geldi(p, c, sorun, sonra, hata); })); } catch { }
            });
        }

        void Geldi(string p, Mesaj c, string sorun, string sonra, bool sonraHata)
        {
            yukleniyor = false;
            if (sorun != "" || c == null)
            {
                mevcut = ""; tablo.Visible = false; bos.Visible = true; bos.Kur(Ik.Klasor, "Klasör açılamadı", sorun, "Yeniden dene", false); DurumYaz(sonra, sonraHata); Dugmeler(); return;
            }
            mevcut = p; bos.Visible = false; tablo.Visible = true;
            var l = new List<TabloSatiri>();
            foreach (var s in c["liste"].Split('\n').Where(x => x.Length > 2))
            {
                var a = s.Split('|'); if (a.Length < 2) continue;
                long boy = 0; bool klasor = a[0] == "D"; if (a[0] == "F" && (a.Length <= 2 || !long.TryParse(a[2], out boy))) continue;
                string ad = p == "" ? KisaAd(a[1]) : Path.GetFileName(a[1]); DateTime t = DateTime.MinValue;
                bool tarihli = a.Length > 3 && (DateTime.TryParseExact(a[3], new[] { "dd.MM.yyyy HH:mm", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out t) || DateTime.TryParse(a[3], out t));
                l.Add(new TabloSatiri(new Oge { Klasor = klasor, Yol = a[1], Ad = ad }, new Hucre(ad, null, false, (klasor ? "0" : "1") + (p == "" ? l.Count.ToString("000") : ad.ToLower())),
                    new Hucre(klasor ? "" : Boyut(boy), null, false, klasor ? (IComparable)null : boy), new Hucre(tarihli ? SaglikForm.Zaman(t) : a.Length > 3 ? a[3] : "", null, false, tarihli ? t : (IComparable)null))
                { Ikon = klasor ? Ik.Klasor : Ik.Belge, IkonRenk = klasor ? Renk.Vurgu : Renk.Yazi2 });
            }
            tablo.Doldur(l); if (tablo.Liste.Items.Count > 0) tablo.Liste.TopIndex = 0;
            int kl = l.Count(x => ((Oge)x.Etiket).Klasor), ds = l.Count - kl;
            if (sonra != "") DurumYaz(sonra, sonraHata);
            else DurumYaz(p == "" ? "Bir klasör açın" : l.Count == 0 ? "" : string.Join(", ", new[] { kl > 0 ? kl + " klasör" : "", ds > 0 ? ds + " dosya" : "" }.Where(x => x != "")));
            Dugmeler();
        }

        static string KisaAd(string yol)
        {
            var parca = yol.TrimEnd('\\').Split('\\');
            if (parca.Length <= 1) return parca[0] + " diski";
            if (yol.IndexOf("Public", StringComparison.OrdinalIgnoreCase) >= 0) return "Ortak masaüstü";
            var son = parca[parca.Length - 1];
            var tr = son == "Desktop" || son == "Masaüstü" ? "Masaüstü" : son == "Documents" ? "Belgeler" : son == "Downloads" ? "İndirilenler" : son;
            return tr + (parca.Length > 2 ? " (" + parca[2] + (yol.IndexOf("OneDrive", StringComparison.OrdinalIgnoreCase) >= 0 ? ", OneDrive" : "") + ")" : "");
        }
        static string Boyut(long b) => b < 1024 ? b + " B" : b < 1024 * 1024 ? b / 1024 + " KB" : b < 1024L * 1024 * 1024 ? (b / 1048576.0).ToString("0.0") + " MB" : (b / 1073741824.0).ToString("0.0") + " GB";

        /// <summary>Dosyaları sırayla aktarır; "3/12, dosya adı" yazar. Hatalı dosya ötekileri durdurmaz, sonunda adıyla söylenir.</summary>
        void Aktar(string fiil, List<string> dosyalar, Func<string, string> tek, Action<string, bool> bitti)
        {
            aktariliyor = true; iptalIstendi = false; iptal.Enabled = true; cubuk.Oran = 0; cubuk.Visible = true; Dugmeler();
            void Arayuz(Action a) { try { BeginInvoke((Action)(() => { if (!IsDisposed) a(); })); } catch { } }
            Task.Run(() =>
            {
                int ok = 0, sirada = 0; var hatali = new List<string>();
                foreach (var f in dosyalar)
                {
                    if (iptalIstendi) break;
                    int n = ++sirada; Arayuz(() => { cubuk.Oran = (n - 1) / (float)dosyalar.Count; cubuk.Invalidate(); if (!iptalIstendi) DurumYaz(n + "/" + dosyalar.Count + ", " + Path.GetFileName(f)); });
                    string h; try { h = tek(f); } catch (Exception e) { h = e.Message; }
                    if (h == "") ok++; else hatali.Add(Path.GetFileName(f) + " (" + h + ")");
                }
                int kalan = dosyalar.Count - ok - hatali.Count;
                var ozet = ok + " dosya " + fiil + (kalan > 0 ? ", durduruldu, " + kalan + " dosya kaldı" : "") + (hatali.Count > 0 ? ". Olmayan: " + string.Join(", ", hatali) : "");
                Arayuz(() => { aktariliyor = false; cubuk.Visible = false; bitti(ozet, hatali.Count > 0); Dugmeler(); });
            });
        }

        void Yukle(string[] secilen)
        {
            if (!Gonderilebilir) return;
            var hedef = mevcut; var l = secilen.Where(File.Exists).ToList(); int klasor = secilen.Length - l.Count;
            if (l.Count == 0) { DurumYaz("Klasör gönderilemez, dosya seçin.", true); return; }
            Aktar("gönderildi", l, f =>
            {
                if (new FileInfo(f).Length > 400L * 1024 * 1024) return "400 MB sınırını aşıyor";
                var m = new Mesaj("DOSYA_GONDER") { Veri = File.ReadAllBytes(f) }; m["ad"] = Path.GetFileName(f); m["klasor"] = hedef;
                var c = Baglanti.Gonder(pc.Ip, m, 180000); return c.Tamam ? "" : c["aciklama"];
            }, (ozet, hata) => Git(hedef, ozet + (klasor > 0 ? ", klasörler atlandı" : ""), hata));
        }

        internal Func<string> HedefSor;
        void Indir()
        {
            var l = SeciliDosyalar.Select(o => o.Yol).ToList(); if (l.Count == 0 || aktariliyor || yukleniyor) return;
            string hedef = HedefSor?.Invoke();
            if (hedef == null) using (var d = new FolderBrowserDialog { Description = "İndirilen dosyalar nereye kaydedilsin?", SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                hedef = d.SelectedPath;
            }
            inenKlasor = "";
            Aktar("indirildi", l, f =>
            {
                var m = new Mesaj("DOSYA_AL"); m["yol"] = f; var c = Baglanti.Gonder(pc.Ip, m, 180000);
                if (!c.Tamam) return c["aciklama"];
                var ad = Path.GetFileName(c["ad"]); var yer = Path.Combine(hedef, ad);
                for (int i = 2; File.Exists(yer); i++) yer = Path.Combine(hedef, Path.GetFileNameWithoutExtension(ad) + " (" + i + ")" + Path.GetExtension(ad));
                File.WriteAllBytes(yer, c.Veri); return "";
            }, (ozet, hata) => { inenKlasor = ozet.StartsWith("0 ") ? "" : hedef; DurumYaz(ozet, hata); });
        }

        internal void OnizlemeGit(string yol) => Git(yol);
        internal void OnizlemeAktarim(int n, int toplam, string ad) { aktariliyor = true; cubuk.Oran = (n - 1) / (float)toplam; cubuk.Visible = true; Dugmeler(); DurumYaz(n + "/" + toplam + ", " + ad); }
    }
}
