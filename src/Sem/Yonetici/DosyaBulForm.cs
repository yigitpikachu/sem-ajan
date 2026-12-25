// "Dosya bul": açık bilgisayarların hepsinde adla arama; bulunan dosya bu bilgisayara getirilir.
using System;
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
    class DosyaBulForm : ModernForm
    {
        class Oge { public Pc Pc; public string Yol; }
        readonly List<Pc> pcler; readonly int kapali;
        readonly Giris ara = new Giris { Ara = true, Ipucu = "Dosya adı (ör. ali veli plan)" };
        readonly TabloKutusu tablo = new TabloKutusu("Bulunan dosyalar", ("Dosya", .34f), ("Bilgisayar", .16f), ("Klasör", .30f), ("Değiştirilme", .20f));
        readonly Label durum;
        readonly Buton bul, getir, klasorAc;
        string inenKlasor = ""; int sira; bool getiriliyor;
        internal Func<string> HedefSor;

        public DosyaBulForm(List<Pc> tum) : base("Dosya bul", 760, 500)
        {
            pcler = tum.Where(p => p.Acik).ToList(); kapali = tum.Count - pcler.Count; SabitBoyut = true;
            AltBaslik = pcler.Count + " açık bilgisayarda aranır" + (kapali > 0 ? ", " + kapali + " kapalı" : "");
            bul = new Buton("Bul", Ik.Ara, ButonTuru.Birincil);
            getir = new Buton("Bu bilgisayara getir…", Ik.Indir, ButonTuru.Birincil) { Enabled = false };
            klasorAc = new Buton("Klasörü aç", Ik.KlasorAc, ButonTuru.Ikincil) { Visible = false };
            durum = Yazi.Etiket("Dosya adından hatırladığınız kelimeleri yazıp Enter'a basın.", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.TextAlign = ContentAlignment.MiddleLeft; durum.AutoEllipsis = true;
            var l = tablo.Liste; l.SelectionMode = SelectionMode.MultiExtended; l.BosIkon = Ik.Belge; l.BosBaslik = "Henüz arama yapılmadı"; l.BosAlt = "Büyük/küçük ve Türkçe harf farkı gözetilmez.";
            Icerik.Controls.AddRange(new Control[] { ara, bul, tablo, durum, klasorAc, getir });
            Icerik.Layout += (s, e) => Diz();
            ara.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; Ara(); } };
            bul.Click += (s, e) => Ara();
            l.SelectedIndexChanged += (s, e) => getir.Enabled = !getiriliyor && tablo.Secilenler.Count > 0;
            l.DoubleClick += (s, e) => Getir();
            getir.Click += (s, e) => Getir();
            klasorAc.Click += (s, e) => { try { System.Diagnostics.Process.Start("explorer.exe", "\"" + inenKlasor + "\""); } catch { } };
            Shown += (s, e) => ara.Focus();
            Icerik.PerformLayout();
        }

        void Diz()
        {
            if (getir == null) return;
            int g = Icerik.Width, h = Icerik.Height;
            bul.Location = new Point(g - bul.Width, 0); ara.SetBounds(0, 0, bul.Left - Tema.S(8), bul.Height);
            getir.Location = new Point(g - getir.Width, h - getir.Height);
            klasorAc.Location = new Point(getir.Left - klasorAc.Width - Tema.S(8), h - klasorAc.Height);
            durum.SetBounds(0, getir.Top, Math.Max(10, (klasorAc.Visible ? klasorAc.Left : getir.Left) - Tema.S(8)), getir.Height);
            tablo.SetBounds(0, ara.Bottom + Tema.S(10), g, h - getir.Height - Tema.S(20) - ara.Bottom);
        }

        void DurumYaz(string m, bool hata = false) { durum.ForeColor = hata ? Renk.HataKoyu : Renk.Yazi2; durum.Text = m; }

        void Ara()
        {
            var aranan = ara.Text.Trim();
            if (DosyaAramaMantik.Kelimeler(aranan).Sum(x => x.Length) < 2) { DurumYaz("En az iki harf yazın.", true); return; }
            if (pcler.Count == 0) { DurumYaz("Açık bilgisayar yok.", true); return; }
            if (!bul.Enabled) return; // süren arama bitmeden yenisi bilgisayarlara ikinci tarama açar
            bul.Enabled = false;
            int no = ++sira, biten = 0, toplam = pcler.Count;
            var bulunan = new List<TabloSatiri>(); var sorunlu = new List<string>(); var yarim = new List<string>();
            tablo.Liste.BosBaslik = "Aranıyor…"; tablo.Doldur(bulunan); klasorAc.Visible = false; getir.Enabled = false; Diz();
            DurumYaz("Aranıyor, 0/" + toplam + " bilgisayar bitti…");
            foreach (var pc in pcler)
                Task.Run(() =>
                {
                    Mesaj c = null; string sorun = "";
                    try { var m = new Mesaj("DOSYA_ARA"); m["ad"] = aranan; c = Baglanti.Gonder(pc.Ip, m, 60000); if (!c.Tamam) sorun = c["aciklama"].StartsWith("Bilinmeyen komut") ? "Sem güncellenmeli" : c["aciklama"]; }
                    catch (Exception e) { sorun = e.Message; }
                    try
                    {
                        BeginInvoke((Action)(() =>
                        {
                            if (no != sira || IsDisposed) return;
                            biten++;
                            if (sorun != "") sorunlu.Add(pc.Baslik + " (" + sorun + ")");
                            else
                            {
                                if (c["yarim"] == "1") yarim.Add(pc.Baslik);
                                bulunan.AddRange(Encoding.UTF8.GetString(c.Veri ?? new byte[0]).Split('\n').Select(x => Satir(pc, x)).Where(x => x != null));
                                tablo.Doldur(bulunan);
                            }
                            if (biten < toplam) { DurumYaz("Aranıyor, " + biten + "/" + toplam + " bilgisayar bitti, " + bulunan.Count + " dosya"); return; }
                            tablo.Liste.BosBaslik = "Dosya bulunamadı"; tablo.Liste.Invalidate(); bul.Enabled = !getiriliyor;
                            var ozet = bulunan.Count + " dosya bulundu.";
                            if (yarim.Count > 0) ozet += " " + string.Join(", ", yarim) + ": hepsine bakılamadı, adı daha ayrıntılı yazın.";
                            if (sorunlu.Count > 0) ozet += " Aranamadı: " + string.Join(", ", sorunlu);
                            DurumYaz(ozet, sorunlu.Count > 0);
                        }));
                    }
                    catch (InvalidOperationException) { }
                });
        }

        static TabloSatiri Satir(Pc pc, string s)
        {
            var a = s.Split('|'); long boy; if (a.Length < 4 || a[0] != "F" || !long.TryParse(a[2], out boy)) return null;
            int i = a[1].LastIndexOf('\\'); var ad = a[1].Substring(i + 1); var klasor = i > 0 ? a[1].Substring(0, i) : "";
            DateTime t; bool tarihli = DateTime.TryParseExact(a[3], "dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out t);
            return new TabloSatiri(new Oge { Pc = pc, Yol = a[1] }, new Hucre(ad, null, false, ad.ToLower()), new Hucre(pc.Baslik), new Hucre(KisaKlasor(klasor), Renk.Yazi2), new Hucre(tarihli ? SaglikForm.Zaman(t) : a[3], null, false, tarihli ? t : (IComparable)null)) { Ikon = Ik.Belge, IkonRenk = Renk.Yazi2 };
        }

        /// <summary>"C:\Users\Ayşe\Desktop\x" → "Ayşe › Masaüstü › x".</summary>
        internal static string KisaKlasor(string k)
        {
            var p = k.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries).ToList();
            if (p.Count > 2 && p[1].Equals("Users", StringComparison.OrdinalIgnoreCase)) p.RemoveRange(0, 2);
            return string.Join(" › ", p.Select(x => x == "Desktop" ? "Masaüstü" : x == "Documents" ? "Belgeler" : x == "Downloads" ? "İndirilenler" : x));
        }

        void Getir()
        {
            var l = tablo.Secilenler.Select(x => (Oge)x.Etiket).ToList(); if (l.Count == 0 || getiriliyor) return;
            string hedef = HedefSor?.Invoke();
            if (hedef == null) using (var d = new FolderBrowserDialog { Description = "Dosyalar nereye kaydedilsin?", SelectedPath = Environment.GetFolderPath(Environment.SpecialFolder.Desktop) })
            {
                if (d.ShowDialog(this) != DialogResult.OK) return;
                hedef = d.SelectedPath;
            }
            getiriliyor = true; getir.Enabled = false; bul.Enabled = false; klasorAc.Visible = false; Diz();
            Task.Run(() =>
            {
                int ok = 0, n = 0; var hatali = new List<string>();
                foreach (var o in l)
                {
                    var adi = o.Yol.Substring(o.Yol.LastIndexOf('\\') + 1); int sirada = ++n;
                    try { BeginInvoke((Action)(() => DurumYaz(sirada + "/" + l.Count + " getiriliyor, " + adi))); } catch (InvalidOperationException) { }
                    try
                    {
                        var m = new Mesaj("DOSYA_AL"); m["yol"] = o.Yol; var c = Baglanti.Gonder(o.Pc.Ip, m, 180000);
                        if (!c.Tamam) { hatali.Add(adi + " (" + c["aciklama"] + ")"); continue; }
                        var ad = Path.GetFileName(c["ad"]); var yer = Path.Combine(hedef, ad);
                        for (int i = 2; File.Exists(yer); i++) yer = Path.Combine(hedef, Path.GetFileNameWithoutExtension(ad) + " (" + i + ")" + Path.GetExtension(ad));
                        File.WriteAllBytes(yer, c.Veri); ok++;
                    }
                    catch (Exception e) { hatali.Add(adi + " (" + e.Message + ")"); }
                }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        getiriliyor = false; bul.Enabled = true; getir.Enabled = tablo.Secilenler.Count > 0; inenKlasor = hedef; klasorAc.Visible = ok > 0;
                        DurumYaz(ok + " dosya getirildi." + (hatali.Count > 0 ? " Olmayan: " + string.Join(", ", hatali) : ""), hatali.Count > 0); Diz();
                    }));
                }
                catch (InvalidOperationException) { }
            });
        }

        internal void OnizlemeDoldur(string aranan, IEnumerable<(Pc pc, string liste)> l)
        {
            ara.Text = aranan; var s = l.SelectMany(x => x.liste.Split('\n').Select(y => Satir(x.pc, y)).Where(y => y != null)).ToList();
            tablo.Doldur(s); DurumYaz(s.Count + " dosya bulundu.");
        }
    }
}
