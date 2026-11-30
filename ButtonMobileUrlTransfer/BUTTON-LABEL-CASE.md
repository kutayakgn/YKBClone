# ButtonComponent Label alanlarını baş harflere dönüştürme

Kentico Xperience 13 **ASP.NET Core** projesinde yerelde çalıştırılacak geçici controller. `tr-TR` ve `en-US` kültürlerinde, yayınlanmış `YkbYapikredi.ButtonComponent` belgelerinin yalnızca tamamı büyük harfli `Label` değerlerini dönüştürür. Her kelimenin ilk harfi büyük, diğer harfleri küçük olur; bağımsız `ATM` sözcüğü büyük kalır.

## Kopyalanacak dosya

| Dosya | Gerçek projedeki hedef |
| --- | --- |
| [ButtonLabelCaseController.cs](Web/Controllers/ButtonLabelCaseController.cs) | Web / Controllers |

Yalnızca controller dosyasını kopyalayın. `ButtonLabelCase` dönüşüm sınıfı controller'ın içinde bulunur; ayrı yardımcı dosya veya Application projesine referans gerekmez. Ayrı view, JavaScript, servis veya DI kaydı gerekmez; controller kendi HTML raporunu üretir.

Bu depodaki örnek MVC uygulamasında Kentico veritabanı bağlantısı yoktur. Dosyayı mevcut Kentico başlangıç ayarlarınızın ve bağlantınızın çalıştığı **gerçek Web projesine** taşıyın. Örnek deponun `YKBClone.csproj` dosyasını taşımayın. Kentico paket sürümlerinizi değiştirmeyin.

## Çalıştırma

1. Uygulamayı yerelde `ASPNETCORE_ENVIRONMENT=Development` ile açın.
2. Controller'daki `PageTypeClassName` mevcut page type code name'inizle eşleşmelidir. Boş `TargetSiteName`, Kentico'nun mevcut site bağlamını kullanır. Localhost'ta site çözümlenemiyorsa bu sabite sitenin **code name** değerini yazın.
3. Kaynak sitenizde **Settings → Versioning & Synchronization → Staging → Log content changes** açık ve bu siteye ait en az bir staging hedef sunucusu etkin olmalıdır. Controller mevcut ayarları kontrol eder; değiştirmez. [Kentico staging ayarları](https://docs.kentico.com/13/configuring-xperience/managing-sites/configuring-settings-for-sites/settings-versioning-synchronization/settings-staging).
4. Uygulamanızın kendi adresi/portunda şu yolu açın:

```text
https://localhost:<uygulamanın-portu>/local-tools/button-label-case
```

GET isteği önizlemedir; veritabanına yazmaz. Sayfada değişecek **bütün belgeler**, kültür, DocumentID, NodeID, sayfa yolu, mevcut etiket ve yeni etiket gösterilir. Aynı etikete sahip 100 ayrı belge varsa 100 ayrı satır görünür; `Distinct(Label)` kullanılmaz.

Listedeki **“butonu güncelle ve staging görevlerini oluştur”** düğmesi aynı controller'ın `/apply` POST metodunu çalıştırır. Sonuç HTML sayfasında bütün satırların **önceki değeri, yeni değeri, veritabanından okunan kaydedilmiş değeri ve staging TaskID'leri** kalır. Gösterim 50/100 satırla sınırlandırılmaz.

Önizleme 30 dakika geçerlidir ve antiforgery token içerir. İçerik önizlemeden sonra değişirse yazma yapılmaz; sayfayı yenileyerek güncel listeyi inceleyin. İşlem bitince raporu tarayıcıdan kaydedebilirsiniz. Yeniden önizleme açıldığında artık uygun biçimde olan etiketler değişiklik listesine girmez.

Araç yalnız `Development` ortamında ve loopback IP'den gelen isteklerde açılır; diğer durumlarda 404 döner. Bu yerel bakım işleminin Kentico kimliği `UserInfoProvider.AdministratorUser` ile alınan yönetici hesabıdır; kullanılan kullanıcı adı raporda gösterilir. İşlemden sonra geçici controller'ı kaldırabilirsiniz.

## Dönüşüm örnekleri

| Kültür | Önce | Sonra |
| --- | --- | --- |
| tr-TR | HEMEN BAŞVUR | Hemen Başvur |
| tr-TR | KURUMSAL İNTERNET ŞUBESİ | Kurumsal İnternet Şubesi |
| tr-TR | ŞİFRE AL ŞİFREMİ UNUTTUM | Şifre Al Şifremi Unuttum |
| tr-TR | EN YAKIN ŞUBE & ATM | En Yakın Şube & ATM |
| tr-TR | HESAPLA | Hesapla |
| tr-TR | YAPI KREDİ MOBİL İNDİR | Yapı Kredi Mobil İndir |
| tr-TR | HİSSE SENEDİ AL/SAT | Hisse Senedi Al/Sat |
| tr-TR | HEMEN DÖVİZ AL/SAT | Hemen Döviz Al/Sat |
| en-US | RETAIL INTERNET | Retail Internet |
| en-US | BANKING GET PASSWORD | Banking Get Password |
| en-US | CORPORATE INTERNET BANKING | Corporate Internet Banking |
| en-US | RETAIL INTERNET BANKING | Retail Internet Banking |
| en-US | GET PASSWORD | Get Password |
| en-US | RETAIL PASSWORD | Retail Password |
| en-US | CORPORATE PASSWORD | Corporate Password |

`CultureInfo` açıkça belgenin kültüründen seçilir; sunucunun geçerli kültürüne bağlı değildir. Türkçe `I → ı`, `İ → i` dönüşümleri korunur. `ToTitleCase`, tamamen büyük sözcükleri kısaltma kabul ettiği için önce o kültürle küçük harfe çevirme uygulanır. [Microsoft TextInfo.ToTitleCase](https://learn.microsoft.com/en-us/dotnet/api/system.globalization.textinfo.totitlecase).

En az bir harf bulunmalı ve bütün harfler büyük olmalıdır. Küçük/karışık harf içeren etiketler, boş değerler ve yalnız rakam/sembol içeren metinler değişmez. Rakamlar, semboller ve mevcut boşluklar korunur. `ATM` istisnası sözcük sınırlarında uygulanır; `PLATFORM`, `ATMLER`, `ATM2` içindeki harfler istisna sayılmaz. Zaten yalnızca `ATM` olan etiket için gereksiz update/staging kaydı üretilmez.

## Yayın, workflow ve staging

- Sorgu kullanıcının verdiği `.Published()` kapsamını korur; yalnız mevcut sitenin gerçek `tr-TR` ve `en-US` çevirileri alınır. Başka kültüre fallback veya eksik çeviri oluşturma yoktur.
- Tüm coupled alanlar yüklenir; `DocumentHelper.UpdateDocument(page, tree, "Label")` ile yalnız Label açıkça güncellenir. Güncelleme için son sürüm yeniden okunur. [Kentico UpdateDocument API](https://devnet.kentico.com/docs/13_0/api/html/M_CMS_DocumentEngine_DocumentHelper_UpdateDocument.htm).
- Temiz, yayındaki workflow/versioning belgelerinde yeni sürüm için checkout → update → checkin → publish uygulanır ve yayınlanmış etiket doğrulanır. Mevcut checkout, taslak veya linked page adayları raporda engel olarak gösterilir; hiçbiri sessizce atlanıp kısmi toplu işlem yapılmaz. Linked page için kaynak belge/bağlantı durumunu önce çözümleyin. [Kentico workflow ve sürüm örnekleri](https://docs.kentico.com/13api/content-management/page-workflow-and-versioning).
- `TreeProvider.LogSynchronization` ve `CMSActionContext.LogSynchronization` açıktır. Asenkron işlemler kapalıdır. Normal Kentico güncelleme/yayın API'si staging görevi oluşturur; ayrıca elle ikinci görev loglanmaz.
- Her belge için önce mevcut en büyük TaskID alınır. Güncellemeden sonra, aynı site ve DocumentID için bundan büyük **yeni, veritabanında bulunan** staging görevleri aranır. Bütün belgeler işlendiğinde etiketler ve görevler tekrar doğrulanır. Kentico eski görevleri birleştirebildiğinden görev sayısının belge sayısıyla birebir eşit olması gerekmez.
- Label ve staging yazımları aynı `CMSTransactionScope` içindedir. Bir etiket doğrulanamazsa, workflow yayın adımına ulaşamazsa veya yeni staging görevi bulunamazsa işlem hata verir ve bu çalıştırmadaki veritabanı değişiklikleri geri alınır. Başarılı tamamlanma dışında rapor “güncellendi” göstermez.

Controller hedef sunuculara senkronizasyon çağrısı yapmaz. Projenizde staging görevlerini anında gönderen özel event handler'ları varsa bunlar görevleri tüketebilir; bu araç görev bulunamadığında işlemi başarısız sayar. Harici sistemlere zaten yapılmış gönderimler veritabanı transaction'ıyla geri alınamaz.

## Doğrulama

Controller'ın içindeki metin dönüşümü için 71 test geçti: gönderdiğiniz 29 Türkçe ve 7 İngilizce örneğin tamamı, Türkçe I/İ, ATM sınırları, boş/rakam değerler, Unicode harfler, boşluk ve noktalama, kültür bağımsızlığı ve tekrarlı çalıştırma.

```powershell
dotnet run --project ButtonMobileUrlTransfer/Tests/LabelCase/LabelCase.csproj
```

Tek controller dosyası, makinede önceden bulunan gerçek **Kentico 13.0.215 / net8.0** kütüphaneleriyle derlendi. Kontrol projesi paket sürümü değiştirmez ve veritabanına bağlanmaz:

```powershell
dotnet build ButtonMobileUrlTransfer/Tests/ControllerBuild/ControllerBuild.csproj
```

Kentico cache yolunuz farklıysa `-p:Kentico13LibraryPath=<CMS.DocumentEngine.dll bulunan klasör>` parametresi kullanılabilir. Gerçek Kentico veritabanına yazma ve staging kaydı üretme burada çalıştırılmadı; bunlar controller'ın yerel uygulamanızdaki POST işlemi sırasında doğrulanır. `Tests` klasörü hedef uygulamaya taşınmaz.
