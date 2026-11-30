using System.Globalization;
using ButtonLabelCase = YkbYapikredi.Web.Controllers.ButtonLabelCaseController.ButtonLabelCase;

var count = 0;
void Convert(string source, string culture, string expected)
{
    if (!ButtonLabelCase.TryConvert(source, culture, out var actual) || actual != expected)
        throw new Exception($"{culture}: {source}; expected {expected}; actual {actual}");
    if (ButtonLabelCase.TryConvert(actual, culture, out var again) || again != actual)
        throw new Exception("Conversion is not idempotent: " + actual);
    count++;
}
void Unchanged(string? source, string culture, bool allUppercase = false)
{
    if (ButtonLabelCase.IsAllUppercase(source!) != allUppercase)
        throw new Exception("Incorrect uppercase detection: " + source);
    if (ButtonLabelCase.TryConvert(source!, culture, out var actual) || actual != source)
        throw new Exception("Non-candidate was changed: " + source);
    count++;
}

var turkish = new (string Before, string After)[]
{
    ("HEMEN BAŞVUR", "Hemen Başvur"),
    ("KURUMSAL İNTERNET ŞUBESİ", "Kurumsal İnternet Şubesi"),
    ("ŞİFRE AL ŞİFREMİ UNUTTUM", "Şifre Al Şifremi Unuttum"),
    ("EN YAKIN ŞUBE & ATM", "En Yakın Şube & ATM"),
    ("HESAPLA", "Hesapla"),
    ("YAPI KREDİ MOBİL İNDİR", "Yapı Kredi Mobil İndir"),
    ("BİREYSEL İNTERNET ŞUBESİ", "Bireysel İnternet Şubesi"),
    ("KART İŞLEMLERİM", "Kart İşlemlerim"),
    ("HEMEN HESAP AÇ", "Hemen Hesap Aç"),
    ("EN YAKIN ŞUBE NEREDE?", "En Yakın Şube Nerede?"),
    ("GÜVENLİ ALIM SATIM", "Güvenli Alım Satım"),
    ("YAPI KREDİLİ OL", "Yapı Kredili Ol"),
    ("İHALEYE KATILIM", "İhaleye Katılım"),
    ("HEMEN ÜYE OL", "Hemen Üye Ol"),
    ("WORLD MOBİL İNDİR", "World Mobil İndir"),
    ("HEMEN ÖDE", "Hemen Öde"),
    ("TALİMAT VER", "Talimat Ver"),
    ("HİSSE SENEDİ AL/SAT", "Hisse Senedi Al/Sat"),
    ("PİYASA TAKİP LİSTEME EKLE", "Piyasa Takip Listeme Ekle"),
    ("PİYASA TAKİP LİSTEME GİT", "Piyasa Takip Listeme Git"),
    ("HALKA ARZ TAKVİMİ", "Halka Arz Takvimi"),
    ("KAMPANYAYI İNCELE", "Kampanyayı İncele"),
    ("HEMEN DÖVİZ AL/SAT", "Hemen Döviz Al/Sat"),
    ("VİDEO İÇİN TIKLA", "Video İçin Tıkla"),
    ("DETAYLI BİLGİ", "Detaylı Bilgi"),
    ("İNTERNET ŞUBESİ", "İnternet Şubesi"),
    ("HEMEN ŞİFRE OLUŞTUR", "Hemen Şifre Oluştur"),
    ("HEMEN KAYIT OL", "Hemen Kayıt Ol"),
    ("HEMEN YAPI KREDİLİ OL", "Hemen Yapı Kredili Ol")
};
foreach (var (before, after) in turkish) Convert(before, "tr-TR", after);

var english = new (string Before, string After)[]
{
    ("RETAIL INTERNET", "Retail Internet"),
    ("BANKING GET PASSWORD", "Banking Get Password"),
    ("CORPORATE INTERNET BANKING", "Corporate Internet Banking"),
    ("RETAIL INTERNET BANKING", "Retail Internet Banking"),
    ("GET PASSWORD", "Get Password"),
    ("RETAIL PASSWORD", "Retail Password"),
    ("CORPORATE PASSWORD", "Corporate Password")
};
foreach (var (before, after) in english) Convert(before, "en-US", after);

Convert("I İ ISI İŞ", "tr-TR", "I İ Isı İş");
Convert("I INTEREST RETAIL", "en-US", "I Interest Retail");
Convert("  HEMEN\tBAŞVUR\r\nATM & ŞUBE 123!  ", "tr-TR", "  Hemen\tBaşvur\r\nATM & Şube 123!  ");
Convert("ATM / ATM-ŞUBE (ATM) [ATM]", "tr-TR", "ATM / ATM-Şube (ATM) [ATM]");
Convert("PLATFORM ATMLER ATM2 ATMLİK", "tr-TR", "Platform Atmler Atm2 Atmlik");
Convert("ATM'S LOCATION", "en-US", "ATM's Location");
Convert("ATM’S LOCATION", "en-US", "ATM’S Location");
Convert("GET/PASSWORD - OPEN_ACCOUNT", "en-US", "Get/Password - Open_Account");
Convert("NEW ATM & CORPORATE BANKING", "en-US", "New ATM & Corporate Banking");
Convert("KREDİ'NİN DETAYI", "tr-TR", "Kredi'nin Detayı");
Convert("𐐀𐐁 TEST", "en-US", "𐐀𐐩 Test");

foreach (var culture in new[] { "tr-TR", "en-US" })
{
    foreach (var value in new string?[] { null, "", " ", "123 & !", "Hemen Başvur", "HEMEN Başvur", "Merhaba", "Mixed123!" })
        Unchanged(value, culture);
    Unchanged("ATM", culture, allUppercase: true);
    Unchanged("A", culture, allUppercase: true);
    Unchanged("𐐨 TEST", culture);
}

var originalCulture = CultureInfo.CurrentCulture;
try
{
    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
    Convert("YAPI KREDİ MOBİL İNDİR", "tr-TR", "Yapı Kredi Mobil İndir");
    CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("tr-TR");
    Convert("RETAIL INTERNET BANKING", "en-US", "Retail Internet Banking");
}
finally { CultureInfo.CurrentCulture = originalCulture; }

Console.WriteLine($"{count} label conversion and uppercase detection cases passed.");
