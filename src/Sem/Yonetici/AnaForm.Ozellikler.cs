using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Sem.Ajan;
using Sem.Arayuz;
using Sem.Ortak;
using MK = Sem.Arayuz.MesajKutusu;

namespace Sem.Yonetici
{
    /// <summary>Ek özellikler (panel): yazıcı kuyruğu, toplantı modu, bekleyen/tekrarlayan duyurular, sabah kartı, akşam bakımı, gece yedeği.</summary>
    public partial class AnaForm
    {
        static readonly CultureInfo Tr = new CultureInfo("tr-TR");

        // ------------------------------------------------------------------ Yazıcı: tüm bilgisayarlarda kuyruğu temizle
        void KuyruklariTemizle()
        {
            if (!Yetki()) return;
            var h = AcikHedefler(true);
            if (h.Count == 0) { Tost("Açık bilgisayar yok."); return; }
            if (MK.Sor(this, "Yazıcı kuyruğunu temizle", h.Count + " açık bilgisayarda yazdırma kuyruğundaki takılı işler silinir ve yazdırma hizmeti yeniden başlatılır. Basılmayı bekleyen belgeler de silinir.", "Temizle") != true) return;
            if (!SurenIslem("Kuyruk")) return;
            Uygula("Yazıcı kuyruğunu temizle", h, p => new Mesaj("YAZICI_ONAR"), 15000, bitti: () => SurenBitti("Kuyruk"));
        }

        // ------------------------------------------------------------------ Toplantı / etkinlik modu
        // Tek anahtar ve bitiş saati: bütün bilgisayarlarda otomatik kapanma, gelen dosya kartları ve duyurular bekler;
        // bitiş saatinde bilgisayarlar kendiliğinden normale döner. O an kapalı olanlara açılınca uygulanır.
        Buton toplantiBtn;

        DateTime? ToplantiBitisi { get { DateTime b; return ayarlar.ToplantiBitis != "" && DateTime.TryParse(ayarlar.ToplantiBitis, null, DateTimeStyles.RoundtripKind, out b) ? b : (DateTime?)null; } }
        bool ToplantiAcik => ToplantiBitisi is DateTime b && b > DateTime.Now;
        string ToplantiSaati => ToplantiBitisi?.ToString("HH:mm") ?? "";

        void ToplantiDugmesiKur(Control bas)
        {
            toplantiBtn = new Buton("Toplantı modu", Ik.Duraklat, ButonTuru.Sade) { Anchor = AnchorStyles.Top | AnchorStyles.Right };
            toplantiBtn.Click += (s, e) => Guvenli(ToplantiDegistir);
            islemIpucu.SetToolTip(toplantiBtn, "Otomatik kapanma, duyurular ve gelen dosya kartları bitiş saatine kadar bekler");
            bas.Controls.Add(toplantiBtn);
            ToplantiGoster();
        }

        void ToplantiGoster()
        {
            if (toplantiBtn == null) return;
            bool a = ToplantiAcik;
            toplantiBtn.Text = a ? "Toplantı · " + ToplantiSaati + "'e kadar" : "Toplantı modu";
            toplantiBtn.Tur = a ? ButonTuru.Birincil : ButonTuru.Sade;
            toplantiBtn.BoyutAyarla(); toplantiBtn.Invalidate();
            UstDugmeleriDiz();
        }

        void ToplantiDegistir()
        {
            if (!Yetki()) return;
            if (ToplantiAcik)
            {
                if (MK.Sor(this, "Toplantı modunu bitir", "Toplantı modu " + ToplantiSaati + "'e kadar açık. Şimdi bitirilsin mi? Bekleyen duyurular ve dosya bildirimleri ekranlara gelir, otomatik kapanma normale döner.", "Bitir") != true) return;
                ToplantiAyarla(null);
                return;
            }
            var simdi = DateTime.Now;
            int s = MK.Secim(this, "Toplantı / etkinlik modu",
                "Seçilen saate kadar bütün bilgisayarlarda otomatik kapanma bekler, duyurular ve gelen dosya kartları ekrana gelmez (dosyalar Sem Dosyalar'a konur, sonra tek bildirim çıkar). Saat dolunca kendiliğinden biter.",
                ("1 saat", simdi.AddHours(1).ToString("HH:mm") + "'e kadar", Ik.Saat),
                ("2 saat", simdi.AddHours(2).ToString("HH:mm") + "'e kadar", Ik.Saat),
                ("3 saat", simdi.AddHours(3).ToString("HH:mm") + "'e kadar", Ik.Saat),
                ("Saat yaz…", "Bitiş saatini kendiniz girin", Ik.Takvim));
            if (s < 0) return;
            DateTime bitis;
            if (s < 3) bitis = simdi.AddHours(s + 1);
            else
            {
                var t = Diyalog.Metin(this, "Toplantı bitiş saati", "Bitiş saati (ör. 17:30). Bugün içinde olmalı.", simdi.AddHours(2).ToString("HH:mm"));
                TimeSpan ts;
                if (t == null) return;
                if (!TimeSpan.TryParse(t.Trim().Replace('.', ':'), out ts) || simdi.Date + ts <= simdi.AddMinutes(5)) { MK.Bilgi(this, "Geçersiz saat", "Şu andan en az 5 dakika sonrası için bugün içinde bir saat yazın (ör. 17:30).", true); return; }
                bitis = simdi.Date + ts;
            }
            ToplantiAyarla(bitis);
        }

        /// <summary>Toplantı modunu açar (bitis) ya da kapatır (null); açık bilgisayarlara hemen, kapalılara açılınca gönderilir.</summary>
        void ToplantiAyarla(DateTime? bitis)
        {
            ayarlar.ToplantiBitis = bitis?.ToString("o") ?? ""; ayarlar.Yaz();
            ToplantiGoster(); ListeyiCiz();
            var h = AcikHedefler(true);
            var deger = ayarlar.ToplantiBitis;
            Kaydet(bitis != null ? "Toplantı modu açıldı: " + bitis.Value.ToString("HH:mm") + "'e kadar" : "Toplantı modu kapatıldı", 1);
            if (h.Count == 0) { Tost("Açık bilgisayar yok; bilgisayarlar açılınca uygulanacak."); return; }
            Uygula(bitis != null ? "Toplantı modu (" + bitis.Value.ToString("HH:mm") + "'e kadar)" : "Toplantı modu kapatıldı", h, p => new Mesaj("TOPLANTI") { ["bitis"] = deger });
        }

        /// <summary>Yenile'de her açık bilgisayar için (iş parçacığında): toplantı modu ve bekleyen duyurular eşitlenir.</summary>
        void EkDurumIsle(Pc p, Mesaj d)
        {
            if (d.Alan.ContainsKey("ek"))
            {
                // Toplantı modu: panelin istediği ile bilgisayardaki farklıysa gönderilir (açılan ya da erken kapatılan)
                var istenen = ToplantiAcik ? ayarlar.ToplantiBitis : "";
                var bilgisayarda = d["toplanti"];
                bool farkli = istenen == "" ? bilgisayarda != "" : !(DateTime.TryParse(bilgisayarda, null, DateTimeStyles.RoundtripKind, out var bb) && Math.Abs((bb - ToplantiBitisi.Value).TotalSeconds) < 2);
                if (farkli)
                    try { var c = Baglanti.Gonder(p.Ip, new Mesaj("TOPLANTI") { ["bitis"] = istenen }, 4000); if (c.Tamam) Kaydet(p.Baslik + ": " + c["aciklama"], 1); } catch { }
            }
            try { BekleyenDuyurulariGonder(p, d); } catch { }
        }

        /// <summary>Dakikada bir: toplantı bitişi, sabah kartı, akşam bakımı, tekrarlayan duyurular, gece yedeği. Hafif: yalnız saat karşılaştırır.</summary>
        System.Windows.Forms.Timer ozZaman;
        void OzellikZamaniKur()
        {
            ozZaman = new System.Windows.Forms.Timer { Interval = 60 * 1000 };
            ozZaman.Tick += (s, e) => Guvenli(OzellikTik);
            ozZaman.Start();
        }

        void OzellikTik()
        {
            var simdi = DateTime.Now;
            if (ayarlar.ToplantiBitis != "" && !ToplantiAcik)
            {
                ayarlar.ToplantiBitis = ""; ayarlar.Yaz();
                Kaydet("Toplantı modu bitti, bilgisayarlar normale döndü", 1);
                Tost("Toplantı modu bitti.");
                ToplantiGoster(); ListeyiCiz();
            }
            try { SabahKartiZamani(simdi); } catch (Exception ex) { PanelKaydi("sabah kartı: " + ex.Message); }
            try { BakimZamani(simdi); } catch (Exception ex) { PanelKaydi("akşam bakımı: " + ex.Message); }
            try { TekrarlayanDuyurular(simdi); } catch (Exception ex) { PanelKaydi("tekrarlayan duyuru: " + ex.Message); }
            try { YedekZamani(simdi); } catch (Exception ex) { PanelKaydi("gece yedeği: " + ex.Message); }
        }

        // Sonraki adımlarda doldurulur
        void SabahKarti(bool elle) { }
        void SabahKartiZamani(DateTime simdi) { }
        void BakimZamani(DateTime simdi) { }
        void TekrarlayanDuyurular(DateTime simdi) { }
        void YedekZamani(DateTime simdi) { }
        void BekleyenDuyurulariGonder(Pc p, Mesaj d) { }
    }
}
