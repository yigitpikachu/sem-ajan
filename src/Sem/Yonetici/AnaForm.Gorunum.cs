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
                if (tum.Count == 0) { ic.Baslik = "Henüz bilgisayar yok"; ic.Aciklama = "Aynı ağdaki bilgisayarlar bulununca listede görünür."; ic.Imza = "hicyok"; }
                else {
                ic.Baslik = "Bilgisayar seçin";
                ic.Aciklama = "Listeden bir bilgisayara tıklayın. Ctrl ile birden çok, Shift ile aralık seçilir.";
                ic.Bilgiler.Add(("Açık", acik + " / " + tum.Count, null));
                ic.Bilgiler.Add(("Kapanış", bugunKapanma, null));
                if (ayarlar.Duyurular) ic.Birincil = ("Herkese duyuru", Ik.Megafon, () => Guvenli(() => { var h = AcikHedefler(); if (h.Count == 0 && Atlananlar(h).Count == 0) Tost("Açık bilgisayar yok."); else DuyuruGonder(h); }));
                ic.Ikincil = ("Tümünü seç", Ik.HepsiniSec, TumunuSec);
                ic.Imza = "bos|" + ayarlar.Duyurular;
                }
            }
            else if (secili.Count == 1)
            {
                var p = secili[0]; var d = p.SonDurum;
                ic.Tek = p; ic.OnizlemeAlani = true;
                ic.Baslik = p.Baslik;
                if (p.Acik)
                {
                    ic.Durum = "Açık" + (PcBilgi.AcikSure(p, false) is var su && su != "" && su != "—" ? ", " + su : "") + (PcBilgi.BuBilgisayar(p) ? " · bu bilgisayar" : "");
                    ic.DurumRenk = Renk.YesilKoyu;
                    var k = d?["kapanma"] ?? "";
                    ic.Bilgiler.Add(("Kapanış", k == "" ? "Plan yok" : "Bugün " + k, null));
                }
                else if (PcBilgi.SifreHata(p))
                {
                    ic.Durum = "Açık, yönetici şifresi farklı"; ic.DurumRenk = Renk.TuruncuKoyu;
                    ic.Aciklama = "Bu bilgisayar başka bir yönetici şifresiyle kurulmuş. Yönetmek için o bilgisayarda Sem Ajan'ı aynı şifreyle yeniden kurun.";
                }
                else ic.Durum = PcBilgi.IlkTarama ? "Kontrol ediliyor…" : PcBilgi.SonGorulme(p) == "" ? "Kapalı" : "Kapalı, son görülme " + PcBilgi.SonGorulme(p);
                if (p.Acik && d != null) ic.Bilgiler.Add(("Yazıcı", PcKart.Yazici(d["yazicilar"]), null));
                if (p.Acik) { var sg = PcBilgi.Saglik(p); ic.Bilgiler.Add(("Sağlık", sg == "" ? "Sorun yok" : sg, sg == "" ? null : (Color?)Renk.Turuncu)); }
                ic.Bilgiler.Add(("IP adresi", p.Ip, null));
                if (p.GorunenAd != "" && p.GorunenAd != p.Ad) ic.Bilgiler.Add(("Ağdaki adı", p.Ad, null));
                if (p.Acik)
                {
                    if (ayarlar.Onizleme) ic.Birincil = ("Ekranı gör", Ik.Goz, () => Guvenli(() => EkranGoster(p)));
                    else ic.Birincil = ("Bilgiler", Ik.Bilgi, () => Guvenli(() => Bilgiler(p)));
                    if (ayarlar.Duyurular) ic.Ikincil = ("Duyuru", Ik.Megafon, () => Guvenli(() => { var h = Hedefler(); if (h != null) DuyuruGonder(h); }));
                    if (ayarlar.Dosya) ic.Ucuncul = ("Dosya gönder", Ik.Gonder, () => Guvenli(() => DosyaGonder(null)));
                }
                else
                {
                    if (PcBilgi.SifreHata(p)) ic.OnizlemeAlani = false; // bilgisayar açık: uyandırılmaz, görüntüsü alınamaz
                    else ic.Birincil = ("Uyandır", Ik.Gunes, () => Guvenli(Uyandir));
                    ic.Ikincil = ("Düzenle", Ik.Duzenle, () => Guvenli(() => Duzenle(p)));
                }
                ic.Imza = "tek|" + p.Ad + "|" + p.Acik + "|" + PcBilgi.SifreHata(p) + "|" + ayarlar.Onizleme + ayarlar.Duyurular + ayarlar.Dosya + "|" + sure;
            }
            else
            {
                int acik = secili.Count(p => p.Acik);
                ic.Baslik = secili.Count + " bilgisayar seçili";
                ic.Aciklama = acik == secili.Count ? "Hepsi açık." : acik == 0 ? "Hepsi kapalı." : acik + " açık, " + (secili.Count - acik) + " kapalı. İşlemler açık olanlara gider.";
                ic.Liste = secili;
                if (ayarlar.Duyurular) ic.Birincil = ("Duyuru", Ik.Megafon, () => Guvenli(() => { var h = Hedefler(); if (h != null) DuyuruGonder(h); }));
                if (ayarlar.Dosya && acik > 0) ic.Ucuncul = ("Dosya gönder", Ik.Gonder, () => Guvenli(() => DosyaGonder(null)));
                if (acik == 0) { ic.Birincil = ("Uyandır", Ik.Gunes, () => Guvenli(Uyandir)); }
                ic.Ikincil = ("Seçimi kaldır", "", SecimiKaldir);
                ic.Imza = "cok|" + string.Join(",", secili.Select(p => p.Ad + p.Acik)) + "|" + ayarlar.Duyurular + ayarlar.Dosya + "|" + sure;
            }
            if (secili.Count > 0)
                foreach (var (metin, ikon, is_, renk, tut) in IslemListesi(false))
                {
                    if (metin == "Dosya gönder") continue;                                    // yukarıda düğmesi var
                    if (is_ != null && !secili.Any(p => p.Acik)) continue;                     // hepsi kapalı: bu işlemler yapılamaz
                    if (metin == "Dosyalar" && secili.Count > 1) continue;                     // tek bilgisayarda çalışır
                    if (is_ == null) { ic.Islemler.Add(("Diğer işlemler", Ik.Daha, () => DigerMenu().ImlecteGoster(this), "", false, false)); continue; }
                    if (surenIslemler.Contains(metin)) { ic.Islemler.Add((metin, ikon, () => Tost(metin + " gönderiliyor, cevap bekleniyor…"), "gönderiliyor", false, false)); continue; }
                    var a = is_;
                    ic.Islemler.Add((metin == "Dosyalar" ? "Dosyalarına gözat" : metin, ikon, () => Guvenli(a), tut ? "basılı tutun" : "", renk == Renk.Hata, tut));
                }
            denetci.Kur(ic);
        }
    }
}
