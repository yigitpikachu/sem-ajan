// .xls bordroyu bu bilgisayardaki Excel ile PDF'e çevirir (siteye yalnız PDF yüklenir) ve hücre yazısını okur.
// Dosya velilerden geldiği için salt okunur, makrolar kapalı ve bağlantılar güncellenmeden açılır.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Sem.Yonetici
{
    static class PvExcel
    {
        public static (byte[] pdf, string metin) Cevir(string yol)
        {
            var tur = Type.GetTypeFromProgID("Excel.Application");
            if (tur == null) throw new Exception("bu bilgisayarda Excel yok; dosyayı açıp PDF olarak kaydedin ya da Excel olan bilgisayarda ekleyin");
            dynamic excel = Activator.CreateInstance(tur);
            dynamic kitap = null;
            var gecici = Path.Combine(Path.GetTempPath(), "pv_" + Guid.NewGuid().ToString("N") + ".pdf");
            try
            {
                excel.Visible = false; excel.DisplayAlerts = false; excel.AskToUpdateLinks = false;
                excel.AutomationSecurity = 3; // makrolar çalışmaz
                kitap = excel.Workbooks.Open(Path.GetFullPath(yol), 0, true);
                var metin = new StringBuilder();
                foreach (dynamic sayfa in kitap.Worksheets)
                {
                    if ((int)sayfa.Visible != -1) continue; // gizli sayfa
                    Oku(sayfa.UsedRange, metin);
                    // Her sayfa tek PDF sayfasına sığsın (yazıcı yoksa sayfa ayarı yapılamaz, olduğu gibi çevrilir)
                    try { sayfa.PageSetup.Zoom = false; sayfa.PageSetup.FitToPagesWide = 1; sayfa.PageSetup.FitToPagesTall = 1; sayfa.PageSetup.Orientation = 2; }
                    catch { }
                }
                kitap.ExportAsFixedFormat(0, gecici); // 0 = PDF
                return (File.ReadAllBytes(gecici), metin.ToString());
            }
            finally
            {
                try { if (kitap != null) { kitap.Close(false); Marshal.FinalReleaseComObject(kitap); } } catch { }
                try { excel.Quit(); Marshal.FinalReleaseComObject(excel); } catch { }
                try { File.Delete(gecici); } catch { }
            }
        }

        /// <summary>Görünen satırları "etiket değer" sırasıyla yazar.</summary>
        static void Oku(dynamic alan, StringBuilder metin)
        {
            int satir = Math.Min((int)alan.Rows.Count, 300), sutun = Math.Min((int)alan.Columns.Count, 40);
            for (int r = 1; r <= satir; r++)
            {
                if ((bool)alan.Rows[r].EntireRow.Hidden) continue;
                var parca = new List<string>();
                for (int c = 1; c <= sutun; c++)
                {
                    dynamic hucre = alan.Cells[r, c];
                    if ((bool)hucre.EntireColumn.Hidden) continue;
                    object v = hucre.Value2;
                    if (v == null) continue;
                    var s = v is double d ? d.ToString("0.##", CultureInfo.InvariantCulture) : Convert.ToString(v, CultureInfo.InvariantCulture);
                    if (!string.IsNullOrWhiteSpace(s)) parca.Add(s.Trim());
                }
                if (parca.Count > 0) metin.AppendLine(string.Join(" ", parca));
            }
        }
    }
}
