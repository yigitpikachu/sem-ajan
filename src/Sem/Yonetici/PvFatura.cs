// Vakıf faturasının "Ödenecek Tutar"ını PDF'in yazı katmanından okur. Aynı dosya bir kez okunur (yol, boyut, tarih).
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Sem.PolisVakfi;

namespace Sem.Yonetici
{
    static class PvFatura
    {
        static readonly Dictionary<string, decimal?> onbellek = new Dictionary<string, decimal?>(StringComparer.OrdinalIgnoreCase);

        /// <summary>Okunamazsa (fotoğraf, taranmış ya da bozuk dosya) null.</summary>
        public static decimal? Tutar(string yol)
        {
            try
            {
                var bilgi = new FileInfo(yol);
                var anahtar = yol + "|" + bilgi.Length + "|" + bilgi.LastWriteTimeUtc.Ticks;
                lock (onbellek) if (onbellek.TryGetValue(anahtar, out var v)) return v;
                decimal? tutar = null;
                if (bilgi.Extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase) && bilgi.Length < 20 * 1024 * 1024)
                    using (var d = PdfDocument.Open(File.ReadAllBytes(yol), new ParsingOptions { UseLenientParsing = true, SkipMissingFonts = true }))
                        tutar = PvEk.TutarOku(string.Join("\n", d.GetPages().Select(p => ContentOrderTextExtractor.GetText(p) ?? "")));
                lock (onbellek) onbellek[anahtar] = tutar;
                return tutar;
            }
            catch { return null; }
        }
    }
}
