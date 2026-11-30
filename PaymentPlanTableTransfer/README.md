# Ödeme planı tabloları

Referans: [Yapı Kredi ana sayfasındaki paymentPlanDetail](https://www.yapikredi.com.tr/). Masaüstü görünümü 16 Kasım 2026 tarihinde açık ödeme planı üzerinden incelendi. Bu depoda `apply-calc` bileşeni bulunmadığı için, paylaşılan kodun yerine aktarılabilecek iki dosya hazırlanmıştır.

## Uygulama

1. [payment-plan-tables.cshtml.txt](Html/payment-plan-tables.cshtml.txt) içeriğini mevcut Razor görünümünüzde **ilk `apply-calc__plan-scroll` başlangıcından taksit tablosunun kapsayıcı kapanışına kadar** olan bölümle değiştirin. Dosya iki tabloyu ve aralarındaki mevcut ödemesiz dönem notunu içerir. `.txt` uzantısı bu örnek projede parçanın bağımsız bir Razor görünümü olarak derlenmesini önler; içeriği mevcut `.cshtml` dosyanıza yapıştırın.
2. [apply-calc-plan-tables.css](Web/wwwroot/css/components/apply-calc-plan-tables.css) içeriğini mevcut CSS dosyanızın **sonuna** ekleyin veya bu dosyayı mevcut hesaplayıcı CSS'inden **sonra** yükleyin. Eski tablo kuralları bu dosya tarafından geçersiz kılınır.

```html
<link rel="stylesheet" href="~/css/components/apply-calc-plan-tables.css" asp-append-version="true" />
```

Modal kabuğu, başlık, uyarı metinleri, butonlar, hesaplama ve servis kodu için değişiklik gerekmez. Üretimde kullanılacak dosyalarda JavaScript yoktur. Tüm mevcut `Localizer.Get` anahtarları ve `data-plan-*` alanları korunur; `<tbody data-apply-calc-plan-rows></tbody>` boş bırakılmıştır. Servis aynı sıradaki sekiz hücreyi üretmeye devam eder; satır veya hücrelere ek sınıf eklemek gerekmez.

## Görünüm ve responsive davranış

- Taksit başlığı `#0ca2f2`, beyaz 12px/700 metin; gövde 13px/400 ve `#282828`.
- Çift numaralı satırlar `#eef6fb`; özet etiketleri `#2f7ed8`. Hücre aralarında çizgi yoktur; dış çizgiler `#ebebeb` ve üst köşeler 6px'tir.
- Hücre boşluğu `12px 10px`, gövde satır yüksekliği `1.4`, harf aralığı `-0.2px`.
- Referansın Ubuntu fontu kullanılır. Hedef projenizde Ubuntu zaten yüklüyse aynı font uygulanır; değilse mevcut font yüklemenize ekleyin. Font dosyası veya genel sayfa stili bu pakete eklenmemiştir; CSS'te Arial/sans-serif yedeği vardır.
- Dar alanda özet 640px, taksit tablosu 960px altına sıkışmaz; her tablo kendi kapsayıcısında yatay kayar. Dört ve sekiz sütun korunur, sayfa yatay taşmaz. Tutar, tarih ve birimler bölünmez; uzun kampanya/kredi türü metinleri sarılır.
- Kaydırma alanları klavyeyle odaklanabilir. Sabit yükseklik veya satır sınırı yoktur; servis kaç taksit döndürürse tamamı gösterilir.

## Önizleme

Depo kökünden:

```powershell
node PaymentPlanTableTransfer/Preview/server.mjs
```

[Yerel önizlemeyi açın](http://127.0.0.1:4173/Preview/index.html). Bu ekran gerçek Razor parçasını ve üretim CSS'ini okur; örnek veriler yalnızca önizleme içinde doldurulur. Eski CSS de önce yüklenerek çakışmalar kontrol edilir. `Preview` klasörü hedef uygulamaya taşınmaz.

Üstteki kontrollerden 0, 1, 12 veya 120 satır, ödemesiz dönem notu ve uzun kampanya metni seçilebilir. Örnek: `?rows=120&deferred=1&long=1`. Bu veriler örnek görünüm verileridir, kredi hesabı değildir.

## Doğrulama

Tarayıcıda 320, 390, 768, 1024 ve 1440px ekran genişlikleri kontrol edildi; sayfanın `scrollWidth` ve `clientWidth` değerleri eşitti. 0, 1, 12 ve 120 satır, uzun kampanya ve görünür/gizli ödemesiz dönem notu denendi. Klavyeden sağ ok ile taksit kapsayıcısının yatay kaydığı doğrulandı; önizlemede konsol hatası görülmedi.

1080px tablo genişliğinde taksit tablosunun sekiz sütununun genişlikleri canlı referansla aynı ölçüldü. Başlık yüksekliği 39px, gövde satırları yaklaşık 42.19px, yedi satırlık özet yaklaşık 297.31px'tir. Hedef projeye aktarım sonrasında modalın gerçek kullanılabilir genişliği ve Ubuntu fontunun yüklenmesi görünümü etkiler.
