using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Sem.Ortak;

namespace Sem.Yonetici
{
    /// <summary>
    /// Arka plan işlerinin (kurulum, kaldırma, yazıcı…) takibi. Bilgisayar komuta "is" kimliğiyle "başladı" der;
    /// sonucu DURUM'un "isler" alanından okunur. Biten işler bir kez Etkinlik'e yazılır (panel kapalıyken bitenler dahil),
    /// aynı komutla başlayan işlerin hepsi bitince tek bildirim çıkar ("Kur: 3/3 bitti").
    /// </summary>
    public partial class AnaForm
    {
        class IsGrubu
        {
            public string Islem;
            public int Toplam = -1, Biten, Hatali;          // Toplam: gönderim bitince belli olur
            public readonly List<string> Hatalar = new List<string>();
            public bool Bildirildi;
            public Action<string> PcBitti;                    // işi hatasız biten bilgisayarın adı
        }

        class TakipKaydi { public IsGrubu Grup; public string Pc; public DateTime Kayit = DateTime.Now; }

        readonly Dictionary<string, TakipKaydi> takip = new Dictionary<string, TakipKaydi>(StringComparer.OrdinalIgnoreCase); // "pc|is"
        readonly object isKilit = new object();
        List<string> gorulenSira;
        HashSet<string> gorulen;
        bool gorulenDegisti;

        static string GorulenDosya => Path.Combine(Depo.Klasor, "isler_gorulen.txt");

        void GorulenYukle()
        {
            if (gorulen != null) return;
            gorulenSira = Depo.GuvenliOku(GorulenDosya).Where(x => x.Trim() != "").ToList();
            gorulen = new HashSet<string>(gorulenSira, StringComparer.OrdinalIgnoreCase);
        }

        /// <summary>Yenile sonunda çağrılır: görülen işler değiştiyse diske yazılır (en çok 400 kayıt).</summary>
        void GorulenKaydet()
        {
            List<string> l;
            lock (isKilit)
            {
                if (!gorulenDegisti || gorulenSira == null) return;
                gorulenDegisti = false;
                if (gorulenSira.Count > 400) { gorulenSira.RemoveRange(0, gorulenSira.Count - 400); gorulen = new HashSet<string>(gorulenSira, StringComparer.OrdinalIgnoreCase); }
                l = gorulenSira.ToList();
            }
            try { Depo.GuvenliYaz(GorulenDosya, l); } catch { }
        }

        void IsTakibeAl(IsGrubu g, Pc p, string isId)
        {
            lock (isKilit)
            {
                GorulenYukle();
                // Çok kısa iş, cevap gelmeden önceki taramada bitmiş görünmüş olabilir
                if (gorulen.Contains(p.Ad + "|" + isId)) g.Biten++;
                else takip[p.Ad + "|" + isId] = new TakipKaydi { Grup = g, Pc = p.Baslik };
            }
        }

        /// <summary>Gönderim bitti: kaç iş başladığı belli. Hepsi o arada bittiyse bildirim hemen çıkar.</summary>
        void IsGrubuHazir(IsGrubu g, int toplam)
        {
            bool bitti;
            lock (isKilit) { g.Toplam = toplam; bitti = toplam > 0 && g.Biten + g.Hatali >= toplam && !g.Bildirildi; if (bitti) g.Bildirildi = true; }
            if (bitti) GrupBildir(g);
        }

        void GrupBildir(IsGrubu g)
        {
            var metin = g.Islem + ": " + g.Biten + "/" + g.Toplam + " bitti" + (g.Hatali > 0 ? ", " + g.Hatali + " hata (" + string.Join(", ", g.Hatalar) + ")" : "");
            Kaydet(metin, g.Hatali > 0 ? 2 : 1);
            Tost(metin + (g.Hatali > 0 ? ". Ayrıntı için tıklayın." : ""));
        }

        /// <summary>DURUM'daki iş listesini işler (Yenile'nin iş parçacığında). Satır: id \t ad \t durum \t sonuç \t zaman</summary>
        void IslerIsle(Pc p, string isler)
        {
            var simdi = DateTime.Now;
            var mevcut = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var bildir = new List<IsGrubu>();
            var kayitlar = new List<(string Metin, int Tur)>();
            lock (isKilit)
            {
                GorulenYukle();
                foreach (var satir in (isler ?? "").Split('\n'))
                {
                    var a = satir.Split('\t');
                    if (a.Length < 5 || a[0] == "") continue;
                    var anahtar = p.Ad + "|" + a[0];
                    mevcut.Add(anahtar);
                    if (a[2] != "bitti" && a[2] != "hata") continue;
                    if (gorulen.Contains(anahtar)) continue;
                    gorulen.Add(anahtar); gorulenSira.Add(anahtar); gorulenDegisti = true;
                    bool hata = a[2] == "hata";
                    var sonuc = a[3].StartsWith("HATA") ? a[3].Substring(4).TrimStart(':', ' ') : a[3];
                    TakipKaydi t;
                    if (takip.TryGetValue(anahtar, out t))
                    {
                        takip.Remove(anahtar);
                        if (hata) { t.Grup.Hatali++; t.Grup.Hatalar.Add(p.Baslik); } else { t.Grup.Biten++; var is_ = t.Grup.PcBitti; var ad = p.Ad; if (is_ != null) System.Threading.Tasks.Task.Run(() => is_(ad)); }
                        if (t.Grup.Toplam > 0 && t.Grup.Biten + t.Grup.Hatali >= t.Grup.Toplam && !t.Grup.Bildirildi) { t.Grup.Bildirildi = true; bildir.Add(t.Grup); }
                    }
                    else
                    {
                        // Panelden takip edilmeyen (panel kapalıyken ya da başka oturumda başlatılmış) iş: son 24 saat içinde bittiyse yazılır
                        DateTime z;
                        if (!DateTime.TryParseExact(a[4], "s", CultureInfo.InvariantCulture, DateTimeStyles.None, out z) || (simdi - z).TotalHours > 24) continue;
                    }
                    kayitlar.Add((p.Baslik + ": " + a[1] + (hata ? " hata verdi: " : " bitti: ") + (sonuc == "" ? "tamamlandı" : sonuc), hata ? 2 : 1));
                }
                // Bilgisayarın listesinde artık olmayan takipteki işler: Sem yeniden başladı (ya da bilgisayar yeniden açıldı), sonuç alınamaz
                foreach (var kv in takip.Where(x => x.Key.StartsWith(p.Ad + "|", StringComparison.OrdinalIgnoreCase) && !mevcut.Contains(x.Key) && (simdi - x.Value.Kayit).TotalSeconds > 30).ToList())
                {
                    takip.Remove(kv.Key);
                    var g = kv.Value.Grup;
                    g.Hatali++; g.Hatalar.Add(p.Baslik);
                    kayitlar.Add((p.Baslik + ": " + g.Islem + " sonucu alınamadı (Sem ya da bilgisayar yeniden başladı)", 2));
                    if (g.Toplam > 0 && g.Biten + g.Hatali >= g.Toplam && !g.Bildirildi) { g.Bildirildi = true; bildir.Add(g); }
                }
            }
            foreach (var k in kayitlar) Kaydet(k.Metin, k.Tur);
            foreach (var g in bildir) GrupBildir(g);
        }

        /// <summary>Uzun süre bitmeyen (ör. kapanan bilgisayar) takipleri 3 saat sonra bırakır.</summary>
        void TakipTemizle()
        {
            var bildir = new List<IsGrubu>();
            lock (isKilit)
            {
                foreach (var kv in takip.Where(x => (DateTime.Now - x.Value.Kayit).TotalHours > 3).ToList())
                {
                    takip.Remove(kv.Key);
                    var g = kv.Value.Grup; g.Hatali++; g.Hatalar.Add(kv.Value.Pc);
                    if (g.Toplam > 0 && g.Biten + g.Hatali >= g.Toplam && !g.Bildirildi) { g.Bildirildi = true; bildir.Add(g); }
                }
            }
            foreach (var g in bildir) GrupBildir(g);
        }

        // ------------------------------------------------------------------ Atlanan bilgisayarlar
        // Hedefler()/AcikHedefler() kapalı olduğu için listeden çıkardıklarını burada bırakır; Uygula aynı listeyle çağrılırsa
        // bildirimde "2 kapalı, atlandı" diye yazar.
        List<Pc> sonHedefListe;
        List<Pc> sonAtlanan = new List<Pc>();

        List<Pc> HedefKaydet(List<Pc> l, List<Pc> atlanan) { sonHedefListe = l; sonAtlanan = atlanan ?? new List<Pc>(); return l; }

        List<Pc> Atlananlar(List<Pc> hedef) => ReferenceEquals(hedef, sonHedefListe) ? sonAtlanan : new List<Pc>();

        static string AtlananNotu(int n) => n > 0 ? " · " + n + " kapalı, atlandı" : "";

        static bool BuPc(Pc p) => p.Ip == "127.0.0.1" || p.Ad.Equals(Environment.MachineName, StringComparison.OrdinalIgnoreCase);
    }
}
