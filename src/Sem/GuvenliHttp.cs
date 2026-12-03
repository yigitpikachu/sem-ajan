// Telefonlardaki LocalSend ile HTTPS: Windows 10'daki .NET Framework TLS 1.3 bilmez; yeni LocalSend sürümleri
// yalnızca TLS 1.3 isteyebiliyor. Bu yüzden şifreli bağlantı gömülü BouncyCastle ile kurulur (TLS 1.3 ve 1.2).
// Telefon kendi imzaladığı sertifikayı kullanır; yerel ağda olduğu için doğrulanmadan kabul edilir (LocalSend de böyle yapar).
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net.Sockets;
using System.Text;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.Tls;
using Org.BouncyCastle.Tls.Crypto.Impl.BC;

namespace Sem
{
    /// <summary>Telefon 4xx/5xx döndürdü (ör. 403 reddedildi).</summary>
    public class HttpKodHatasi : Exception
    {
        public readonly int Kod;
        public HttpKodHatasi(int kod) : base("HTTP " + kod) { Kod = kod; }
    }

    public static class GuvenliHttp
    {
        class Istemci : DefaultTlsClient
        {
            public Istemci() : base(new BcTlsCrypto(new SecureRandom())) { }
            protected override ProtocolVersion[] GetSupportedVersions() => ProtocolVersion.TLSv13.DownTo(ProtocolVersion.TLSv12);
            public override TlsAuthentication GetAuthentication() => new Dogrulama();
        }

        class Dogrulama : TlsAuthentication
        {
            public void NotifyServerCertificate(TlsServerCertificate c) { }
            public TlsCredentials GetClientCredentials(CertificateRequest r) => null;
        }

        /// <summary>
        /// Tek istek gönderir (Connection: close). govde null olabilir. Dönen: durum kodu ve cevap metni.
        /// 400 ve üstü için HttpKodHatasi fırlatır.
        /// </summary>
        public static string Iste(string yontem, string url, string icerikTuru, Stream govde, long uzunluk, int zamanAsimi, out int kod, Action<long> yazildi = null)
        {
            var u = new Uri(url);
            using (var tcp = new TcpClient())
            {
                var bag = tcp.BeginConnect(u.Host, u.Port, null, null);
                if (!bag.AsyncWaitHandle.WaitOne(Math.Min(zamanAsimi, 8000))) throw new IOException("Telefona bağlanılamadı (zaman aşımı)");
                tcp.EndConnect(bag);
                tcp.ReceiveTimeout = zamanAsimi; tcp.SendTimeout = zamanAsimi; tcp.NoDelay = true;
                Stream s = tcp.GetStream();
                TlsClientProtocol tls = null;
                if (u.Scheme == "https")
                {
                    tls = new TlsClientProtocol(s);
                    tls.Connect(new Istemci());
                    s = tls.Stream;
                }
                try
                {
                    var bas = new StringBuilder();
                    bas.Append(yontem).Append(' ').Append(u.PathAndQuery).Append(" HTTP/1.1\r\n");
                    bas.Append("Host: ").Append(u.Host).Append(':').Append(u.Port).Append("\r\n");
                    bas.Append("Connection: close\r\nUser-Agent: Sem\r\n");
                    if (govde != null || yontem == "POST")
                    {
                        if (icerikTuru != null) bas.Append("Content-Type: ").Append(icerikTuru).Append("\r\n");
                        bas.Append("Content-Length: ").Append(govde != null ? uzunluk : 0).Append("\r\n");
                    }
                    bas.Append("\r\n");
                    var b = Encoding.ASCII.GetBytes(bas.ToString());
                    s.Write(b, 0, b.Length);
                    if (govde != null)
                    {
                        var buf = new byte[1 << 16]; int n; long giden = 0;
                        while ((n = govde.Read(buf, 0, buf.Length)) > 0) { s.Write(buf, 0, n); giden += n; yazildi?.Invoke(giden); }
                    }
                    s.Flush();
                    return CevapOku(s, out kod);
                }
                finally { try { tls?.Close(); } catch { } }
            }
        }

        static string CevapOku(Stream s, out int kod)
        {
            // Başlıklar: boş satıra kadar
            var ham = new MemoryStream(); int son4 = 0;
            while (true)
            {
                int c = s.ReadByte();
                if (c < 0) throw new IOException("Telefon cevap vermeden bağlantıyı kapattı");
                ham.WriteByte((byte)c);
                son4 = (son4 << 8) | c;
                if (son4 == 0x0D0A0D0A) break;
                if (ham.Length > 64 * 1024) throw new IOException("Telefonun cevabı okunamadı");
            }
            var satirlar = Encoding.ASCII.GetString(ham.ToArray()).Split(new[] { "\r\n" }, StringSplitOptions.None);
            var ilk = satirlar[0].Split(' ');
            if (ilk.Length < 2 || !int.TryParse(ilk[1], out kod)) throw new IOException("Telefonun cevabı okunamadı: " + satirlar[0]);
            var basliklar = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < satirlar.Length; i++) { int k = satirlar[i].IndexOf(':'); if (k > 0) basliklar[satirlar[i].Substring(0, k).Trim()] = satirlar[i].Substring(k + 1).Trim(); }

            var govde = new MemoryStream();
            string v;
            if (basliklar.TryGetValue("Transfer-Encoding", out v) && v.IndexOf("chunked", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                while (true)
                {
                    var boy = SatirOku(s); int sc = boy.IndexOf(';'); if (sc >= 0) boy = boy.Substring(0, sc);
                    int n = int.Parse(boy.Trim(), NumberStyles.HexNumber);
                    if (n == 0) break;
                    Kopyala(s, govde, n); SatirOku(s);
                }
            }
            else if (basliklar.TryGetValue("Content-Length", out v) && long.TryParse(v, out var uz)) Kopyala(s, govde, uz);
            else if (kod != 204 && kod != 304)
            {
                // Uzunluk yok: bağlantı kapanana kadar
                var buf = new byte[8192];
                try { int n; while ((n = s.Read(buf, 0, buf.Length)) > 0) govde.Write(buf, 0, n); } catch (TlsNoCloseNotifyException) { } catch (IOException) when (govde.Length > 0) { }
            }
            if (kod >= 400) throw new HttpKodHatasi(kod);
            return Encoding.UTF8.GetString(govde.ToArray());
        }

        static void Kopyala(Stream s, Stream hedef, long n)
        {
            var buf = new byte[8192];
            while (n > 0)
            {
                int r = s.Read(buf, 0, (int)Math.Min(buf.Length, n));
                if (r <= 0) throw new IOException("Telefonun cevabı yarım kaldı");
                hedef.Write(buf, 0, r); n -= r;
            }
        }

        static string SatirOku(Stream s)
        {
            var sb = new StringBuilder(); int c;
            while ((c = s.ReadByte()) >= 0) { if (c == '\n') break; if (c != '\r') sb.Append((char)c); }
            return sb.ToString();
        }
    }
}
