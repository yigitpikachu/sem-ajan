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
            OrtakYaz(IsKartDosya, damga, l.Select(IsMantik.Satir));
        }

        /// <summary>"ortak" klasöründeki kart dosyası: ilk satır damga. Kart yarım dosya okumasın diye tek adımda yerine konur.</summary>
        static void OrtakYaz(string dosya, string damga, IEnumerable<string> satirlar)
        {
            Directory.CreateDirectory(AjanAyar.OrtakKlasor);
            var yeni = dosya + ".yeni";
            File.WriteAllLines(yeni, new[] { "# " + damga }.Concat(satirlar), Encoding.UTF8);
            if (File.Exists(dosya)) File.Replace(yeni, dosya, null, true); else File.Move(yeni, dosya);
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

        // ------------------------------------------------------------------ Yönetimin bu bilgisayara gönderdiği notlar
        static string NotKartDosya => Path.Combine(AjanAyar.OrtakKlasor, "notlar.txt");
        string notDamga;

        string NotKartDamgasi()
        {
            lock (isKartKilit) return notDamga ?? (notDamga = File.Exists(NotKartDosya) ? (File.ReadLines(NotKartDosya, Encoding.UTF8).FirstOrDefault() ?? "").TrimStart('#', ' ') : "");
        }

        /// <summary>Panelden: o panelin bu bilgisayarda görünecek notları (boşsa kalkar; başka panelinkilere dokunulmaz). Kullanıcının kendi notları panele hiç gitmez.</summary>
        Mesaj NotKart(Mesaj m)
        {
            var g = m["gonderen"].Trim(); if (g == "" || g.IndexOfAny(new[] { '|', ':', '\t', '\r', '\n' }) >= 0 || m["ozet"].IndexOfAny(new[] { '|', '\r', '\n' }) >= 0) return Mesaj.Hata("Notlar anlaşılamadı");
            lock (isKartKilit)
            {
                var gelen = Encoding.UTF8.GetString(m.Veri).Split('\n').Where(x => NotMantik.GonderilenOku(new[] { x }).Count == 1);
                var l = NotMantik.GelenBirlestir(File.Exists(NotKartDosya) ? File.ReadAllLines(NotKartDosya, Encoding.UTF8) : new string[0], g, m["ozet"], gelen);
                if (l.Count == 0) { File.Delete(NotKartDosya); notDamga = ""; }
                else { var d = l[0].TrimStart('#', ' '); OrtakYaz(NotKartDosya, d, l.Skip(1)); notDamga = d; }
            }
            EkranaGonder("NOT_KART");
            return Mesaj.Basari("Notlar güncellendi");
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
