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
    }
}
