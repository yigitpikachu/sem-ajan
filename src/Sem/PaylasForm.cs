using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Arayuz;
using Sem.Ortak;

namespace Sem.Ajan
{
    /// <summary>
    /// Sem Paylaş, gönderen tarafı (/paylas): üstte dosyalar, isteğe bağlı not, altında "Kime gitsin?" ve tam genişlikte Gönder.
    /// Her kişinin durumu kendi kutusunda yazar (onay bekleniyor, gönderiliyor, gönderildi, neden gönderilemedi).
    /// </summary>
    class PaylasForm : ModernForm
    {
        readonly List<Dosya> dosyalar = new List<Dosya>();
        readonly Dictionary<string, KisiKutusu> kisiler = new Dictionary<string, KisiKutusu>();
        readonly BirakmaAlani bos;
        readonly Panel dosyaKutu, dosyaIc, kisiKutu;
        readonly DosyaListesi dosyaListe;
        readonly FlowLayoutPanel kisiListe;
        readonly Buton dosyaEkle, notEkle, yenile, neden, gonder;
        readonly Giris not;
        readonly Label toplamYazi, kimeYazi, kimeBilgi, durum;
        readonly bool onizleme;
        PaylasKanali kanal;
        bool baglanti, araniyor, sonucVar, bitti, suruklenen;
        int bekleyen, taraniyor, istenen;
        string sonuc = "", ayrinti = "", uyari = "";
        Color sonucRenk;
        /// <summary>Önizleme ve davranış denetimi: hizmete gidecek ileti buraya düşer.</summary>
        internal Func<string[], bool> OnizlemeKanali;

        /// <summary>Bilgisayara gönderimde tek dosya sınırı (Paylasim.SemGonder ile aynı).</summary>
        static long EnBuyuk => Sabitler.MaxCerceve - 2 * 1024 * 1024;

        public class Dosya { public string Yol, Ad; public long Boyut; public bool Yok; }

        public PaylasForm(IEnumerable<string> ilk, bool onizleme = false) : base(null, 460, 452)
        {
            this.onizleme = onizleme;
            Text = "Sem Paylaş"; SabitBoyut = true; ShowInTaskbar = true; StartPosition = FormStartPosition.CenterScreen; AllowDrop = true;
            int pay = Tema.S(22);
            Icerik.SetBounds(pay, Tema.S(48), ClientSize.Width - 2 * pay, ClientSize.Height - Tema.S(48) - Tema.S(18)); CamBoyu = Tema.S(48);

            bos = new BirakmaAlani { TabIndex = 0 };
            bos.Click += (s, e) => DosyaSec();
            dosyaListe = new DosyaListesi(dosyalar) { TabIndex = 0 };
            dosyaListe.Cikar += d => { if (bekleyen > 0) return; dosyalar.Remove(d); IcerikDegisti(); DosyalariDiz(); };
            dosyaIc = new Panel { AutoScroll = true, BackColor = Renk.Yuzey }; dosyaIc.Controls.Add(dosyaListe);
            dosyaKutu = new Panel { BackColor = Renk.Zemin };
            dosyaKutu.Paint += (s, e) =>
            {
                Tema.Kaliteli(e.Graphics);
                Tema.Doldur(e.Graphics, new RectangleF(.5f, .5f, dosyaKutu.Width - 1.5f, dosyaKutu.Height - 1.5f), Tema.S(Olcu.KartYaricap), Renk.Yuzey, suruklenen ? Renk.Vurgu : Renk.CizgiKoyu);
            };
            var dosyaSar = InceKaydirma.Sar(dosyaIc);
            dosyaKutu.Controls.Add(dosyaSar);
            dosyaKutu.Resize += (s, e) => { dosyaSar.SetBounds(Tema.S(4), Tema.S(4), dosyaKutu.Width - Tema.S(8), dosyaKutu.Height - Tema.S(8)); dosyaListe.Width = dosyaSar.Width; };

            dosyaEkle = new Buton("Dosya ekle", Ik.Ekle, ButonTuru.Sade) { ForeColorOzel = Renk.Vurgu, TabIndex = 1 };
            dosyaEkle.Click += (s, e) => DosyaSec();
            notEkle = new Buton("Not ekle", Ik.Duzenle, ButonTuru.Sade) { ForeColorOzel = Renk.Vurgu, TabIndex = 2 };
            notEkle.Click += (s, e) => { NotAc(); not.Focus(); };
            toplamYazi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); toplamYazi.TextAlign = ContentAlignment.MiddleRight;
            not = new Giris { Ipucu = "Dosyayla birlikte görünecek kısa not", Visible = false, TabIndex = 3, Bicim = GirisBicimi.Yok };
            not.Kutu.AccessibleName = "Not";
            not.TextChanged += (s, e) => { IcerikDegisti(); Guncelle(); };
            not.Kutu.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; if (gonder.Enabled && !bitti) Gonder(); } };

            kimeYazi = Yazi.Etiket("Kime gitsin?", Tema.Pt.Govde, true, Renk.Yazi, false); kimeYazi.TextAlign = ContentAlignment.MiddleLeft;
            kimeBilgi = Yazi.Etiket("", Tema.Pt.Ikincil, false, Renk.Yazi2, false); kimeBilgi.TextAlign = ContentAlignment.MiddleRight;
            yenile = new Buton("", Ik.Yenile, ButonTuru.Sade) { TabIndex = 4, AccessibleName = "Listeyi yenile" };
            new Ipucu().SetToolTip(yenile, "Listeyi yenile");
            yenile.Click += (s, e) => Ara();

            kisiListe = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, WrapContents = true, AutoScroll = true, BackColor = Renk.Zemin, TabIndex = 5 };
            kisiListe.Paint += (s, e) =>
            {
                if (kisiler.Count > 0) return;
                var r = new RectangleF(0, 0, kisiKutu.Width, kisiKutu.Height);
                if (araniyor) { Tema.YaziCiz(e.Graphics, "Açık bilgisayarlar ve telefonlar aranıyor…", Tema.Yazi(Tema.Pt.Govde), Renk.Yazi2, r, StringAlignment.Center); return; }
                bool liste = baglanti || onizleme && !sonucVar;
                Tema.YaziCiz(e.Graphics, liste ? "Açık bilgisayar ya da telefon bulunamadı" : "Liste alınamadı", Tema.YaziKalin(Tema.Pt.Govde), Renk.Yazi, new RectangleF(0, r.Height / 2 - Tema.S(20), r.Width, Tema.S(20)), StringAlignment.Center);
                Tema.YaziCiz(e.Graphics, liste ? "Telefonda LocalSend açıksa burada görünür." : "Yenile düğmesiyle yeniden deneyin.", Tema.Yazi(Tema.Pt.Ikincil), Renk.Yazi2, new RectangleF(0, r.Height / 2 + Tema.S(2), r.Width, Tema.S(20)), StringAlignment.Center);
            };
            kisiKutu = InceKaydirma.Sar(kisiListe);

            durum = Yazi.Etiket("", Tema.Pt.Govde, false, Renk.Yazi2, false); durum.TextAlign = ContentAlignment.MiddleLeft; durum.AutoEllipsis = true;
            EventHandler nedenAc = (s, e) => { if (ayrinti != "") MesajKutusu.Bilgi(this, "Gönderilemedi", ayrinti, true); };
            durum.Click += nedenAc;
            neden = new Buton("Neden?", "", ButonTuru.Sade) { ForeColorOzel = Renk.Vurgu, Visible = false, TabIndex = 5, AccessibleName = "Neden gönderilemedi?" }; // klavyeyle de ulaşılsın
            neden.Click += nedenAc;
            gonder = new Buton("Gönder", Ik.GonderOk, ButonTuru.Birincil) { TabIndex = 6 };
            gonder.Click += (s, e) => { if (bitti) Close(); else Gonder(); };
            Icerik.Controls.AddRange(new Control[] { bos, dosyaKutu, dosyaEkle, notEkle, toplamYazi, not, kimeYazi, kimeBilgi, yenile, kisiKutu, durum, neden, gonder });
            Icerik.Resize += (s, e) => Yerlestir();

            DragEnter += (s, e) => { bool d = e.Data.GetDataPresent(DataFormats.FileDrop) && bekleyen == 0; e.Effect = d ? DragDropEffects.Copy : DragDropEffects.None; Surukle(d); };
            DragLeave += (s, e) => Surukle(false);
            DragDrop += (s, e) => { Surukle(false); if (bekleyen == 0) Ekle((string[])e.Data.GetData(DataFormats.FileDrop)); };

            araniyor = true;
            Ekle(ilk);
            DosyalariDiz();
            Shown += (s, e) => { if (!onizleme) Ara(); };
            FormClosing += KapanirkenSor;
            FormClosed += (s, e) => kanal?.Dispose();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            Tema.YaziCiz(e.Graphics, "Dosya gönder", Tema.YaziKalin(Tema.Pt.Baslik), Renk.Yazi, new RectangleF(Icerik.Left, 0, Tema.S(300), Tema.S(42)));
        }

        // ------------------------------------------------------------------ yerleşim
        void Yerlestir()
        {
            if (gonder == null) return;
            int g = Icerik.Width, y = 0, alt = Icerik.Height;
            bool dosyaVar = dosyalar.Count > 0;
            int kutuH = dosyaVar ? Math.Min(3, dosyalar.Count) * DosyaListesi.SatirH + Tema.S(8) + (dosyalar.Count > 3 ? DosyaListesi.SatirH / 2 : 0) : Tema.S(64);
            bos.Visible = !dosyaVar; dosyaKutu.Visible = dosyaVar;
            (dosyaVar ? (Control)dosyaKutu : bos).SetBounds(0, y, g, kutuH);
            y += kutuH + Tema.S(4);
            dosyaEkle.Visible = dosyaVar;
            int x = -Tema.S(10); // düğmenin iç boşluğu kadar sola: simge kutunun kenarıyla hizalı
            if (dosyaVar) { dosyaEkle.Location = new Point(x, y); x = dosyaEkle.Right + Tema.S(4); }
            notEkle.Location = new Point(x, y);
            toplamYazi.SetBounds(g / 2, y, g - g / 2 - Tema.S(2), dosyaEkle.Height);
            if (Tema.KendiGorunur(notEkle) || dosyaVar) y += dosyaEkle.Height;
            if (Tema.KendiGorunur(not)) { y += Tema.S(4); not.SetBounds(0, y, g, Tema.S(30)); y += Tema.S(30); }
            y += Tema.S(8);
            kimeYazi.SetBounds(0, y, Tema.S(200), Tema.S(Olcu.Buton));
            yenile.Location = new Point(g - yenile.Width + Tema.S(6), y);
            kimeBilgi.SetBounds(Tema.S(200), y, yenile.Left - Tema.S(204), Tema.S(Olcu.Buton));
            y += Tema.S(32);
            gonder.BoyutAyarla(); int gw = Math.Max(Tema.S(118), gonder.Width), gh = Tema.S(32);
            gonder.SetBounds(g - gw, alt - gh, gw, gh);
            neden.SetBounds(gonder.Left - Tema.S(4) - neden.Width, gonder.Top + (gh - neden.Height) / 2, neden.Width, neden.Height);
            DurumYerlestir();
            int ara = Tema.S(8), sagPay = Tema.S(14); // kaydırma çubuğu kutuların sağındaki kenar boşluğunda durur
            kisiKutu.SetBounds(0, y, g + sagPay, Math.Max(Tema.S(60), gonder.Top - Tema.S(12) - y));
            foreach (Control k in kisiListe.Controls) KisiBoyutu(k, (g - ara) / 2, ara);
        }

        /// <summary>Tek satırlık durum yazısı düğmeyle aynı orta çizgide; iki satıra taşan yazı yukarı doğru uzar.</summary>
        void DurumYerlestir()
        {
            int w = (Tema.KendiGorunur(neden) ? neden.Left : gonder.Left) - Tema.S(12);
            int ek; using (var g = CreateGraphics()) ek = Tema.Olc(g, durum.Text, durum.Font) > w ? Tema.S(6) : 0;
            durum.SetBounds(0, gonder.Top - ek, w, gonder.Height + ek);
        }

        void KisiBoyutu(Control k, int w, int ara)
        {
            if (k is KisiKutusu) { k.Size = new Size(w, Tema.S(42)); k.Margin = new Padding(0, 0, kisiListe.Controls.GetChildIndex(k) % 2 == 0 ? ara : 0, ara); }
        }

        void DosyalariDiz()
        {
            dosyaListe.Yenile();
            toplamYazi.Text = dosyalar.Count == 0 ? "" : dosyalar.Count + " dosya, " + Boyut(dosyalar.Sum(d => d.Boyut));
            Yerlestir(); Guncelle();
        }

        void NotAc() { notEkle.Visible = false; not.Visible = true; Yerlestir(); }

        void Surukle(bool v) { if (suruklenen == v) return; suruklenen = v; bos.Hedef = v; bos.Invalidate(); dosyaKutu.Invalidate(); }

        internal static string Boyut(long b) => b >= 1024 * 1024 ? (b / 1024.0 / 1024).ToString("0.0") + " MB" : Math.Max(1, b / 1024) + " KB";

        // ------------------------------------------------------------------ dosyalar
        void DosyaSec()
        {
            if (bekleyen > 0) return;
            using (var o = new OpenFileDialog { Multiselect = true, Title = "Gönderilecek dosyaları seçin" })
                if (o.ShowDialog(this) == DialogResult.OK) Ekle(o.FileNames);
        }

        /// <summary>Dosyaları ve klasörlerin içindekileri ekler. Tarama arka planda yapılır: ağ klasöründe pencere donmaz.</summary>
        async void Ekle(IEnumerable<string> yollar)
        {
            var l = (yollar ?? new string[0]).Where(y => !string.IsNullOrWhiteSpace(y)).ToList();
            if (l.Count == 0) return;
            taraniyor++; Guncelle();
            var (bulunan, not) = onizleme ? Tara(l) : await Task.Run(() => Tara(l));
            taraniyor--;
            if (IsDisposed) return;
            var var_ = new HashSet<string>(dosyalar.Select(d => d.Yol), StringComparer.OrdinalIgnoreCase);
            foreach (var d in bulunan) if (var_.Add(d.Yol)) dosyalar.Add(d);
            IcerikDegisti();
            uyari = not != "" ? not : sonradanNot; sonradanNot = "";
            DosyalariDiz();
        }

        const int KlasorSiniri = 500;

        static (List<Dosya>, string) Tara(List<string> yollar)
        {
            var l = new List<Dosya>(); string not = "";
            void Koy(string y) { var d = new Dosya { Yol = y, Ad = Path.GetFileName(y) }; try { d.Boyut = new FileInfo(y).Length; } catch { d.Yok = true; } l.Add(d); }
            foreach (var y in yollar)
            {
                try
                {
                    if (File.Exists(y)) { Koy(y); continue; }
                    if (!Directory.Exists(y)) { not = Path.GetFileName(y) + " bulunamadı."; continue; }
                }
                catch { continue; }
                var sira = new Queue<string>(); sira.Enqueue(y); int n = 0; bool tasti = false;
                while (sira.Count > 0 && !tasti)
                {
                    var k = sira.Dequeue();
                    try
                    {
                        foreach (var f in Directory.GetFiles(k)) { if (n >= KlasorSiniri) { tasti = true; break; } Koy(f); n++; }
                        foreach (var a in Directory.GetDirectories(k)) sira.Enqueue(a);
                    }
                    catch { not = Path.GetFileName(k) + " klasörü okunamadı, atlandı."; }
                }
                if (tasti) not = "Klasörden yalnız ilk " + KlasorSiniri + " dosya eklendi.";
                else if (n == 0 && not == "") not = Path.GetFileName(y) + " klasöründe dosya yok.";
            }
            return (l, not);
        }

        // ------------------------------------------------------------------ hizmet kanalı
        bool Yolla(params string[] a) => OnizlemeKanali != null ? OnizlemeKanali(a) : kanal != null && kanal.Gonder(a);

        async void Ara()
        {
            if (bekleyen > 0 || araniyor && kisiler.Count == 0 && baglanti) return;
            var secili = new HashSet<string>(kisiler.Values.Where(k => k.Secili).Select(k => k.Id));
            araniyor = true; sonucVar = false; ayrinti = "";
            foreach (var k in kisiler.Values) k.Dispose();
            kisiler.Clear(); kisiListe.Controls.Clear(); eskiSecim = secili;
            Guncelle(); kisiListe.Invalidate();
            if (!baglanti && OnizlemeKanali == null)
            {
                var yeni = new PaylasKanali(); kanal?.Dispose(); kanal = yeni;
                yeni.Geldi += a => { try { BeginInvoke((Action)(() => { if (kanal == yeni) KanalGeldi(a); })); } catch { } };
                bool oldu = await Task.Run(() => yeni.Baglan()); // hizmet yoksa 3 saniye bekler; pencere bu sırada donmaz
                if (IsDisposed) return;
                baglanti = oldu;
            }
            if (!Yolla("CIHAZLAR")) Koptu();
        }
        HashSet<string> eskiSecim = new HashSet<string>();

        void Koptu()
        {
            baglanti = false; araniyor = false;
            bool yarim = bekleyen > 0; bekleyen = 0;
            foreach (var k in kisiler.Values.Where(k => k.Durum == 1)) { k.Durum = 3; k.Not = "Bağlantı koptu"; k.Invalidate(); }
            Sonuc(yarim ? "Sem Ajan hizmetiyle bağlantı koptu, gönderim yarım kalmış olabilir." : "Sem Ajan hizmetine ulaşılamadı.", Renk.HataKoyu);
            kisiListe.Invalidate(); Guncelle();
        }

        void KanalGeldi(string[] a)
        {
            KisiKutusu k;
            switch (a[0])
            {
                case "CIHAZ":
                    if (kisiler.ContainsKey(a[1])) break;
                    k = new KisiKutusu(a[1], a[2], a[3], a[4], a[5], a.Length > 6 ? a[6] : "") { Secili = eskiSecim.Contains(a[1]) };
                    var kk = k;
                    k.Click += (s, e) =>
                    {
                        if (bekleyen > 0) return;
                        kk.Secili = !kk.Secili;
                        if (kk.Durum != 0) { kk.Durum = 0; kk.Not = ""; }
                        SonucuKaldir(); Guncelle();
                    };
                    kisiler[a[1]] = k; kisiListe.Controls.Add(k);
                    KisiBoyutu(k, (Icerik.Width - Tema.S(8)) / 2, Tema.S(8));
                    Guncelle();
                    break;
                case "SON":
                    araniyor = false; kisiListe.Invalidate(); Guncelle();
                    break;
                case "ILERLEME":
                {
                    int y; if (kisiler.TryGetValue(a[1], out k) && int.TryParse(a[2], out y) && k.Durum == 1) { k.Ilerleme = y / 100f; k.Invalidate(); Guncelle(); }
                    break;
                }
                case "BITTI":
                    if (kisiler.TryGetValue(a[1], out k)) { k.Durum = a[2] == "1" ? 2 : 3; k.Not = a.Length > 3 ? a[3] : ""; k.Invalidate(); }
                    if (bekleyen == 0) break;
                    if (--bekleyen == 0) HepsiBitti();
                    Guncelle();
                    if (bekleyen == 0 && sonradan.Count > 0)
                    {
                        // Gönderim sürerken sağ tıkla eklenenler: şimdi listeye girer, önceki sonuç satırda kalır
                        var l = sonradan.ToArray(); sonradan.Clear(); sonradanNot = sonuc; Ekle(l);
                    }
                    break;
                case "KOPTU":
                    if (!IsDisposed) Koptu();
                    break;
            }
        }

        void HepsiBitti()
        {
            var tamam = kisiler.Values.Where(x => x.Durum == 2 && x.Secili).ToList(); var olmayan = kisiler.Values.Where(x => x.Durum == 3 && x.Secili).ToList();
            foreach (var x in tamam) x.Secili = false; // yeniden gönderince yalnız ulaşmayanlara gider
            ayrinti = string.Join("\n", olmayan.Select(x => x.Ad + ": " + x.Not));
            if (olmayan.Count > 0)
            {
                Sonuc((tamam.Count > 0 ? tamam.Count + " kişiye ulaştı. " : "") + (olmayan.Count == 1 ? olmayan[0].Ad + ": " + olmayan[0].Not : olmayan.Count + " kişiye ulaşmadı."), Renk.HataKoyu);
                return;
            }
            // Hizmet kaç dosyayı gönderdiğini yazar; eksikse gizlenmez
            int giden = istenen;
            foreach (var x in tamam) { int n; if (int.TryParse((x.Not ?? "").Split(' ')[0], out n)) giden = Math.Min(giden, n); }
            bitti = true;
            var kime = tamam.Count > 1 ? tamam.Count + " kişiye " : tamam.Count == 1 ? tamam[0].Ad + ": " : "";
            if (istenen == 0) Sonuc(kime + "not iletildi.", Renk.YesilKoyu);
            else if (giden < istenen) Sonuc(kime + istenen + " dosyadan " + giden + " tanesi gönderildi.", Renk.TuruncuKoyu);
            else Sonuc(kime + istenen + " dosya gönderildi.", Renk.YesilKoyu);
        }

        void Sonuc(string m, Color renk) { sonuc = m; sonucRenk = renk; sonucVar = true; }
        void SonucuKaldir() { sonucVar = false; bitti = false; ayrinti = ""; }

        /// <summary>Dosya ya da not değişti: eski sonuçlar artık bu içeriğe ait değil.</summary>
        void IcerikDegisti()
        {
            if (bekleyen > 0) return;
            SonucuKaldir(); uyari = "";
            foreach (var k in kisiler.Values.Where(k => k.Durum != 0)) { k.Durum = 0; k.Not = ""; k.Invalidate(); }
        }

        // ------------------------------------------------------------------ gönderme
        List<KisiKutusu> Secililer => kisiler.Values.Where(k => k.Secili).ToList();

        /// <summary>Gönderilemiyorsa nedeni; gönderilebiliyorsa "".</summary>
        string Engel()
        {
            if (taraniyor > 0) return "Dosyalar okunuyor…";
            if (dosyalar.Count == 0 && not.Text.Trim() == "") return "Dosya ekleyin ya da not yazın.";
            if (Secililer.Count == 0) return "Kime gideceğini seçin.";
            var buyuk = dosyalar.FirstOrDefault(d => d.Boyut > EnBuyuk);
            if (buyuk != null && Secililer.Any(k => !k.Telefon)) return Kisa(buyuk.Ad) + " 400 MB'tan büyük, bilgisayara gönderilemez.";
            return "";
        }

        static string Kisa(string ad) => ad.Length <= 34 ? ad : ad.Substring(0, 20).TrimEnd() + "…" + ad.Substring(ad.Length - 12);

        void Guncelle()
        {
            if (gonder == null) return;
            var sec = Secililer; bool gidiyor = bekleyen > 0;
            var engel = gidiyor ? "" : Engel();
            // Düğme
            gonder.Tur = bitti ? ButonTuru.Ikincil : ButonTuru.Birincil;
            gonder.Ikon = bitti ? "" : Ik.GonderOk;
            var eskiYazi = gonder.Text; gonder.Text = bitti ? "Kapat" : gidiyor ? "Gönderiliyor…" : (sonucVar && ayrinti != "" ? "Yeniden gönder" : "Gönder") + (sec.Count > 1 ? " (" + sec.Count + " kişi)" : ""); if (gonder.Text != eskiYazi) Yerlestir();
            gonder.Enabled = bitti || !gidiyor && engel == "";
            // Seçim bilgisi
            kimeBilgi.Text = araniyor && !gidiyor ? "Aranıyor…" : sec.Count > 0 ? sec.Count + " kişi seçili" : kisiler.Count > 0 ? kisiler.Count + " kişi bulundu" : "";
            yenile.Enabled = !gidiyor && !araniyor;
            dosyaEkle.Enabled = notEkle.Enabled = not.Enabled = bos.Enabled = !gidiyor; dosyaListe.Kilitli = gidiyor;
            // Durum satırı
            string m; Color r = Renk.Yazi2;
            if (gidiyor)
            {
                var onay = kisiler.Values.Where(k => k.Durum == 1 && k.Ilerleme <= 0 && !k.YalnizNot).ToList();
                m = onay.Count == 0 ? "Gönderiliyor…" : onay.Count == 1 ? onay[0].Ad + " kabul edince gönderilecek." : onay.Count + " kişinin kabul etmesi bekleniyor.";
            }
            else if (sonucVar) { m = sonuc; r = sonucRenk; }
            else if (uyari != "") { m = uyari; r = Renk.TuruncuKoyu; }
            else { m = engel == "Kime gideceğini seçin." && kisiler.Count == 0 ? araniyor ? "" : "Gönderilecek kimse bulunamadı." : engel; if (engel.Contains("400 MB")) r = Renk.TuruncuKoyu; }
            bool satirDegisti = (m == "") != (durum.Text == "");
            durum.Text = m; neden.Visible = sonucVar && ayrinti != "" && !gidiyor; if (satirDegisti) Yerlestir(); else DurumYerlestir(); // durum yazısı yokken kişi listesi aşağı uzar
            durum.ForeColor = r; durum.Cursor = ayrinti != "" ? Cursors.Hand : Cursors.Default;
        }

        async void Gonder()
        {
            var hedefler = Secililer;
            if (bekleyen > 0 || Engel() != "") return;
            SonucuKaldir(); uyari = "";
            var yazi = not.Text.Trim(); var l = dosyalar.ToList();
            bekleyen = hedefler.Count; istenen = l.Count;
            foreach (var k in kisiler.Values) { k.Durum = k.Secili ? 1 : 0; k.Not = ""; k.Ilerleme = 0; k.YalnizNot = l.Count == 0; k.Invalidate(); }
            Guncelle();
            // Eklendikten sonra silinen ya da taşınan dosya sessizce atlanmasın
            Action bak = () => { foreach (var d in l) d.Yok = !File.Exists(d.Yol); };
            if (onizleme) bak(); else await Task.Run(bak);
            if (IsDisposed) return;
            var yok = l.Where(d => d.Yok).ToList();
            if (yok.Count > 0)
            {
                bekleyen = 0; foreach (var k in hedefler) { k.Durum = 0; k.Invalidate(); }
                Sonuc((yok.Count == 1 ? Kisa(yok[0].Ad) + " yerinde değil." : yok.Count + " dosya yerinde değil.") + " Listeden çıkarıp yeniden gönderin.", Renk.HataKoyu);
                dosyaListe.Yenile(); Guncelle(); return;
            }
            var yollar = string.Join("\n", l.Select(d => d.Yol));
            foreach (var k in hedefler) if (!Yolla("GONDER", k.Id, yollar, yazi)) { Koptu(); return; }
        }

        void KapanirkenSor(object s, FormClosingEventArgs e)
        {
            if (bekleyen == 0 || e.CloseReason != CloseReason.UserClosing) return;
            if (MesajKutusu.Sor(this, "Gönderim sürüyor", "Pencereyi kapatırsanız gönderim arkada sürer, ama sonucu buradan göremezsiniz.", "Kapat") != true) { e.Cancel = true; DialogResult = DialogResult.None; }
        }

        // ------------------------------------------------------------------ önizleme yardımcıları (Onizleme.Ekran.cs)
        internal void OnizlemeKanal(params string[] a) => KanalGeldi(a);
        internal void OnizlemeCihaz(string id, int durum, float ilerleme = 0, string not = "")
        {
            var k = kisiler[id]; k.Secili = true; k.Durum = durum; k.Ilerleme = ilerleme; k.Not = not;
            if (durum == 1) bekleyen++;
            Guncelle();
        }
        internal void OnizlemeTikla(string id) => kisiler[id].OnizlemeTikla();
        internal void OnizlemeNot(string m) { NotAc(); not.Text = m; }
        internal void OnizlemeSurukle() => Surukle(true);
        internal void OnizlemeOkunuyor() { taraniyor++; Guncelle(); }
        internal void OnizlemeEkle(params string[] l) => Ekle(l);
        internal string OnizlemeDurum => durum.Text;
        internal string OnizlemeKisi(string id) => kisiler[id].DurumYazi;
        internal string OnizlemeSecili => string.Join(",", Secililer.Select(k => k.Id));
        internal Control OnizlemeKutu(string id) => kisiler[id];
        internal DosyaListesi OnizlemeDosyalar => dosyaListe;

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int pid);

        /// <summary>Tek Sem Paylaş penceresi: zaten açıksa dosyalar ona eklenir (sağ tıkta her dosya ayrı işlem olarak gelir).</summary>
        public static void Calistir(IEnumerable<string> yollar)
        {
            var liste = yollar.Where(y => !string.IsNullOrWhiteSpace(y)).ToList();
            var boru = "SemPaylasForm-" + Process.GetCurrentProcess().SessionId;
            bool yeni;
            using (var m = new Mutex(true, @"Local\SemPaylasForm", out yeni))
            {
                if (!yeni)
                {
                    try { AllowSetForegroundWindow(-1); } catch { }
                    for (int i = 0; i < 25; i++)
                    {
                        try
                        {
                            using (var c = new NamedPipeClientStream(".", boru, PipeDirection.Out))
                            {
                                c.Connect(400);
                                using (var w = new StreamWriter(c, new UTF8Encoding(false))) { foreach (var y in liste) w.WriteLine(y); w.WriteLine(""); }
                                return;
                            }
                        }
                        catch { Thread.Sleep(200); }
                    }
                    return;
                }
                var f = new PaylasForm(liste);
                new Thread(() =>
                {
                    while (true)
                    {
                        try
                        {
                            using (var sv = new NamedPipeServerStream(boru, PipeDirection.In, 1))
                            {
                                sv.WaitForConnection();
                                var gelen = new List<string>();
                                using (var r = new StreamReader(sv, new UTF8Encoding(false))) { string l; while ((l = r.ReadLine()) != null && l != "") gelen.Add(l); }
                                while (!f.IsHandleCreated) Thread.Sleep(50);
                                f.BeginInvoke((Action)(() =>
                                {
                                    if (f.bekleyen == 0) f.Ekle(gelen);
                                    else { f.sonradan.AddRange(gelen); }
                                    if (f.WindowState == FormWindowState.Minimized) f.WindowState = FormWindowState.Normal;
                                    f.Activate();
                                }));
                            }
                        }
                        catch { Thread.Sleep(200); }
                    }
                }) { IsBackground = true }.Start();
                Application.Run(f);
            }
        }
        readonly List<string> sonradan = new List<string>(); string sonradanNot = "";

        // ================================================================== denetimler

        /// <summary>Dosya yokken görünen kesik çizgili alan: sürükle ya da tıkla.</summary>
        class BirakmaAlani : OdakliDenetim
        {
            public bool Hedef; bool uzerinde;
            public BirakmaAlani() : base(AccessibleRole.PushButton) { Cursor = Cursors.Hand; AccessibleName = "Dosya seç"; }
            protected override void OnMouseEnter(EventArgs e) { uzerinde = true; Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { uzerinde = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnKeyDown(KeyEventArgs e) { if (e.KeyCode == Keys.Enter || e.KeyCode == Keys.Space) { e.Handled = true; OnClick(EventArgs.Empty); } base.OnKeyDown(e); }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g);
                var r = new RectangleF(1, 1, Width - 3, Height - 3); bool v = Hedef || uzerinde;
                using (var p = Tema.Yuvarlak(r, Tema.S(Olcu.KartYaricap)))
                {
                    if (v) using (var b = new SolidBrush(Hedef ? Renk.VurguZemin : Renk.YanMenu)) g.FillPath(b, p);
                    using (var pen = new Pen(Hedef ? Renk.Vurgu : Renk.AlanKenar, Tema.S(1.2f)) { DashPattern = new[] { 4f, 3f } }) g.DrawPath(pen, p);
                }
                if (OdakGorunur) Tema.OdakCiz(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.KartYaricap));
                var f = Tema.Yazi(Tema.Pt.Govde); string m = Hedef ? "Bırakın, listeye eklensin" : "Dosyaları buraya sürükleyin ya da", sec = Hedef ? "" : "seçin";
                float w1 = Tema.Olc(g, m, f), w2 = sec == "" ? 0 : Tema.Olc(g, sec, Tema.YaziKalin(Tema.Pt.Govde)), bosluk = sec == "" ? 0 : Tema.S(4), x = (Width - w1 - bosluk - w2 - Tema.S(30)) / 2f;
                Tema.Ikon(g, Ik.Dosya, new RectangleF(x, 0, Tema.S(20), Height), 20, Hedef ? Renk.Vurgu : Renk.Yazi2);
                Tema.YaziCiz(g, m, f, Renk.Yazi, new RectangleF(x + Tema.S(30), 0, w1 + Tema.S(4), Height));
                if (sec != "") Tema.YaziCiz(g, sec, Tema.YaziKalin(Tema.Pt.Govde), Renk.Vurgu, new RectangleF(x + Tema.S(30) + w1 + bosluk, 0, w2 + Tema.S(4), Height));
            }
        }

        /// <summary>Gönderilecek dosyalar: ad (ortadan kısalır), boyut, çıkar. Ok tuşlarıyla gezilir, Delete çıkarır.</summary>
        internal class DosyaListesi : OdakliDenetim
        {
            public static int SatirH => Tema.S(30);
            readonly List<Dosya> l; int uz = -1, sec; bool carpi;
            public event Action<Dosya> Cikar;
            bool kilitli; public bool Kilitli { get => kilitli; set { if (kilitli != value) { kilitli = value; Invalidate(); } } }
            readonly Ipucu ipucu = new Ipucu();
            public DosyaListesi(List<Dosya> l) : base(AccessibleRole.List) { this.l = l; AccessibleName = "Gönderilecek dosyalar"; BackColor = Renk.Yuzey; Disposed += (s, e) => ipucu.Dispose(); }
            public void Yenile() { sec = Math.Max(0, Math.Min(sec, l.Count - 1)); uz = -1; Height = Math.Max(1, l.Count * SatirH); Invalidate(); }
            RectangleF CarpiAlan(int i) => new RectangleF(Width - Tema.S(32), i * SatirH + Tema.S(3), Tema.S(24), SatirH - Tema.S(6));
            protected override void OnMouseMove(MouseEventArgs e)
            {
                int i = e.Y / SatirH; if (i >= l.Count) i = -1; bool c = i >= 0 && !kilitli && CarpiAlan(i).Contains(e.Location);
                if (i != uz) ipucu.SetToolTip(this, i < 0 ? "" : l[i].Yol);
                if (i != uz || c != carpi) { uz = i; carpi = c; Cursor = c ? Cursors.Hand : Cursors.Default; Invalidate(); }
                base.OnMouseMove(e);
            }
            protected override void OnMouseLeave(EventArgs e) { uz = -1; carpi = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseClick(MouseEventArgs e)
            {
                int i = e.Y / SatirH; if (i < 0 || i >= l.Count) return;
                sec = i; Invalidate();
                if (e.Button == MouseButtons.Left && !kilitli && CarpiAlan(i).Contains(e.Location)) Cikar?.Invoke(l[i]);
            }
            protected override bool IsInputKey(Keys k) => k == Keys.Up && sec > 0 || k == Keys.Down && sec < l.Count - 1 || base.IsInputKey(k);
            protected override void OnKeyDown(KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Down || e.KeyCode == Keys.Up)
                {
                    sec = Math.Max(0, Math.Min(l.Count - 1, sec + (e.KeyCode == Keys.Down ? 1 : -1))); e.Handled = true; Invalidate();
                    if (Parent is ScrollableControl p) { int ust = -p.AutoScrollPosition.Y, y = sec * SatirH; if (y < ust) p.AutoScrollPosition = new Point(0, y); else if (y + SatirH > ust + p.ClientSize.Height) p.AutoScrollPosition = new Point(0, y + SatirH - p.ClientSize.Height); }
                }
                else if (e.KeyCode == Keys.Delete && !kilitli && sec < l.Count) { e.Handled = true; Cikar?.Invoke(l[sec]); }
                base.OnKeyDown(e);
            }
            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g); g.Clear(BackColor);
                var f = Tema.Yazi(Tema.Pt.Govde); var fs = Tema.Yazi(Tema.Pt.Govde);
                for (int i = Math.Max(0, e.ClipRectangle.Top / SatirH); i < l.Count && i * SatirH < e.ClipRectangle.Bottom; i++)
                {
                    var d = l[i]; float y = i * SatirH; var r = new RectangleF(0, y, Width - Tema.S(2), SatirH);
                    if (i == uz && !kilitli) Tema.Doldur(g, r, Tema.S(Olcu.Yaricap), Renk.Hover);
                    if (i == sec && OdakGorunur) Tema.OdakCiz(g, r, Tema.S(Olcu.Yaricap));
                    bool sorun = d.Yok || d.Boyut > EnBuyuk; string b = d.Yok ? "Bulunamadı" : Boyut(d.Boyut); float bw = Tema.Olc(g, b, fs);
                    Tema.Ikon(g, Ik.Dosya, new RectangleF(Tema.S(9), y, Tema.S(16), SatirH), 16, sorun ? Renk.TuruncuKoyu : Renk.Vurgu);
                    float x = Tema.S(34), sag = Width - Tema.S(38) - bw;
                    Tema.YaziCiz(g, Tema.OrtadanKisalt(g, d.Ad, f, sag - x - Tema.S(12), 14), f, Renk.Yazi, new RectangleF(x, y, sag - x, SatirH));
                    Tema.YaziCiz(g, b, fs, d.Yok ? Renk.HataKoyu : sorun ? Renk.TuruncuKoyu : Renk.Yazi2, new RectangleF(sag, y, bw + Tema.S(2), SatirH));
                    if (kilitli) continue;
                    var c = CarpiAlan(i); if (i == uz && carpi) Tema.Doldur(g, c, Tema.S(4), Renk.Basili);
                    Tema.Ikon(g, Ik.Kapat, c, 13, Renk.Yazi2);
                }
            }
        }

        /// <summary>Kişi kutusu: simge, ad, altında oda ya da durum. Seçilince açık mavi zemin, belirgin kenar ve tik; gönderirken altta ince çubuk.</summary>
        class KisiKutusu : OdakliDenetim
        {
            public readonly string Id, Ad, Alt, Simge; public readonly bool Telefon;
            bool secili, uzerinde, basili;
            public bool Secili { get => secili; set { if (secili != value) { secili = value; Invalidate(); AccessibilityNotifyClients(AccessibleEvents.StateChange, -1); } } }
            public int Durum; // 0 boş, 1 gidiyor, 2 tamam, 3 olmadı
            public float Ilerleme; public string Not = ""; public bool YalnizNot;
            readonly Ipucu ipucu = new Ipucu();

            public KisiKutusu(string id, string ad, string grupYaModel, string simge, string tur, string grupAd) : base(AccessibleRole.CheckButton)
            {
                Id = id; Ad = ad; AccessibleName = ad; Cursor = Cursors.Hand; Telefon = tur == "telefon" || tur == "diger";
                Simge = Telefon ? Ik.Telefon : simge != "" ? simge : Ik.Ekran;
                Alt = tur == "telefon" ? "Telefon" + (grupYaModel != "" ? ", " + grupYaModel : "") : tur == "diger" ? (grupYaModel != "" ? grupYaModel : "LocalSend cihazı")
                    : tur == "yonetici" ? "Yönetici" : grupAd != "" ? grupAd : Yonetici.Gruplar.Ad(grupYaModel == "" ? Yonetici.Gruplar.Varsayilan : grupYaModel);
                Disposed += (s, e) => ipucu.Dispose();
            }

            /// <summary>Hizmetin hata metninden kutuya sığan kısa neden; tamamı alttaki satırda okunur.</summary>
            static string KisaNeden(string n)
            {
                foreach (var (ara, yaz) in new[] { ("eddedildi", "Reddetti"), ("Cevap verilmedi", "Yanıt vermedi"), ("açık oturum yok", "Başında kimse yok"), ("paylaşım kapalı", "Paylaşımı kapalı"), ("artık görünmüyor", "Görünmüyor"),
                    ("Bağlantı koptu", "Bağlantı koptu"), ("meşgul", "Meşgul"), ("PIN", "PIN açık"), ("iptal", "İptal etti"), ("çok büyük", "Dosya çok büyük"), ("kaydedilemedi", "Kaydedilemedi"), ("izniniz yok", "Dosya izni yok") })
                    if (n.IndexOf(ara, StringComparison.OrdinalIgnoreCase) >= 0) return yaz;
                return n.StartsWith("Gönderilemedi") ? "Ulaşılamadı" : "Gönderilemedi";
            }

            public string DurumYazi => Durum == 2 ? (YalnizNot ? "İletildi" : "Gönderildi") : Durum == 3 ? KisaNeden(Not ?? "") : Durum == 1 ? (Ilerleme > 0.01f ? "Gönderiliyor, %" + (int)Math.Round(Ilerleme * 100) : Ilerleme > 0 || YalnizNot ? "Gönderiliyor…" : "Onay bekleniyor…") : Alt;

            protected override AccessibleObject CreateAccessibilityInstance() => new Erisim(this);
            class Erisim : ControlAccessibleObject
            {
                readonly KisiKutusu k; public Erisim(KisiKutusu k) : base(k) { this.k = k; }
                public override AccessibleStates State => base.State | (k.secili ? AccessibleStates.Checked : 0);
                public override string Description => k.DurumYazi;
            }

            protected override void OnMouseEnter(EventArgs e) { uzerinde = true; ipucu.SetToolTip(this, Ad + "\n" + (Durum == 3 && Not != "" ? Not : DurumYazi)); Invalidate(); base.OnMouseEnter(e); }
            protected override void OnMouseLeave(EventArgs e) { uzerinde = basili = false; Invalidate(); base.OnMouseLeave(e); }
            protected override void OnMouseDown(MouseEventArgs e) { basili = e.Button == MouseButtons.Left; Invalidate(); base.OnMouseDown(e); }
            protected override void OnMouseUp(MouseEventArgs e) { basili = false; Invalidate(); base.OnMouseUp(e); }
            protected override bool IsInputKey(Keys k) => k == Keys.Up || k == Keys.Down || k == Keys.Left || k == Keys.Right || base.IsInputKey(k);
            protected override void OnKeyDown(KeyEventArgs e)
            {
                int adim = e.KeyCode == Keys.Right ? 1 : e.KeyCode == Keys.Left ? -1 : e.KeyCode == Keys.Down ? 2 : e.KeyCode == Keys.Up ? -2 : 0;
                if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { e.Handled = true; OnClick(EventArgs.Empty); }
                else if (adim != 0 && Parent != null) { e.Handled = true; int i = Parent.Controls.GetChildIndex(this) + adim; if (i >= 0 && i < Parent.Controls.Count) Parent.Controls[i].Focus(); }
                base.OnKeyDown(e);
            }
            public void OnizlemeTikla() => OnClick(EventArgs.Empty);

            protected override void OnPaint(PaintEventArgs e)
            {
                var g = e.Graphics; Tema.Kaliteli(g);
                bool v = secili; float k = v ? Tema.S(1.5f) : 1f;
                var r = new RectangleF(k / 2, k / 2, Width - k - .5f, Height - k - .5f);
                using (var p = Tema.Yuvarlak(r, Tema.S(Olcu.KartYaricap)))
                {
                    using (var b = new SolidBrush(v ? Renk.VurguZemin : basili ? Renk.Basili : uzerinde ? Renk.Hover : Renk.Yuzey)) g.FillPath(b, p);
                    using (var pen = new Pen(v ? Renk.Vurgu : Renk.CizgiKoyu, k)) g.DrawPath(pen, p);
                    if (Durum == 1 && Ilerleme > 0.01f)
                    {
                        var eski = g.Clip; g.SetClip(p, CombineMode.Intersect);
                        using (var b = new SolidBrush(Renk.Mavi)) g.FillRectangle(b, 0, Height - Tema.S(4), Width * Math.Min(1, Ilerleme), Tema.S(4));
                        g.Clip = eski;
                    }
                }
                if (OdakGorunur) Tema.OdakCiz(g, new RectangleF(0, 0, Width, Height), Tema.S(Olcu.KartYaricap));
                Tema.Ikon(g, Simge, new RectangleF(Tema.S(11), 0, Tema.S(16), Height), 16, v ? Renk.Vurgu : Renk.Yazi2);
                bool isaret = v || Durum >= 2; float x = Tema.S(35), w = Width - x - Tema.S(isaret ? 32 : 10);
                if (isaret) Tema.Ikon(g, Durum == 3 ? Ik.HataDaire : Durum == 2 ? Ik.TikDaire : Ik.Tik, new RectangleF(Width - Tema.S(28), 0, Tema.S(18), Height), 16, Durum == 3 ? Renk.Hata : Durum == 2 ? Renk.Yesil : Renk.Vurgu, Durum >= 2 ? 1.6f : 2.2f);
                var f = v ? Tema.YaziKalin(Tema.Pt.Govde) : Tema.Yazi(Tema.Pt.Govde);
                if (Durum == 0 && Tema.Olc(g, Ad, f) > w)
                {
                    // Uzun ad: oda yerine adın tamamı iki satırda
                    var f2 = v ? Tema.YaziKalin(Tema.Pt.Ikincil) : Tema.Yazi(Tema.Pt.Ikincil); int h = Math.Min(Height - Tema.S(8), Tema.OlcYukseklik(g, Ad, f2, (int)w));
                    Tema.YaziCiz(g, Ad, f2, Renk.Yazi, new RectangleF(x, (Height - h) / 2f, w, h), StringAlignment.Near, StringAlignment.Near, false);
                    return;
                }
                Tema.YaziCiz(g, Ad, f, Renk.Yazi, new RectangleF(x, Tema.S(3), w, Tema.S(19)));
                Tema.YaziCiz(g, DurumYazi, Tema.Yazi(Tema.Pt.Ikincil), Durum == 3 ? Renk.HataKoyu : Durum == 2 ? Renk.YesilKoyu : Durum == 1 ? Renk.Vurgu : Renk.Yazi2, new RectangleF(x, Tema.S(21), w, Tema.S(17)));
            }
        }
    }
}
