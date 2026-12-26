using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using TL;

namespace Sem.Rapor
{
    /// <summary>Gruptaki bir mesajdan alınacak dosya (PDF, fotoğraf ya da resim dosyası).</summary>
    public class TgOge
    {
        public int Id;
        public long Grup;          // grouped_id: aynı anda atılan fotoğraflar
        public DateTime Tarih;
        public string Gonderen = "";
        public string DosyaAdi = "";
        public bool Pdf, Resim;
        public long Boyut;         // bayt (çok büyükse indirilmez, atlananlara yazılır)
        public bool Buyuk;         // 40 MB'tan büyük
        public string Sorgu;       // "rapor osman kaya", "ram …", "çözger …" yazıldıysa aranan (dosyasız mesaj)
        public string[] SorguTurleri; // istenen türler (RAM, ÇÖZGER)
        public int Secim;          // listeden seçilen numara ("2"); değilse 0
        public long GonderenId;
        public object Medya;       // Document ya da Photo
    }

    /// <summary>
    /// Telegram'a okulun hesabıyla bağlanır (WTelegramClient). Oturum dosyası rapor klasöründe tutulur; giriş bir kez yapılır.
    /// </summary>
    public sealed class RaporTelegram : IDisposable
    {
        readonly string oturum;
        readonly int apiId; readonly string apiHash;
        WTelegram.Client c;
        InputPeer grup;
        string telefon = "";

        static RaporTelegram()
        {
            // Kütüphanenin kendi kaydı yalnız uyarı ve hatalar için, bizim günlüğe
            WTelegram.Helpers.Log = (seviye, s) => { if (seviye >= 3) RaporArsivi.Gunluk("Telegram: " + s); };
        }

        public RaporTelegram(string oturumDosyasi, int apiId, string apiHash)
        {
            oturum = oturumDosyasi; this.apiId = apiId; this.apiHash = apiHash;
        }

        string Ayar(string ne)
        {
            switch (ne)
            {
                case "api_id": return apiId.ToString();
                case "api_hash": return apiHash;
                case "session_pathname": return oturum;
                case "phone_number": return telefon;
                case "device_model": return "Sem Ajan";
                case "app_version": return Ortak.Sabitler.Surum;
                case "system_lang_code": case "lang_code": return "tr";
                default: return null;
            }
        }

        WTelegram.Client Istemci()
        {
            // Bekleme (FLOOD_WAIT) kütüphanede sessizce değil, Dene() ile durum gösterilerek beklenir
            if (c == null) { c = new WTelegram.Client(Ayar); c.FloodRetryThreshold = 0; }
            return c;
        }

        /// <summary>Telegram "bekleyin" dediğinde (FLOOD_WAIT) kaç saniye beklendiği; 0 = bekleme bitti.</summary>
        public Action<int> Bekliyor;
        /// <summary>Beklerken iş durdurulursa (false) beklemeyi bırakır.</summary>
        public Func<bool> Devam = () => true;

        /// <summary>Telegram çağrısı: FLOOD_WAIT gelirse süre kadar bekleyip (durumda gösterilerek) en fazla 3 kez yeniden dener.</summary>
        async Task<T> Dene<T>(Func<Task<T>> f)
        {
            for (int i = 0; ; i++)
            {
                try { return await f(); }
                catch (RpcException e) when (e.Message.StartsWith("FLOOD") && i < 3)
                {
                    int sn = Math.Max(1, e.X);
                    RaporArsivi.Gunluk("Telegram " + sn + " sn bekletiyor (" + e.Message + ")");
                    if (sn > 900) throw; // çok uzun: tur sonra tekrar denenir
                    Bekliyor?.Invoke(sn);
                    try
                    {
                        for (int k = 0; k < sn + 1; k++) { if (!Devam()) throw new OperationCanceledException(); await Task.Delay(1000); }
                    }
                    finally { Bekliyor?.Invoke(0); }
                }
            }
        }
        async Task Dene(Func<Task> f) => await Dene<bool>(async () => { await f(); return true; });

        /// <summary>Oturum dosyasıyla bağlanır. Giriş yapılmamışsa false.</summary>
        public async Task<bool> Baglan()
        {
            var cl = Istemci();
            await cl.ConnectAsync();
            if (cl.UserId == 0) return false;
            // LoginUserIfNeeded kullanılmaz: telefon numarası verilmezse oturumu kapatıp yeniden girişe çalışıyordu
            try
            {
                var u = await cl.Users_GetUsers(InputUser.Self);
                ben = u.Length > 0 ? u[0] as User : null;
                return ben != null;
            }
            catch (RpcException e) when (e.Code == 401 || e.Message.StartsWith("AUTH_KEY") || e.Message.StartsWith("SESSION") || e.Message.StartsWith("USER_DEACTIVATED")) { return false; }
        }
        User ben;

        /// <summary>Giriş adımı: ilk çağrıda telefon, sonra kod ya da iki adımlı şifre. Dönen: "kod", "sifre" ya da "" (tamam).</summary>
        public async Task<string> GirisAdimi(string bilgi, bool telefonMu)
        {
            if (telefonMu) telefon = bilgi;
            var sonraki = await Istemci().Login(bilgi); // giriş sihirbazında bekleme yerine hata gösterilir
            switch (sonraki)
            {
                case null: return "";
                case "verification_code": return "kod";
                case "password": return "sifre";
                case "name": throw new Exception("Bu numarayla açılmış bir Telegram hesabı yok.");
                default: throw new Exception("Telegram şunu istedi: " + sonraki);
            }
        }

        public string Hesap
        {
            get
            {
                var u = ben ?? c?.User;
                if (u == null) return "";
                var ad = (u.first_name + " " + u.last_name).Trim();
                return ad != "" ? ad : u.phone ?? "";
            }
        }

        /// <summary>Hesabın üye olduğu gruplar: (kimlik, ad, üye sayısı).</summary>
        public async Task<List<(long id, string ad, int uye)>> Gruplar()
        {
            var l = new List<(long, string, int)>();
            var hepsi = await Dene(() => Istemci().Messages_GetAllChats());
            foreach (var ch in hepsi.chats.Values)
            {
                if (!ch.IsActive) continue;
                if (ch is Channel k && !k.IsGroup) continue; // kanallar değil, gruplar
                int uye = ch is Channel kk ? kk.participants_count : ch is Chat sg ? sg.participants_count : 0;
                l.Add((ch.ID, ch.Title, uye));
            }
            return l.OrderBy(x => x.Item2).ToList();
        }

        public async Task<string> GrupSec(long id)
        {
            var hepsi = await Dene(() => Istemci().Messages_GetAllChats());
            if (!hepsi.chats.TryGetValue(id, out var ch)) throw new Exception("Grup bulunamadı (hesap gruptan çıkmış olabilir).");
            grup = ch.ToInputPeer();
            return ch.Title;
        }

        /// <summary>
        /// min_id'den yeni mesajlar (eskiden yeniye). min_id = 0 ise bütün geçmiş; ilerleme(sayılan) çağrılır.
        /// En büyük mesaj numarasını da döndürür (dosyası olmasa bile).
        /// </summary>
        public async Task<(List<TgOge> l, int enBuyuk)> Mesajlar(int minId, Action<int> ilerleme = null)
        {
            var sonuc = new List<TgOge>();
            int offset = 0, enBuyuk = minId, sayilan = 0;
            EnYeniTarih = DateTime.MinValue;
            while (true)
            {
                var r = await Dene(() => Istemci().Messages_GetHistory(grup, offset_id: offset, limit: 100, min_id: minId));
                var ms = r.Messages;
                if (ms.Length == 0) break;
                foreach (var mb in ms)
                {
                    enBuyuk = Math.Max(enBuyuk, mb.ID);
                    if (mb.Date.ToLocalTime() > EnYeniTarih) EnYeniTarih = mb.Date.ToLocalTime();
                    if (!(mb is Message m)) continue;
                    var o = Oge(m, r);
                    if (o != null) sonuc.Add(o);
                }
                sayilan += ms.Length;
                ilerleme?.Invoke(sayilan);
                offset = ms.Min(x => x.ID);
                if (ms.Length < 100 || offset <= minId + 1) break;
                await Task.Delay(minId == 0 ? 400 : 100); // geçmiş taranırken Telegram'ı yormamak için
            }
            sonuc.Sort((a, b) => a.Id.CompareTo(b.Id));
            return (sonuc, enBuyuk);
        }

        /// <summary>Son Mesajlar() çağrısında görülen en yeni mesajın sunucu zamanı (albüm bitti mi kararı için).</summary>
        public DateTime EnYeniTarih = DateTime.MinValue;

        /// <summary>Gruptaki en son mesajın numarası.</summary>
        public async Task<int> SonMesajNo()
        {
            var r = await Dene(() => Istemci().Messages_GetHistory(grup, limit: 1));
            return r.Messages.Length > 0 ? r.Messages[0].ID : 0;
        }

        /// <summary>Numarası bilinen mesajları yeniden alır (yeniden deneme, "kontrole al"). zorla: büyük dosya da alınır.</summary>
        public async Task<List<TgOge>> MesajlarAl(IEnumerable<int> idler, bool zorla = false)
        {
            var dizi = idler.Distinct().Select(i => (InputMessage)new InputMessageID { id = i }).ToArray();
            if (dizi.Length == 0) return new List<TgOge>();
            var r = await Dene(() => Istemci().GetMessages(grup, dizi));
            var l = new List<TgOge>();
            foreach (var mb in r.Messages)
                if (mb is Message m) { var o = Oge(m, r); if (o != null && o.Sorgu == null && o.Secim == 0 && (!o.Buyuk || zorla)) l.Add(o); }
            return l.OrderBy(x => x.Id).ToList();
        }

        static TgOge Oge(Message m, Messages_MessagesBase r)
        {
            var o = new TgOge { Id = m.id, Grup = m.grouped_id, Tarih = m.date.ToLocalTime() };
            o.GonderenId = (m.from_id ?? m.peer_id)?.ID ?? 0;
            try
            {
                var kim = r.UserOrChat(m.from_id ?? m.peer_id);
                if (kim is User u) o.Gonderen = (u.first_name + " " + u.last_name).Trim();
                else if (kim is ChatBase cb) o.Gonderen = cb.Title;
            }
            catch { }
            if (m.media is MessageMediaDocument md && md.document is Document d)
            {
                var mime = (d.mime_type ?? "").ToLowerInvariant();
                o.DosyaAdi = d.Filename ?? "";
                var uz = Path.GetExtension(o.DosyaAdi).ToLowerInvariant();
                if (mime == "application/pdf" || uz == ".pdf") o.Pdf = true;
                else if (mime == "image/jpeg" || mime == "image/png" || uz == ".jpg" || uz == ".jpeg" || uz == ".png") o.Resim = true;
                else return null;
                o.Boyut = d.size;
                o.Buyuk = d.size > 40L * 1024 * 1024; // indirilmez; atlananlar listesine yazılır
                o.Medya = d;
                return o;
            }
            if (m.media is MessageMediaPhoto mp && mp.photo is Photo p) { o.Resim = true; o.Medya = p; o.DosyaAdi = "foto.jpg"; return o; }
            // Gruptan sorgu: "rapor osman kaya", "ram 31997196308", "çözger osman kaya" ya da listeden seçim ("2").
            // Bağlı hesabın kendi yazdıkları da sayılır: programın yanıtları bu sözcüklerle ya da yalnız rakamla başlamaz.
            var metin = (m.message ?? "").Trim();
            if (m.media == null && metin != "")
            {
                o.Secim = Mantik.RaporSorgu.SecimNo(metin);
                if (o.Secim > 0) return o;
                var ilk = metin.Split(new[] { ' ', '\n', '\t' }, 2);
                if (ilk.Length == 2)
                {
                    o.SorguTurleri = Mantik.RaporSorgu.Turler(RaporOkuyucu.Katla(ilk[0].ToUpper(new System.Globalization.CultureInfo("tr-TR"))));
                    if (o.SorguTurleri != null) { o.Sorgu = ilk[1].Trim(); return o; }
                }
            }
            return null;
        }

        public async Task<byte[]> Indir(TgOge o)
        {
            using (var ms = new MemoryStream())
            {
                if (o.Medya is Document d) await Dene(async () => { ms.SetLength(0); await Istemci().DownloadFileAsync(d, ms); });
                else if (o.Medya is Photo p) await Dene(async () => { ms.SetLength(0); await Istemci().DownloadFileAsync(p, ms); });
                return ms.ToArray();
            }
        }

        /// <summary>Mesaja tepki bırakır (izin verilen tepkilerden: 👍 kaydedildi, 👀 kontrol bekliyor).</summary>
        public async Task Tepki(int mesaj, string emoji)
        {
            try { await Dene(() => Istemci().Messages_SendReaction(grup, mesaj, reaction: new Reaction[] { new ReactionEmoji { emoticon = emoji } })); }
            catch (Exception e) { RaporArsivi.Gunluk("Tepki bırakılamadı: " + e.Message); }
        }

        /// <summary>PDF'i gruba, mesaja yanıt olarak gönderir.</summary>
        public async Task DosyaGonder(int mesaj, string dosyaAdi, byte[] veri, string aciklama)
        {
            using (var ms = new MemoryStream(veri))
            {
                var yuklenen = await Dene(() => { ms.Position = 0; return Istemci().UploadFileAsync(ms, dosyaAdi); });
                await Dene(() => Istemci().SendMediaAsync(grup, aciklama, yuklenen, "application/pdf", mesaj));
            }
        }

        /// <summary>Mesajı yanıtlar; yazılan mesajın numarasını ve sunucu saatini döndürür (yazılamadıysa numara 0).</summary>
        public async Task<(int id, DateTime zaman)> Yanitla(int mesaj, string metin)
        {
            try { var y = await Dene(() => Istemci().SendMessageAsync(grup, metin, reply_to_msg_id: mesaj)); return (y.id, y.date.ToLocalTime()); }
            catch (Exception e) { RaporArsivi.Gunluk("Yanıt yazılamadı: " + e.Message); return (0, DateTime.MinValue); }
        }

        /// <summary>Telegram'dan çıkış yapar (oturum o cihazdan silinir).</summary>
        public async Task Cikis()
        {
            try { await Istemci().Auth_LogOut(); } catch { }
        }

        public void Dispose() { try { c?.Dispose(); } catch { } c = null; }
    }
}
