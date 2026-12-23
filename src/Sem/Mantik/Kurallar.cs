// Arayüzsüz, ağsız, testli küçük kurallar.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sem.Mantik
{
    public enum BakimAdimi
    {
        /// <summary>İş sürüyor, kapanma bekliyor.</summary>
        Bekle,
        /// <summary>İş bitti (ya da 2 saat doldu): kullanıcıya yeniden süre tanınıyor.</summary>
        Uyar,
        Kapat
    }

    /// <summary>
    /// Mesai bitiminde uzun iş (bakım, kurulum) sürüyorsa kapanma en çok 2 saat bekler. İş bitince bilgisayar hemen kapanmaz:
    /// kullanıcının açık dosyalarını kaydedebilmesi için uyarı süresi baştan verilir.
    /// </summary>
    public class BakimSonrasi
    {
        public const double EnCokSaat = 2;
        public DateTime? Bekleme { get; private set; }
        /// <summary>Bakım bittikten sonra kapanacağı an.</summary>
        public DateTime? Hedef { get; private set; }
        public void Sifirla() { Bekleme = null; Hedef = null; }

        public BakimAdimi Adim(DateTime simdi, int surenIs, int uyariDk)
        {
            if (Bekleme == null)
            {
                if (surenIs == 0) return BakimAdimi.Kapat; // hiç beklenmedi: uyarı zaten gösterildi
                Bekleme = simdi; Hedef = null; return BakimAdimi.Bekle;
            }
            if (surenIs > 0 && (simdi - Bekleme.Value).TotalHours < EnCokSaat) { Hedef = null; return BakimAdimi.Bekle; } // geri sayarken yeni iş başladıysa yine beklenir
            if (Hedef == null) Hedef = simdi.AddMinutes(Math.Max(1, uyariDk));
            return simdi < Hedef.Value ? BakimAdimi.Uyar : BakimAdimi.Kapat;
        }

        /// <summary>Bakımdan sonraki uyarıda "Ertele": kapanma saati geçmiş olduğundan süre şimdiden sayılır. Dönen: kapanma saatine eklenecek toplam dakika.</summary>
        public static int ErteleToplami(DateTime kapanma, DateTime simdi, int toplam, int ek) =>
            Math.Max(toplam, (int)Math.Ceiling((simdi - kapanma).TotalMinutes)) + ek;
    }

    public static class YedekSurum
    {
        /// <summary>Eski sürümün konacağı yol. O gün aynı dosyanın eski hâli zaten varsa üzerine yazılmaz, saat eklenir: "liste (14.32).xlsx".</summary>
        public static string Yol(string istenen, DateTime simdi, Func<string, bool> var)
        {
            if (!var(istenen)) return istenen;
            string dir = Path.GetDirectoryName(istenen), ad = Path.GetFileNameWithoutExtension(istenen), uz = Path.GetExtension(istenen), saat = simdi.ToString("HH.mm");
            var y = Path.Combine(dir, ad + " (" + saat + ")" + uz);
            for (int i = 2; var(y); i++) y = Path.Combine(dir, ad + " (" + saat + ", " + i + ")" + uz);
            return y;
        }
    }

    /// <summary>
    /// Okul şifresini değiştirme sırası: önce bu bilgisayar. Burada değişmezse hiçbir şey değiştirilmez; yoksa panel yeni şifreye geçip
    /// kendi bilgisayarına bile bağlanamıyordu.
    /// </summary>
    public static class SifreGecisi
    {
        /// <param name="gonder">(adres, true: yeni anahtarla yokla / false: eski anahtarla değiştir) → kabul edildi mi; ulaşılamazsa istisna.</param>
        /// <returns>Değiştiyse null, değişmediyse nedeni.</returns>
        public static string BuBilgisayar(Func<bool, string> gonder)
        {
            string neden;
            try { neden = gonder(false); } catch (Exception e) { neden = e.Message; }
            if (neden == null) return null;
            // Cevap yolda kaybolmuş olabilir: yeni şifre çalışıyorsa değişmiştir
            try { if (gonder(true) == null) return null; } catch { }
            return neden;
        }
    }
}
