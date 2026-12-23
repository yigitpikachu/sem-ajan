// Önizleme yalıtımı. Yalnız geliştirici önizlemesi (SEM_ONIZLEME=1 ve /onizleme) açar; normal çalışmada hep kapalıdır.
// Açıkken bu süreç hiçbir bilgisayara, internete ya da kurulu Sem hizmetine bağlanamaz: ekranlar yalnız sahte veriyle dolar.
using System;

namespace Sem.Ortak
{
    static class Yalitim
    {
        public static bool Etkin { get; private set; }
        public static void Ac() => Etkin = true;

        /// <summary>Bağlantı kuran her yolun ilk satırı: önizlemede bağlantı denenmeden hata verir.</summary>
        public static void Denetle(string yol)
        {
            if (!Etkin) return;
            Console.WriteLine("yalıtım: engellendi (" + yol + ")");
            throw new InvalidOperationException("Önizlemede bağlantı kapalı");
        }
    }
}
