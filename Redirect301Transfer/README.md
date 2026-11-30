# Kentico 13 için 404 sonrası 301 yönlendirmesi

## 1. Custom Table oluştur

Kentico yönetiminde **Custom tables → New custom table** ile tabloyu oluştur. Görünen adı **301 Redirect**, namespace değeri `YkbYapikredi`, adı `Redirect301` olsun. Live site kodu tabloyu `YkbYapikredi.Redirect301` sınıf adıyla okur. Sihirbazda tabloyu ilgili siteye ata.

| Alan adı | Tip | Zorunlu | Örnek |
| --- | --- | --- | --- |
| From | Text (512) | Evet | /bireysel/eski-kredi |
| To | Text (512) | Evet | /bireysel/ihtiyac-kredisi |

Kentico'nun oluşturduğu `ItemID` gibi sistem alanlarını koru. Editörün yöneteceği iki alan `From` ve `To`. **Custom table data → 301 Redirect** ekranından kaynak başına bir satır gir. Hedef olarak doğrudan yayındaki son sayfanın yolunu kullan.

## 2. Middleware'i live site'a ekle

`Web/Middleware/NotFoundRedirectMiddleware.cs` dosyasını ASP.NET Core **live site** projesindeki `Middleware/` klasörüne kopyala. Kentico servisleriyle gelen `IProgressiveCache` kullanılır. Ek servis kaydı veya üretilmiş custom table sınıfı gerekmez.

`Program.cs` veya `Startup.Configure` içinde middleware'i aşağıdaki sırayla kaydet. Uygulamada özel hata sayfası zaten kayıtlıysa mevcut satırın hemen altına yalnızca `UseMiddleware` satırını ekle. Varsa `UsePathBase` bu ikisinden önce çalışmalı.

```csharp
app.UseStatusCodePagesWithReExecute("/error/{0}"); // Mevcut özel hata sayfası
app.UseMiddleware<YkbYapikredi.Web.Middleware.NotFoundRedirectMiddleware>();
// Mevcut Kentico, routing ve endpoint middleware'leri devam eder.
```

Bu sıralamayla endpoint boş bir 404 döndüğünde yönlendirme kararı özel hata sayfası çizilmeden verilir. Endpoint kendi 404 gövdesini doğrudan yazıyorsa middleware durum kodunu ve `Location` başlığını başlıklar gönderilmeden hemen önce ayarlar. Bu durumda endpoint'in yazdığı gövde yanıtta kalabilir.

## Eşleşme ve önbellek

- Çalışan bir sayfa, yolu tabloda bulunsa bile normal yanıtını verir. Diğer durum kodları için de yönlendirme tablosu okunmaz.
- Eşleşme uygulama köküne göre yapılır. `From` başında `/` isteğe bağlıdır. Yolun büyük/küçük harf farkı yok sayılır, sondaki `/` ise eşleşmenin parçasıdır. Örneğin `krediler/` → `/krediler` kaydı `/krediler/` isteği 404 döndüğünde çalışır.
- Parametreli bir istekte önce yol ve query string birlikte aranır. Parametrelerin sırası, büyük/küçük harfi ve URL kodlaması eşleşmeye dahildir. Eşleşme yoksa aynı yolun parametresiz `From` kaydı denenir. Hedefe yalnızca `To` alanında yazılı parametreler gönderilir. `To` sonundaki `/` korunur. `To` değeri `/` ise hedef uygulamanın ana sayfasıdır. Sanal dizin kullanılıyorsa tüm hedeflere `PathBase` eklenir.
- İlk 404 iki alanı tek sorguda okur. Aynı uygulama sunucusundaki sonraki 404'ler, kayıt bulunsa da bulunmasa da, bellekte ortalama O(1) maliyetle aranır. Bu okuma modeli için ayrıca SQL indeksi oluşturmak gerekmez.
- Kentico üzerinden satır ekleme, güncelleme veya silme, `customtableitem.ykbyapikredi.redirect301|all` bağımlılığını geçersiz kılar. Sonraki 404 listeyi yeniden yükler. Önbellek süresi 60 dakikadır. Admin ve live site ayrı çalışıyorsa değişikliğin diğer sunuculara iletilmesi Kentico web farm senkronizasyonuna bağlıdır.
- Geçersiz veya site dışı hedefler atlanır. Aynı kaynaktan birden fazla geçerli kural varsa ya da kaynak kendisini hedefliyorsa o yol 404 kalır. Tablo okunamazsa hata loglanır ve mevcut 404 akışı devam eder.

## Ortamda doğrulama

### Mevcut yönlendirmeleri JSON dosyasından aktarma

1. Güncel `Web/Controllers/Redirect301ImportController.cs` ile `Web/Middleware/NotFoundRedirectMiddleware.cs` dosyalarını live site projesindeki karşılıklarına kopyala. Controller, middleware ile aynı path doğrulamasını kullanır.
2. Live site projesindeki `wwwroot/redirects.json` dosyasını UTF-8 olarak kaydet. Örnek içerik `[{"from":"krediler/","to":"/krediler"}]`. `From` ve `To` alan adları büyük veya küçük harfle yazılabilir. Bu örnekte tabloya kaynak `krediler/`, hedef `/krediler` olarak yazılır.
3. Projeyi **Development** ortamında çalıştır. Sitenin localhost adresinde `/local-tools/redirect301-import` yolunu aç ve **Yönlendirmeleri aktar** düğmesine bas. Veriler o uygulamanın bağlı olduğu Kentico veritabanına yazılır.
4. Yanıtta `eklenen`, `tablodaMevcut` ve `dosyadaTekrar` sayılarını kontrol et. Tabloda kaynak zaten varsa mevcut hedef korunur. Aynı dosyayı tekrar çalıştırdığında `eklenen` sıfır olur.

Dosyanın tamamı yazma işleminden önce kontrol edilir. Geçersiz satır veya aynı kaynak için iki farklı hedef bulunursa satır sırası döner. Kayıtlar tek veritabanı transaction'ında eklenir.

### HTTP yanıtlarını kontrol etme

Örnek satırı ekledikten sonra eski yolun gerçekten 404, yeni yolun ise 200 dönen bir sayfa olduğundan emin ol. Aşağıdaki istekleri sitenin kendi adresiyle çalıştır.

```powershell
curl.exe -I "https://site-adresi/bireysel/eski-kredi?utm_source=test"
curl.exe -I "https://site-adresi/bireysel/ihtiyac-kredisi"
curl.exe -I "https://site-adresi/kayitsiz-bir-yol"
```

İlk istek **301** ve `Location: /bireysel/ihtiyac-kredisi`, ikinci istek **200**, üçüncü istek **404** dönmeli. Admin panelinden `To` değerini değiştirip ilk komutu tekrarladığında yeni hedefi görebilirsin.
