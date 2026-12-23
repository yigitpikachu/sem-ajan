# Tasarım sistemi

Yön: genelde **Masa** (sakin, düz, tablo ve ayrıntı paneli). **Sem Paylaş** sayfası ve **dosya kabulü** Gündem (tek işe odaklı, biraz daha büyük yazı). Bu belge kodun özetidir; değerlerin kaynağı `src/Sem/Arayuz/Tema.cs`.

## İlkeler

1. Pencere, kullanıcının o an yapacağı işi öne çıkarır. Bir ekranda tek ana (mavi) düğme olur.
2. Kart yerine boşluk ve ince çizgi kullanılır. Gradyan, süs ve gereksiz animasyon yok.
3. Renk yalnız anlam taşır; hiçbir durum yalnız renkle anlatılmaz, yanında yazı ya da simge vardır.
4. Uygulama bilmediğini söyler: okunamadı, kapalı, eski ölçüm ve sorun ayrı ayrı yazılır.
5. Geri alınamayan işlem ne olacağını yazan bir pencerede sorulur. "…" ile biten düğme bir pencere açar.
6. Pencereye özel renk, yazı boyutu ya da ölçü yazılmaz.

## Renk (`Renk`)

| Ad | Değer | Kullanım |
|---|---|---|
| Mavi | #1C8FD0 | Ana düğme, açık anahtar, işaret kutusu dolgusu. Yazıda kullanılmaz |
| Vurgu | #0B66A3 | Mavi yazı, bağlantı, odak halkası, seçili satır çubuğu |
| VurguZemin | #E5F0F8 | Seçili satır, seçili sekme |
| Yazi, Yazi2, Yazi3 | #1A1D21, #535A64, #69717C | Ana, ikincil ve en soluk yazı |
| Zemin, YanMenu, Alan | #FFFFFF, #F4F6F8, #EFF2F5 | Sayfa, yan menü, pasif yüzey |
| Cizgi, CizgiKoyu, AlanKenar | #E4E7EB, #D0D5DB, #B9C1CA | Ayraç, düğme kenarı, yazı alanı kenarı |
| Yesil, Turuncu, Hata | #2E9E52, #D98200, #C62F28 | Durum noktası ve dolgu |
| …Koyu, …Zemin | | Aynı durumun yazısı ve uyarı zemini |

Bilinen istisna: beyaz yazılı mavi düğmenin karşıtlığı yaklaşık 3,6:1'dir. Osman düğmelerin şimdiki açık mavide kalmasını istedi; bu yüzden düğme yazısı kalındır. Diğer yazılar en az 4,5:1 hedefler.

## Yazı (`Tema.Pt`)

Segoe UI Variable Text, yoksa Segoe UI. Boyut punto olarak: Etiket 8,25, İkincil 9, Gövde 9,75, Okuma 10,5 (gönderme ve alma pencereleri), Başlık 11,25, Büyük 14, İri 16,5. Tek istisna uzaktan okunan tam ekran duyurudur.

## Ölçü (`Olcu`)

Düğme 28, küçük düğme 26, tablo satırı 28, liste satırı 32, araç çubuğu 46, yan menü 184, ayrıntı paneli 272, sayfa kenar boşluğu 16. Köşe: 6 denetim, 8 kart, 10 pencere. Bütün ölçüler `Tema.S()` ile ölçeklenir.

Pencere içeriği kadar geniştir: soru ve kısa form 340-480, sekmeli ayar 480-520, liste 560-780, iki bölmeli iş 860-960, ana pencere 1040x620. Köşe kartı 340.

### Cam (`Arayuz/Cam.cs`)

Yalnız çerçevede kullanılır: başlık şeridi, yan menü, yüzen çubuk, düğme parlaklığı. Liste, form ve okunan metnin altına konmaz; yazı her zaman düz zemindedir.

## Ortak parçalar

| Parça | Dosya | Ne zaman |
|---|---|---|
| `ModernForm` | Arayuz/Kontroller.cs | Her pencere: başlık, içerik, sabit düğme şeridi |
| `Buton`, `Giris`, `FormAlan`, `Anahtar`, `Segmentli`, `Adim` | Kontroller.cs, RaporPencereleri.cs | Form. Hata alanın altında yazar |
| `TabloKutusu`, `SekmeSeridi` | Yonetici/Tablo.cs | Kayıt listeleri. Başlığa basınca sıralanır, kesilen hücre ipucunda tam yazar |
| `Denetci` | Yonetici/PcListesi.cs | Seçilen kaydın ayrıntısı ve işlemleri. Dar pencerede kalkar |
| `SonucBasligi`, `BosDurum`, `RaporAlt` | TeshisFormu.cs, RaporListesi.cs | Sonuç cümlesi, boş/yükleniyor/hata durumu, durum çubuğu |
| `IUstluSayfa` | SaglikFormu.cs | Ana pencereye gömülen sayfa; düğmeleri üst şeride koyar |
| `AyarSayfasi`, `AyarGrubu`, `AyarSatiri` | AyarPencereleri.cs | Ayar ekranları |
| `CizimListesi` (`KayitListesi`, `GelenListesi`) | Yonetici/Bilesenler.cs, Gelenler.cs | Günlere ayrılan kayıtlar |
| `TekrarAlani` | Yonetici/YedekVeTekrar.cs | Haftalık tekrar: gün, saat, son tarih |
| `MesajKutusu` | Arayuz/MesajKutusu.cs | Bilgi, soru ve seçim |

## Davranış

- Denetimlerin üzerinde, basılı, odaklı, seçili ve pasif hâli vardır. Odak halkası klavyeyle gezerken görünür.
- Klavye: Tab sırası görsel sıradır; tabloda oklar, Enter açar, sağ tık menüsü Shift+F10 ile de açılır; Esc kapatır.
- Sık yapılan işlerde ve klavyede animasyon yok; diğerleri 200 ms'yi geçmez.
- Uzun iş arka planda yürür; düğme pasifleşir ve ne yapıldığı yazılır.
- Pencere ekrana sığar: içerik kayar, düğmeler yerinde kalır. En küçük hedef 1366x768, %125.
- Uzun dosya adı ortadan kısalır, uzantısı kaybolmaz.

## Dil

- Kısa, tam cümle. İç terim yok (hizmet, komut, ajan yerine bilgisayar ve Sem Ajan).
- Aynı iş her yerde aynı adla: Ekranı gör, Toplantı modu, Sem Paylaş.
- Yalnız bakılan pencerede "Kapat", yarım işte "Vazgeç".
- Ada ya da saate ek takılmaz ("Kesinti başlangıcı: Bugün 12:30"). Tarih: Bugün 14:05, Dün 09:10, 12 Kas 08:30.
