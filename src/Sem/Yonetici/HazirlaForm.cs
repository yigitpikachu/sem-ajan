// "Yeni bilgisayarı hazırla": programlar, yazıcı ve kurumsal duvar kâğıdı tek onayla.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Windows.Forms;
using Sem.Arayuz;

namespace Sem.Yonetici
{
    class HazirlaForm : ModernForm
    {
        readonly List<Anahtar> programlar = new List<Anahtar>();
        readonly Anahtar yazici, sabitle, duvar;
        public List<(string id, string ad)> Programlar => programlar.Where(a => a.Acik).Select(a => ((string, string))a.Tag).ToList();
        public bool Yazici => yazici.Acik;
        public bool Sabitle => yazici.Acik && sabitle.Acik;
        public bool Duvar => duvar.Acik;
        public bool Onaylandi;

        /// <param name="secili">Son seçilen program kimlikleri (boşsa Chrome, Office, Acrobat, 7-Zip).</param>
        public HazirlaForm(string bilgisayarlar, string secili, bool yaziciVar) : base("Yeni bilgisayarı hazırla", 480, 520)
        {
            SabitBoyut = true; AltBaslik = bilgisayarlar;
            if (string.IsNullOrEmpty(secili)) secili = "Google.Chrome,Microsoft.Office,Adobe.Acrobat.Reader.64-bit,7zip.7zip";
            var sec = new HashSet<string>(secili.Split(','));
            int y = 0;
            void Baslik(string t) { var e = Yazi.Bolum(t); e.Location = new Point(0, y); Icerik.Controls.Add(e); y += Tema.S(26); }
            Anahtar Kutu(string ad, bool acik, int x, int gen)
            {
                var a = new Anahtar(ad) { KutuBicimi = true, Acik = acik, Location = new Point(x, y), Size = new Size(gen, Tema.S(28)) };
                Icerik.Controls.Add(a); return a;
            }
            Baslik("Programlar");
            int i = 0, yari = (Icerik.Width - Tema.S(12)) / 2;
            foreach (var k in ProgramForm.Katalog)
            {
                var a = Kutu(k.Ad, sec.Contains(k.Id), i % 2 == 0 ? 0 : yari + Tema.S(12), yari); a.Tag = (k.Id, k.Ad); programlar.Add(a);
                if (++i % 2 == 0) y += Tema.S(30);
            }
            if (i % 2 == 1) y += Tema.S(30);
            y += Tema.S(12); Baslik("Yazıcı");
            yazici = Kutu("Canon yazıcıyı bu bilgisayardaki sürücüyle kur", yaziciVar, 0, Icerik.Width); y += Tema.S(30);
            sabitle = Kutu("Yazıcıyı sabitle (diğer yazıcılar silinir)", yaziciVar, 0, Icerik.Width); y += Tema.S(42);
            yazici.Enabled = sabitle.Enabled = yaziciVar;
            yazici.Degisti += (s, e) => sabitle.Enabled = yazici.Acik;
            Baslik("Masaüstü");
            duvar = Kutu("Kurumsal duvar kâğıdı (bilgisayar adıyla)", true, 0, Icerik.Width); y += Tema.S(34);
            var not = Yazi.Etiket("Bilgisayarda Sem kurulu ve bilgisayar açık olmalı. Programlar indirildiği için kurulum uzun sürebilir; ilerleme Etkinlik'te görünür.", Tema.Pt.Ikincil, false, Renk.Yazi2, false);
            not.SetBounds(0, y, Icerik.Width, Tema.S(40)); Icerik.Controls.Add(not);
            var tamam = Diyalog.AltDugmeler(this, "Hazırla", ButonTuru.Birincil, Ik.Indir);
            tamam.Click += (s, e) => { if (Programlar.Count == 0 && !Yazici && !Duvar) return; Onaylandi = true; Close(); };
        }
    }
}
