using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using Sem.Arayuz;

namespace Sem.Yonetici
{
    public partial class AnaForm
    {
        /// <summary>Sağdaki denetçi panelini seçime göre doldurur (B00). Düğmeler yalnız seçim ya da durum değişince yeniden kurulur.</summary>
        void DenetciGuncelle()
        {
            if (denetci == null || !ayarlar.Liste) return;
            var secili = kartlar.Values.Where(k => k.Secili).Select(k => k.Pc).OrderBy(p => p.Baslik, StringComparer.CurrentCultureIgnoreCase).ToList();
            var ic = new DenetciIcerik { TutUyarisi = TutUyarisi };
            string sure = string.Join(",", surenIslemler.OrderBy(x => x));
            if (secili.Count == 0)
            {
                List<Pc> tum; lock (pcKilit) tum = pcler.ToList();
                int acik = tum.Count(p => p.Acik);
                ic.Baslik = "Bilgisayar seçin";
                ic.Aciklama = "Listeden bir bilgisayara tıklayın. Ctrl ile birden çok, Shift ile aralık seçilir.";
                ic.Bilgiler.Add(("Açık", acik + " / " + tum.Count, null));
                ic.Bilgiler.Add(("Kapanış", bugunKapanma, null));
                if (ToplantiAcik) ic.Bilgiler.Add(("Toplantı", ToplantiSaati + "'e kadar", (Color?)Renk.Turuncu));
                if (ayarlar.Duyurular) ic.Birincil = ("Duyuru", Ik.Megafon, () => Guvenli(() => { var h = AcikHedefler(); if (h.Count == 0 && Atlananlar(h).Count == 0) Tost("Açık bilgisayar yok."); else DuyuruGonder(h); }));
                ic.Ikincil = ("Tümünü seç", Ik.HepsiniSec, TumunuSec);
                ic.Imza = "bos|" + ayarlar.Duyurular;
            }
            else if (secili.Count == 1)
            {
                var p = secili[0]; var d = p.SonDurum;
                ic.Tek = p; ic.OnizlemeAlani = true;
                ic.Baslik = p.Baslik; ic.Nokta = PcBilgi.Nokta(p);
                if (p.Acik)
                {
                    ic.Bilgiler.Add(("Durum", "Açık" + (PcBilgi.AcikSure(p, false) is var su && su != "" && su != "—" ? " · " + su : ""), null));
                    var k = d?["kapanma"] ?? "";
                    ic.Bilgiler.Add(("Kapanış", k == "" ? "Plan yok" : "Bugün " + k, null));
                }
                else ic.Bilgiler.Add(("Durum", PcBilgi.SifreHata(p) ? "Şifre uyuşmuyor" : PcBilgi.KapaliYazi(p) == "Kapalı" ? "Kapalı" : "Kapalı · " + PcBilgi.KapaliYazi(p), PcBilgi.SifreHata(p) ? (Color?)Renk.Turuncu : null));
                ic.Bilgiler.Add(("IP", p.Ip + (PcBilgi.BuBilgisayar(p) ? " · bu bilgisayar" : ""), null));
                if (p.Acik && d != null) ic.Bilgiler.Add(("Yazıcı", PcKart.Yazici(d["yazicilar"]), null));
                if (p.Acik) { var sg = PcBilgi.Saglik(p); ic.Bilgiler.Add(("Sağlık", sg == "" ? "Sorun yok" : sg, sg == "" ? null : (Color?)Renk.Turuncu)); }
                if (p.GorunenAd != "" && p.GorunenAd != p.Ad) ic.Bilgiler.Add(("Ad", p.Ad, null));
                if (p.Acik)
                {
                    if (ayarlar.Onizleme) ic.Birincil = ("Ekranı gör", Ik.Goz, () => Guvenli(() => EkranGoster(p)));
                    else ic.Birincil = ("Bilgiler", Ik.Bilgi, () => Guvenli(() => Bilgiler(p)));
                    if (ayarlar.Duyurular) ic.Ikincil = ("Duyuru", Ik.Megafon, () => Guvenli(() => { var h = Hedefler(); if (h != null) DuyuruGonder(h); }));
                    else ic.Ikincil = ("Kilitle", Ik.Kilit, () => Guvenli(Kilitle));
                }
                else
                {
                    ic.Birincil = ("Uyandır", Ik.Gunes, () => Guvenli(Uyandir));
                    ic.Ikincil = ("Düzenle", Ik.Duzenle, () => Guvenli(() => Duzenle(p)));
                }
                ic.Imza = "tek|" + p.Ad + "|" + p.Acik + "|" + ayarlar.Onizleme + ayarlar.Duyurular + ayarlar.Dosya + "|" + sure;
            }
            else
            {
                int acik = secili.Count(p => p.Acik);
                ic.Baslik = secili.Count + " bilgisayar seçili";
                ic.Aciklama = acik == secili.Count ? "Hepsi açık." : acik == 0 ? "Hepsi kapalı." : acik + " açık, " + (secili.Count - acik) + " kapalı. İşlemler açık olanlara gider.";
                ic.Liste = secili;
                if (ayarlar.Duyurular) ic.Birincil = ("Duyuru", Ik.Megafon, () => Guvenli(() => { var h = Hedefler(); if (h != null) DuyuruGonder(h); }));
                ic.Ikincil = ("Seçimi kaldır", Ik.Kapat, () => { secimDegisiyor = true; try { foreach (var k in kartlar.Values) k.Secili = false; } finally { secimDegisiyor = false; } SecimGuncelle(); });
                ic.Imza = "cok|" + string.Join(",", secili.Select(p => p.Ad + p.Acik)) + "|" + ayarlar.Duyurular + ayarlar.Dosya + "|" + sure;
            }
            if (secili.Count > 0)
                foreach (var (metin, ikon, is_, renk, tut) in IslemListesi(false))
                {
                    if (is_ == null) { ic.Islemler.Add(("Diğer işlemler", Ik.Daha, () => DigerMenu().ImlecteGoster(this), "", false, false)); continue; }
                    if (surenIslemler.Contains(metin)) { ic.Islemler.Add((metin, ikon, () => Tost(metin + " gönderiliyor, cevap bekleniyor…"), "gönderiliyor", false, false)); continue; }
                    var a = is_;
                    ic.Islemler.Add((metin, ikon, () => Guvenli(a), tut ? "basılı tut" : "", renk == Renk.Hata, tut));
                }
            denetci.Kur(ic);
        }
    }
}
