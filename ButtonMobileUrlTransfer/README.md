# ButtonComponent güncellemeleri

Etiketleri Türkçe/İngilizce baş harflere dönüştürmek için **[BUTTON-LABEL-CASE.md](BUTTON-LABEL-CASE.md)**: yerelde açılan özel URL, tüm belgeler için önce/sonra raporu, `ATM` istisnası ve doğrulanan staging görevleriyle toplu güncelleme.

Animasyonlu mobil buton için **[ANIMATED-BUTTON.md](ANIMATED-BUTTON.md)**: mevcut ButtonComponent’e `animated-cta` görünümü eklenir; tam mapper/view/CSS/JS dosyaları, orijinal Lottie verisi ve Kentico/bundle kurulum adımları bu pakettedir.

## MobilUrl güncellemesi

Bu klasördeki Web dosyalarını gerçek Kentico MVC projesindeki aynı hedeflere kopyalayın:

- `Web/Views/Shared/Components/_ButtonComponent.cshtml`
- `Web/Views/Shared/Components/_SubBannerComponent.cshtml`
- `Web/wwwroot/js/button-modals.js` (mevcut buton JS dosyanızın içeriğini bununla değiştirin; ikinci kopya eklemeyin). Mevcut bundle girdiniz `js/button-modals.js` olarak kalır. Önceki bağlantılar için `components/button-modal.js` de aynı içerikle korunmuştur; ikisini birlikte bundle'a eklemeyin.

Minifier'ın kapsam dışındaki WeakMap referansını kaybetmesiyle oluşan `i is not defined` hatasına karşı `linkState` artık modül kapsamından WeakMap veya media-query değişkeni yakalamaz. Normal URL `data-url` üzerinde korunur, ekran ölçümü `isDesktop()` ile yapılır. Dosyada blok kapsamlı `let`/`const` veya arrow function sözdizimi kullanılmaz. Kullanılan WebOptimizer/minifier kurulumu bu repoda bulunmadığından minify edilmiş çıktı hedef uygulamada doğrulanmalıdır.

JS'i mevcut bundle girdisine dahil edip bundle'ı yeniden oluşturun. Sayfaya ayrıca script etiketi eklemeyin. Razor değişikliği de gereklidir: `MobilUrl`, `data-mobile-url` üzerinden tarayıcıya aktarılır. `~/` ile başlayan her iki URL de Razor'da uygulama köküne göre çözümlenir.

URL katmanı `window.YkbButtonLinks` ile bağımsız başlatılır. Eski kod `YkbButtonModalInitialized` veya `YkbButtonMobileUrlsInitialized` bayrağını daha önce ayarlamış olsa bile yeni URL katmanı çalışır; modal dinleyicileri ikinci kez kurulmaz. Bundle'da yine tek buton scripti bulundurun; bu uyumluluk kontrolü eski scriptin kaldırılması yerine geçmez.

URL açan normal tıklamalar capture aşamasında ele alınır. Seçilen adres doğrudan `location.assign`, `window.open` veya mevcut popup fonksiyonuna verilir. Bu butonlarda URL yönlendirmesini tek dinleyici yönetir (`preventDefault` ve `stopImmediatePropagation`); daha sonraki element/document click dinleyicileri çalışmaz. Bu nedenle bu butonlara özel başka click işlemleriniz varsa bunların da bu ortak işleyiciyle bütünleştirilmesi gerekir. İlgisiz bağlantılar ve modal açma dalı bu durdurmadan etkilenmez. Ctrl/Cmd/Shift/Alt tıklamalarında href güncellenir ve tarayıcının doğal davranışı sürer.

Gönderdiğiniz model ve mapper zaten `MobilUrl` alanını içeriyor; ikisinde de değişiklik gerekmiyor. Yeni CMS alanı, DI kaydı, modal mapper veya layout değişikliği gerekmiyor. Generated Kentico sınıflarını elle düzenlemeyin.

SubBanner modeli zaten `MobilLink` içeriyor. Mapper'da bu alan yoksa model oluşturulan bölüme `MobilLink = ComponentFields.String(node, "MobilLink"),` ekleyin. SubBanner CSHTML'si bunu aynı `data-mobile-url` niteliğine aktarır; ayrı JS gerekmez.

| Ekran / hedef | Kullanılacak adres |
| --- | --- |
| 992px ve üzeri, URL açan hedefler | Url |
| 992px altı, URL açan hedefler | MobilUrl doluysa MobilUrl; boş/boşluksa Url |
| `_modal` | Seçili modal; MobilUrl kullanılmaz |

URL açan hedefler mevcut enum değerleriyle `_self`, `_blank`, `_popupwindow` şeklindedir. Pencere boyutu değiştiğinde masaüstü URL'si korunur ve geri yüklenir.

## Yüklenen kodu ve seçilen URL'yi doğrulama

Bundle yeniden oluşturulup sayfa tamamen yenilendikten sonra Console'da:

```javascript
console.log(typeof window.YkbButtonLinks); // object olmalı
console.table([...document.querySelectorAll('[data-ykb-button]')].map(b => ({
    text: b.textContent.trim(),
    mobileUrl: b.getAttribute('data-mobile-url'),
    ...(window.YkbButtonLinks ? window.YkbButtonLinks.inspect(b) : {})
})));
```

`undefined`, başlatmanın tamamlanmadığını gösterir; dosya yüklenmemiş veya çalışırken hata almış olabilir. Önce Console hatalarını, ardından bundle girdisini ve script yüklenmesini kontrol edin. `object` durumunda `url` seçilen adresi, `mobile` ise ekranın 992px altında olup olmadığını gösterir. `/asd-desktop` ve `/asd-mobil` örneğinde mobilde `url: /asd-mobil` beklenir. Doğru adres seçilip navigasyondan sonra farklı adrese gidiliyorsa Network üzerinden sunucu yönlendirmelerini de kontrol edin.

Mevcut modal gösterme/gizleme, manuel tekrar açma, ilk görülmemiş otomatik modal, `shown.bs.modal` cookie kaydı, 1 yıllık cookie süresi ve popup ölçüleri korunmuştur. Paylaşılan metinde yorum satırına birleşmiş `const autoButton` ve popup engellenmesi durumundaki `window.location.assign(url)` ifadeleri ayrı kod satırları olarak yazılmıştır.

## Kontrol

`node ButtonMobileUrlTransfer/Tests/client-tests.cjs`

Test için `jsdom` gerekir. Testler kaynak JS'i çalıştırarak mobil/masaüstü URL seçimini, geri dönüşü, hedefleri, ekran değişimini, modal/cookie ve popup davranışlarını kontrol eder. Bu repo gerçek Kentico çözümü olmadığı için Kentico/Razor derleme kontrolü hedef projede yapılmalıdır.
