using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Sem.Mantik;
using Sem.Ortak;

namespace Sem.Ajan
{
    /// <summary>
    /// Bu bilgisayarın Yapılacaklar kartı (ajan tarafı). Panel, bu bilgisayara seçilen işleri gönderir; hizmet "ortak" klasörüne yazar, kart oradan okur.
    /// Kartta "yapıldı" işaretlenen iş burada bekler, panel bir sonraki DURUM'da alıp kendi listesine işler ve onaylar (panel kapalıyken de kaybolmaz).
    /// </summary>
    public partial class AjanServis
    {
        static string IsKartDosya => Path.Combine(AjanAyar.OrtakKlasor, "isler.txt");
        static string IsIsaretDosya => Path.Combine(AjanAyar.Klasor, "isler-yapilan.txt");
        readonly object isKartKilit = new object();
        string isDamga; List<string> isIsaret;

        void IsKartYukle()
        {
            if (isDamga != null) return;
            var d = ""; var l = new List<string>();
            if (File.Exists(IsKartDosya)) d = (File.ReadLines(IsKartDosya, Encoding.UTF8).FirstOrDefault() ?? "").TrimStart('#', ' ');
            if (File.Exists(IsIsaretDosya)) l = File.ReadAllLines(IsIsaretDosya).Where(x => IsMantik.IsaretOku(x) != null).ToList();
            isIsaret = l; isDamga = d;
        }

        void IsKartYaz(string damga, List<IsKaydi> l)
        {
            Directory.CreateDirectory(AjanAyar.OrtakKlasor);
            var yeni = IsKartDosya + ".yeni";
            File.WriteAllLines(yeni, new[] { "# " + damga }.Concat(l.Select(IsMantik.Satir)), Encoding.UTF8);
            if (File.Exists(IsKartDosya)) File.Replace(yeni, IsKartDosya, null, true); else File.Move(yeni, IsKartDosya);
        }

        void IsIsaretYaz() { if (isIsaret.Count == 0) File.Delete(IsIsaretDosya); else File.WriteAllLines(IsIsaretDosya, isIsaret); }

        void IsKartDurum(Mesaj r)
        {
            lock (isKartKilit) { IsKartYukle(); r["is_kart"] = isDamga; r["is_yapilan"] = string.Join(";", isIsaret); }
        }

        /// <summary>Panelden: bu bilgisayarda görünecek işler (boşsa kart kalkar) ve işlenen işaretlerin onayı.</summary>
        Mesaj IsKart(Mesaj m)
        {
            lock (isKartKilit)
            {
                IsKartYukle();
                var onay = m["onay"].Split(';'); if (isIsaret.RemoveAll(x => onay.Contains(x)) > 0) IsIsaretYaz();
                var l = IsMantik.Oku(Encoding.UTF8.GetString(m.Veri).Split('\n'));
                if (l.Count == 0) { File.Delete(IsKartDosya); isDamga = ""; }
                else
                {
                    // Panelin henüz bilmediği işaretler yeni listede de kapalı kalsın
                    foreach (var x in isIsaret) { var i = IsMantik.IsaretOku(x).Value; IsMantik.YapildiGun(l, i.Id, i.Gun, DateTime.Today); }
                    var d = m["damga"].Replace("\r", "").Replace("\n", "");
                    IsKartYaz(d, l); isDamga = d;
                }
            }
            EkranaGonder("IS_KART");
            return Mesaj.Basari("Yapılacaklar kartı güncellendi");
        }

        /// <summary>Kartta bir iş "yapıldı" işaretlendi.</summary>
        void IsYapildi(string id, string gun)
        {
            var s = IsMantik.IsaretOku(id + "|" + gun); if (s == null) return;
            lock (isKartKilit)
            {
                IsKartYukle();
                if (isDamga == "" || !File.Exists(IsKartDosya)) return;
                var l = IsMantik.Oku(File.ReadAllLines(IsKartDosya, Encoding.UTF8));
                if (!IsMantik.YapildiGun(l, s.Value.Id, s.Value.Gun, DateTime.Today)) return;
                var isaret = IsMantik.Isaret(s.Value.Id, s.Value.Gun);
                if (!isIsaret.Contains(isaret)) isIsaret.Add(isaret);
                IsIsaretYaz(); IsKartYaz(isDamga, l);
            }
            EkranaGonder("IS_KART");
        }
    }
}
