# Staj Evrak Yönetim Sistemi

Öğrencilerin Ek-16 belgelerini ve bilgilerini gönderebildiği, yöneticilerin ise kayıtları ve karşılaştırma sonuçlarını inceleyebildiği bir web uygulamasıdır. Kocaeli Üniversitesi Programlama Laboratuvarı III dersi için yapılmıştır.

## Ekip

- Murat Uymaz
- Ahmet Melih Çalış
- Hatice Can

## Kullanılan teknolojiler

- C# ve .NET 10
- ASP.NET Core MVC
- Entity Framework Core ve SQLite
- DOCX okumak için Open XML, PDF ve görsellerden metin, tablo ve işaret kutusu okumak için Azure AI Document Intelligence (Layout modeli)
- PDF sayfalarını görüntülemek için PDFtoImage, dosya kontrolleri için PdfPig ve SkiaSharp
- HTML, CSS ve JavaScript

## Proje yapısı

```text
Controllers/       Sayfa ve istek işlemleri
Data/              Veritabanı bağlantısı ve migration dosyaları
Filters/           Oturum ve rol kontrolleri
Models/            Kullanıcı, öğrenci ve belge modelleri
Services/          Belge okuma, karşılaştırma ve diğer işlemler
Views/             HTML içeren Razor sayfaları
wwwroot/           CSS ve JavaScript dosyaları
Database/          Yerel SQLite veritabanı
Uploads/Documents/ Yüklenen belgeler
Templates/         Ek-17 Excel şablonu
keys/              Yerel API anahtarları (Git'e eklenmez)
```

`Database` klasörü kurulumda oluşturulur, `Uploads/Documents` klasörü belge yüklenirken oluşturulur.

## Nesne yönelimli programlama

Projede nesne yönelimli programlamanın dört temel prensibinden yararlanılmıştır:

### Kalıtım

`Models/Student.cs` içindeki `Student` sınıfı, `User` sınıfından türetilmiştir. Böylece öğrenci, `User` içinde tanımlanan kullanıcı adı, e-posta, şifre hash'i ve rol gibi hesap bilgilerini kullanır. Öğrenci numarası, ad soyad ve bölüm gibi ek bilgiler `Student` sınıfında tutulur. `Data/StajDbContext.cs` içinde ortak kullanıcı bilgileri ve öğrenciye özel bilgiler ayrı tablolara eşlenmiştir.

`Services/DocumentReaders.cs` dosyasında `WordDocumentReader`, `PdfDocumentReader` ve `ImageDocumentReader` sınıfları da ortak `DocumentReader` sınıfından türetilmiştir.

### Kapsülleme

`Models/User.cs` içinde hatalı giriş sayısı ve hesap kilidi özel alanlarda tutulur. `FailedLoginCount` ve `IsLocked` özellikleri dışarıdan okunabilir, ancak `private set` kullanıldığı için dışarıdan doğrudan değiştirilemez.

`RegisterFailedLogin()` metodu hatalı giriş sayısını artırır ve sayı beşe ulaştığında hesabı kilitler. `ResetFailedLoginCount()` metodu başarılı girişte sayacı sıfırlar. Bu metotlar `Controllers/AccountController.cs` içindeki giriş işleminde kullanılır.

### Soyutlama

`Services/DocumentReaders.cs` içindeki soyut `DocumentReader` sınıfı, belge okuyucuları için soyut `Extensions` özelliğini ve `ReadAsync` metodunu tanımlar. Ortak `CanRead` metodu okuyucunun bir uzantıyı okuyup okuyamadığını söyler. `ReadAsync` metodunun içeriği bu sınıfta yazılmaz; Word, PDF ve görsel dosyalarının nasıl okunacağı ilgili okuyucu sınıflarında belirlenir.

### Çok biçimlilik

Üç okuyucu ortak `ReadAsync` metodunu kendi dosya türlerine göre uygular: `WordDocumentReader` DOCX dosyasını internete göndermeden Open XML ile okur, `PdfDocumentReader` PDF sayfalarını görsele çevirip Azure'a gönderir, `ImageDocumentReader` görseli doğrudan Azure'a gönderir.

`Services/DocumentReaderService.cs`, okuyucuları `List<DocumentReader>` içinde ortak türde tutar ve dosyanın uzantısını okuyabilen okuyucunun `ReadAsync` metodunu çağırır. Hangi okuyucunun çalışacağı çalışma anında belirlenir. Bu servis `Controllers/StudentController.cs` içindeki belge yükleme işleminde kullanılır.

Doğrulama kuralları da aynı yapıdadır. `Services/DocumentRules.cs` içindeki soyut `DocumentRule` sınıfı ortak `Check` metodunu tanımlar; `AcademicYearRule`, `SubmissionDeadlineRule`, `EmployerSectionRule`, `EmployerSignatureRule`, `EmployerStampRule` ve `EngineerCountRule` bu metodu kendi kuralına göre uygular. Öğrenci ve danışman onay kısmı kuralları ortak `EmptyApprovalAreaRule` sınıfından türeyen `StudentApprovalRule` ve `AdvisorApprovalRule` sınıflarıdır; böylece iki kademeli kalıtım da gösterilir. `DocumentFieldComparisonService` kuralları `List<DocumentRule>` içinde tutar ve hepsini ortak `Check` metoduyla çalıştırır.

## Belge okuma akışı

1. `AzureDocumentReaderService`, görseli Azure Document Intelligence'ın Layout modeline gönderir. Azure sayfadaki kelimeleri konumlarıyla, tabloları hücre hücre ve işaret kutularını döndürür.
2. `Ek16TableReader`, tablo hücrelerinde Ek-16 başlıklarını tanır ve her başlığı sağındaki hücreyle eşleyip "BAŞLIK: değer" satırları üretir.
3. `Ek16FieldExtractor` bu satırlardan alanları ayıklar. Sağlık yardımı seçeneği Azure'un işaret kutularından alınır.
4. `ApprovalAreaChecker`, kelime konumlarından öğrenci ve danışman onay kutularını ve işveren imza alanını bulur; piksellere bakarak onay kutularının boş olup olmadığını, imza ve kaşe bulunup bulunmadığını kontrol eder.
5. `DocumentFieldComparisonService`, okunan değerleri öğrenci formu ve CSV referansıyla karşılaştırır ve şartnamedeki kuralları uygular.

## Kurulum ve çalıştırma

Bilgisayarınızda **.NET 10 SDK** kurulu olmalıdır. Komutları projenin `.csproj` dosyasının bulunduğu klasörde çalıştırın.

1. Projeyi klonlayın ve proje klasörüne girin:

   ```bash
   git clone https://github.com/muratuymaz/staj-yonetim-sistemi.git
   cd staj-yonetim-sistemi
   ```

2. Paketleri indirin:

   ```bash
   dotnet restore
   ```

3. EF Core komutları için `dotnet-ef` kurulu değilse yükleyin:

   ```bash
   dotnet tool install --global dotnet-ef --version 10.0.13
   ```

4. Proje klasöründe `Database` klasörü yoksa oluşturun. Ardından veritabanını oluşturun ve uygulamayı başlatın:

   ```bash
   dotnet ef database update
   dotnet run -- --environment Development
   ```

5. Terminalde gösterilen yerel adresi tarayıcıda açın.

SQLite veritabanı her geliştiricinin bilgisayarında yerel olarak oluşur.

PDF ve görsellerin okunması için bir Azure AI Document Intelligence kaynağı gerekir. Kaynağın adresi ilk satırda, anahtarı ikinci satırda olacak şekilde `keys/azure-docintel.txt` dosyasına yazılır. Dosyanın yolu `AzureDocumentIntelligence:KeyPath` ayarıyla değiştirilebilir; `keys` klasörü Git'e eklenmez. Ek-17 üretimi için `Templates/Ek17.xlsx` şablonu gerekir.

## Test kullanıcıları

Veritabanı oluşturulduktan sonra öğrenci hesabı kayıt ekranından oluşturulabilir.

Uygulama geliştirme ortamında ilk kez başlatıldığında test için bir admin hesabı oluşturulur:

- Kullanıcı adı: `admin`
- Şifre: `AdminTest!2026`

Bu hesap yerel geliştirme ve test içindir.
