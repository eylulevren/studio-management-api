# Armanio Dans Akademisi — API

**Armanio**, bir dans kursunun salonlarını, eğitmenlerini, dans stillerini, ders programını,
üyelerini, aidatlarını ve tahsilat raporlarını yöneten .NET 10 Web API'dir. İnternet Programcılığı I ve
Yazılım Mimarisi derslerinin ortak projesidir. React arayüzü ayrı depodadır (`studio-management-ui`).
Veriler Supabase PostgreSQL'de tutulur; React veritabanına doğrudan değil, yalnızca bu API üzerinden erişir.

**Başlangıç reposu:** [goncakoprulu/studio-management-api](https://github.com/goncakoprulu/studio-management-api).
Aşağıdaki "Hazır gelen" kısımlar oradan geldi; "Eklenen / değiştirilen" kısımlar benim katkımdır.
Kodda eklenen metotlar ve dosyalar `[Armanio]` yorumuyla işaretlidir.

## Katkılarım

### Hazır gelen (başlangıç projesi)
- Controller → Service → Repository katmanları, Memory ve Postgres repository'leri, Swagger, CORS, public demo sınırı
- Üye listeleme / ekleme / düzenleme, ders türü kaydı, aylık aidat tanımı ve dönem ödemesi, eğitmen ücreti
- Oturum listeleme / ekleme / düzenleme, `01_schema.sql`, `02_seed.sql`

### Eklenen / değiştirilen
| Yönerge maddesi | Ne eklendi | Dosyalar |
|---|---|---|
| 1. Üyeler CRUD | `DELETE /api/members/deleteMember/{id}` — kimlikle siler; aynı adlı diğer üye kalır. Üyenin ders kayıtları, oturum katılımları ve aidatları tek transaction'da silinir; ödenmiş aidatlar adsız olarak `archived_payments` tablosuna geçer, geçmiş tahsilat raporu azalmaz | `MembersController`, `MemberService.Delete`, `IStudioRepository.DeleteMember` |
| 2. Salon / Eğitmen / Ders türü CRUD | Her biri için `create…`, `update…`, `delete…`, `get…ById`. Oturumu olan salon, eğitmen veya ders türü **409 Conflict** ile korunur ("önce oturumları başka salona taşıyın") | `RoomsController`, `RoomService.Delete`, `TrainerService`, `LessonTypeService` |
| 3. Ders programı ve ders kayıtları | `deleteSession`, haftalık takvim (`getWeeklySessions`), üye–oturum kaydı: `getMemberSessions`, `createMemberSession`, `deleteMemberSession` (yalnızca bağlantı silinir). Her ders 1 saat sürer: aynı salon, eğitmen veya üye süresi kesişen iki derste olamaz (409). Üyenin yaklaşan dersi olan tür kaldırılamaz; "geldi" işaretli ders ileri taşınamaz (409) | `SessionService`, `MemberLessonService`, `Models/SessionBooking.cs` |
| 4. Aidatlar | `DuesController`: `getDues` (dönem / üye / durum filtresi), `createDue`, `updateDue` (ödendi ↔ bekliyor), `deleteDue`. `getMembersWithoutDue?period=` o ay kaydı olmayan üyeleri verir. Ödeme günü (`paidAt`) tutulur | `DuesController`, `MembershipFeeService` |
| 5. Raporlar | `GET /api/reports/getCollectionReport?type=weekly|monthly&date=` — tahsil edilen ve bekleyen ayrı. Toplamlar PostgreSQL'de `SUM … FILTER` ile tek sorguda hesaplanır, `paid_at` indeksi kullanılır | `ReportsController`, `ReportService`, `PostgresStudioRepository.GetCollectionTotals` |
| 6. Doğrulama | Boş / yalnızca boşluk ad, geçersiz dönem, negatif tutar, gelecek ödeme günü API'de 400 ile reddedilir; çakışmalar 409 | `Services/InputRules.cs`, `ConflictException.cs`, `ApiExceptionFilter.cs` |
| Performans | Oturum listesinde ders/salon/eğitmen adları her satır için ayrı sorgulanmaz; listeler bir kez okunur | `SessionService.ToDtos` |
| Hafta kopyalama | `POST /api/sessions/copyWeek` gövde `{"from":"2026-12-14","to":"2026-12-21","includeMembers":true}` — `from` haftasının dersleri `to` haftasının aynı gün ve saatine eklenir. Başlama saati geçmiş, zaten programda olan veya salonu / eğitmeni dolu dersler atlanır ve nedeniyle döner. Katılımcılar yoklaması boş olarak eklenir; ders türünden çıkmış veya o saatte dersi olan üye eklenmez. Yeni SQL gerekmez | `SessionService.CopyWeek`, `IStudioRepository.AddSessionsWithBookings` |
| Performans | Oturumlar adlarıyla tek `JOIN` sorgusunda, salon / eğitmen / ders türü listeleri ve özet sayıları veritabanına tek gidişte okunur; bağlantılar açık tutulur | `GetSessionDetails`, `GetCatalog`, `GetSummaryCounts`, `Program.cs` |
| Performans | Üyenin oturumları ve oturum taşırken çakışma kontrolü, kayıt başına değil toplu sorguyla okunur | `GetSessionsForMember`, `SessionService.ValidateBookings` |
| Eşzamanlı istek | Yazma istekleri sırayla işlenir; aynı anda gelen iki istek mükerrer salon, aidat veya çakışan oturum açamaz (tek API süreci için) | `Controllers/SingleWriteFilter.cs` |
| Gecikmiş aidat | `GET /api/insights/getOverdueDues` — dönemi bu aydan önce olup ödenmemiş aidatlar, kaç ay geciktiği ve toplamı | `InsightsController`, `InsightService` |
| Eğitmen hakedişi | `GET /api/insights/getTrainerPayouts?period=2026-12` — yalnızca bitmiş dersler; her ders 1 saat ve o gün geçerli ücretle (`trainer_fees`) sayılır. Bitmemişler `plannedCount` | `InsightService.GetTrainerPayouts` |
| Doluluk / popülerlik | `GET /api/insights/getOccupancy?period=2026-12` — salon başına oturum payı, dans stili başına katılımcı, derse gelme oranı | `InsightService.GetOccupancy`, `IStudioRepository.GetBookingsBetween` |
| Yoklama | `GET /api/insights/getAttendance/{sessionId}`, `PUT …/updateAttendance/{sessionId}/{memberId}` gövde `{"attended":true\|false\|null}`. Başlamamış derse "geldi" yazılamaz (400) | `SessionBooking.Attended`, `database/04_attendance.sql` |
| İletişim bilgisi | Üyede isteğe bağlı `phone` ve `email`. Gönderilmezse korunur, boş metin siler; biçimi yanlışsa 400 | `MemberService`, `InputRules`, `database/06_contacts_capacity.sql` |
| Salon kontenjanı | `capacity` (boş = sınırsız, güncellemede 0 sınırı kaldırır). Dolu derse üye eklenemez, küçük salona taşıma ve kayıtlı sayının altına indirme 409; hafta kopyalamada sığmayanlar atlanır | `RoomService`, `MemberLessonService`, `SessionService` |
| Veri | Örnek veri dans kursuna çevrildi (Sala Aurora, Lirica, Ritmo, Notturna; Klasik Bale, Salsa, Tango…) | `MockStudioRepository`, `database/03_armanio.sql` |

**Örnek yanıt kuralı (rapor):** biri ödenmiş, biri bekleyen iki 1.000 TL aidat varsa
`collected = 1000`, `pending = 1000` döner. Tahsilat, ödeme günü (`paidAt`) rapor aralığına düşen
ödenmiş aidatlardır; bekleyen, rapor gününün ait olduğu aya ait ödenmemiş aidatlardır (ay sonuna
denk gelen haftada iki ayın bekleyenleri toplanmaz). Tahsilat oranı aynı ayın aidatlarıyla hesaplanır:
`periodPaid / (periodPaid + pending)`.

### Supabase kurulumu (Armanio)
1. Yeni projede: SQL Editor → `database/01_schema.sql` → `02_seed.sql` → **`03_armanio.sql`** → **`04_attendance.sql`**
   (yoklama sütunu) → **`05_history.sql`** (ücret geçmişi ve arşivlenmiş ödemeler) → **`06_contacts_capacity.sql`**
   (üye telefon / e-posta, salon kontenjanı). Biri eksikse API başlamaz ve nedenini yazar.
2. Başlangıç şeması zaten kuruluysa **`database/03_armanio.sql`**, ardından **`database/04_attendance.sql`** **`database/05_history.sql`** ve **`database/06_contacts_capacity.sql`** dosyalarını bir kez çalıştırın
   (`postgres` rolüyle). Dosya tekrar çalıştırılabilir: `paid_at` sütunu, `session_bookings` tablosu,
   RLS politikası, `studio_backend` için ekleme/silme yetkileri ve dans kursu örnek verisi gelir.
3. Bağlantıyı user-secrets ile verin ve API'yi `dotnet run --launch-profile supabase` ile başlatın (aşağıdaki
   "Supabase PostgreSQL" bölümü). Eksik SQL dosyası, yanlış parola veya
   ulaşılamayan sunucu varsa API başlarken nedenini yazar. `http` profili ise geçici bellek verisiyle çalışır;
   kayıtlar yeniden başlatınca silinir.

### Yeni endpoint'ler
| Metot ve yol | Gövde örneği | Başarılı / hata |
|---|---|---|
| POST `/api/rooms/createRoom`, PUT `/api/rooms/updateRoom/{id}` | `{"name":"Sala Aurora"}` | 201 / 200; aynı ad 400 |
| DELETE `/api/rooms/deleteRoom/{id}` | — | 204; oturum varsa 409 |
| POST `/api/trainers/createTrainer`, PUT `/api/trainers/updateTrainer/{id}` | `{"name":"Selin Aras","hourlyFee":750}` | 201 / 200 |
| DELETE `/api/trainers/deleteTrainer/{id}` | — | 204; oturumu varsa 409 |
| POST `/api/lesson-types/createLessonType`, PUT `…/updateLessonType/{id}`, DELETE `…/deleteLessonType/{id}` | `{"name":"Salsa"}` | 201 / 200 / 204; kullanılıyorsa 409 |
| DELETE `/api/sessions/deleteSession/{id}` | — | 204 |
| POST `/api/sessions/copyWeek` | `{"from":"2026-12-14","to":"2026-12-21","includeMembers":true}` | 200 `{createdCount,memberCount,skippedMemberCount,skipped}`; aynı veya boş kaynak hafta 400 |
| GET `/api/sessions/getWeeklySessions?date=2026-12-21` | — | 200 `{from,to,sessions}` |
| DELETE `/api/members/deleteMember/{id}` | — | 204 |
| GET / POST `/api/members/getMemberSessions/{id}`, `createMemberSession/{id}` | `{"sessionId":3}` | 200 / 201; zaten kayıtlıysa 409 |
| DELETE `/api/members/deleteMemberSession/{id}/{sessionId}` | — | 204 |
| GET `/api/dues/getDues?period=2026-12&status=pending` | — | 200 |
| POST `/api/dues/createMissingDues` | `{"period":"2026-12"}` | 200; aidatı girilmemiş üyelere aylık tutarlarıyla bekleyen kayıt açar |
| POST `/api/dues/createDue` | `{"memberId":1,"period":"2026-12","amount":1000,"isPaid":false}` | 201; aynı dönem 409 |
| PUT `/api/dues/updateDue/{memberId}/{period}` | `{"amount":1000,"isPaid":true}` | 200 |
| DELETE `/api/dues/deleteDue/{memberId}/{period}` (ve `/api/members/deleteMemberDue/…`) | — | 204 |
| GET `/api/reports/getCollectionReport?type=weekly&date=2026-12-21` | — | 200 |
| GET `/api/dues/getMembersWithoutDue?period=2026-12` | — | 200 |
| GET `/api/insights/getOverdueDues` | — | 200 |
| GET `/api/insights/getTrainerPayouts?period=2026-12` | — | 200; geçersiz dönem 400 |
| GET `/api/insights/getOccupancy?period=2026-12` | — | 200; geçersiz dönem 400 |
| GET `/api/insights/getAttendance/{sessionId}` | — | 200; oturum yoksa 404 |
| PUT `/api/insights/updateAttendance/{sessionId}/{memberId}` | `{"attended":true}` | 200; başlamamış derse "geldi" 400; kayıt yoksa 404 |

**Sunumda gösterilecek koruma:** Swagger'da `DELETE /api/rooms/deleteRoom/1` → 409 ve
"Bu salonda N oturum planlı…" mesajı. Kodda: `Services/RoomService.cs` → `Delete`.

---

# Başlangıç projesinin belgeleri

## StudioManagement — Yazılım Mimarisi

İzmir Tınaztepe Üniversitesi için hazır, controller tabanlı .NET 10 Web API.
Öğrenci backend yazmadan projeyi çalıştırır, bir isteği katmanlar boyunca izler
ve JSON yanıtını React panelinde kullanır. Tek C# projesi: `StudioManagement.csproj`.

## Çalıştırma

Ön koşul: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
İlk çalıştırmada NuGet paketlerini indirmek için internet gerekir. Docker,
Supabase hesabı veya anahtar gerekmez.

ZIP'i çıkarın ve `studio-management-api` klasöründe terminal açın.
Mac / VS Code terminali ve Windows / PowerShell için komutlar aynıdır:

```sh
dotnet restore --locked-mode
dotnet build --no-restore
dotnet run --no-build --launch-profile http
```

API: **http://localhost:5050** — Swagger: **http://localhost:5050/swagger/index.html**.
Terminalde çalışan API'yi `Ctrl+C` ile durdurun. VS Code'da klasörü açıp terminali
kullanabilirsiniz. Windows Visual Studio'da .NET 10 destekleyen sürümle
`StudioManagement.csproj` dosyasını açın, `http` profilini seçip çalıştırın.
Swagger yalnızca `Development` ortamında açıktır; `http` profili bu ortamı ayarlar.
Yerel örnek HTTP kullanır, HTTPS sertifikası kurulumu gerektirmez.

## Derste izlenecek istek

Swagger'da `GET /api/dashboard/getDashboardSummary` → **Try it out** → **Execute** →
**Response body** alanını okuyun:

```json
{"rooms":4,"members":12,"trainers":5}
```

1. `Controllers/DashboardController.cs` → `GetSummary()`: HTTP isteğini alır,
   servisi çağırır ve `Ok(...)` ile 200 döndürür.
2. `Services/DashboardService.cs` → `GetSummary()`: repository'den gelen
   koleksiyonların `Count` değerlerini hesaplar.
3. `Repositories/IStudioRepository.cs` → `GetRooms()`, `GetMembers()`,
   `GetTrainers()`: veri erişim sözleşmesidir.
4. Çalışan repository: varsayılan `Repositories/MockStudioRepository.cs`
   koleksiyonları; Postgres seçildiğinde `Repositories/PostgresStudioRepository.cs`
   aynı metotlarla `studio` şemasındaki tabloları okur.
5. `DTOs/DashboardSummaryDto.cs`: servis bu DTO'yu oluşturur; controller'ın
   yanıtı ASP.NET Core tarafından camelCase JSON'a çevrilir.

### Bir endpoint'in dosyasını nasıl bulursunuz?

Önce Swagger'da metodu ve adresi bulun. `Controllers/` altında ilgili
`[Route]` satırını açın ve controller'ın kurucusunda adı yazan servise geçin.
İş kuralını servis, veriyi okuma ve yazmayı repository üstlenir.

| Alan | HTTP giriş noktası | İş kuralının dosyası |
|---|---|---|
| Özet kartları | `DashboardController.cs` | `DashboardService.cs` |
| Salonlar | `RoomsController.cs` | `RoomService.cs` |
| Eğitmenler ve saatlik ücret | `TrainersController.cs` | `TrainerService.cs` |
| Ders türleri | `LessonTypesController.cs` | `LessonTypeService.cs` |
| Ders programı | `SessionsController.cs` | `SessionService.cs` |
| Üye listesi ve üye adı | `MembersController.cs` | `MemberService.cs` |
| Üyenin ders seçimleri | `MembersController.cs` | `MemberLessonService.cs` |
| Aylık aidat ve dönem ödemesi | `MembersController.cs` | `MembershipFeeService.cs` |

Örneğin `PUT /api/trainers/updateTrainerFee/1` için
`TrainersController.UpdateFee → TrainerService.UpdateTrainerFee →
IStudioRepository.UpdateTrainer` yolunu izleyin. Ücretin geçerli olup olmadığını
servis kontrol eder; çalışan repository tutarı kaydeder.

Controller dosyaları `Controllers/`, tabloda adı geçen servisler `Services/`
altındadır. `Repositories/IStudioRepository.cs` ortak veri erişim sözleşmesidir:
`MockStudioRepository.cs` bellekle, `PostgresStudioRepository.cs` PostgreSQL'le
çalışır. `Models/` veri kayıtlarını, `DTOs/` JSON istek ve yanıt sözleşmelerini
tutar. `Program.cs` servisleri ve çalışan repository'yi bağlar, CORS'u ve public
demo sınırını ayarlar.

`Program.cs`, `Storage:Provider` ayarına göre repository'yi kaydeder.
Bellek repository'si `Singleton` olduğu için tüm HTTP istekleri aynı veriyi görür;
servisler `Scoped` olduğu için her istekte oluşturulur. Üye ekleyince özetin
üye sayısı da artar; sayılar sabit JSON değildir.

`GET /api/sessions/getTodaySessions` başlangıç yanıtı:

```json
[
  {"id":1,"time":"17.00","lesson":"Reformer","room":"Salon 1","trainer":"Ece"},
  {"id":2,"time":"18.00","lesson":"Mat Pilates","room":"Salon 2","trainer":"Deniz"}
]
```

`SessionService.GetToday()` tarihi her istekte `StudioClock.Today` üzerinden
İzmir'in saat dilimi olan `Europe/Istanbul` ile bulur. Saat alanı `HH.mm`
biçiminde metindir. Ders türü (`LessonType`), tarih/saat ve seçim kimliklerini
tutan oturumdan (`Session`) ayrıdır. Model veri yapısını, DTO JSON sözleşmesini
temsil eder. C# `record` ifadeleri değiştirilemez veri kayıtlarıdır;
`with` bir kaydın değiştirilmiş kopyasını oluşturur.

## UI → API eşlemesi

React’in Network panelinde isteğin amacı URL’den okunur: örneğin `getMembers`
üye listesini getirir, `updateMember/13` 13 numaralı üyeyi günceller. Aşağıdaki
açıklayıcı yollar API’nin tek geçerli yollarıdır; eski kısa yollar kaldırıldı.
POST yanıtındaki `Location`, kaydın açıklayıcı GET yolunu gösterir.

Tablodaki JSON yanıt örneğidir; listeler kısaltılmıştır. `{id}` sayıdır,
`{period}` `yyyy-MM` biçimindedir. Tutarlar TRY, eğitmen ücreti saatliktir.

| UI ekranı | HTTP metodu / route | Service metodu | Örnek yanıt JSON |
|---|---|---|---|
| HomePage kartları | GET `/api/dashboard/getDashboardSummary` | DashboardService.GetSummary | `{"rooms":4,"members":12,"trainers":5}` |
| ScheduleTable | GET `/api/sessions/getTodaySessions` | SessionService.GetToday | `[{"id":1,"time":"17.00","lesson":"Reformer","room":"Salon 1","trainer":"Ece"}]` |
| Salonlar / oturum seçimi | GET `/api/rooms/getRooms` | RoomService.GetRooms | `[{"id":1,"name":"Salon 1"}]` |
| Eğitmenler / oturum seçimi | GET `/api/trainers/getTrainers` | TrainerService.GetTrainers | `[{"id":1,"name":"Ece"}]` |
| Eğitmen ücreti | GET `/api/trainers/getTrainerFee/{id}`, PUT `/api/trainers/updateTrainerFee/{id}` | TrainerService.GetTrainerFee / UpdateTrainerFee | `{"trainerId":1,"hourlyFee":600,"currency":"TRY"}` |
| Ders türü seçimi | GET `/api/lesson-types/getLessonTypes` | LessonTypeService.GetLessonTypes | `[{"id":1,"name":"Reformer"}]` |
| Ders Programı | GET `/api/sessions/getSessions?date=2026-12-03&roomId=1` | SessionService.GetSessions | `[{"id":1,"date":"2026-12-03","time":"17.00","lessonTypeId":1,"lesson":"Reformer","roomId":1,"room":"Salon 1","trainerId":1,"trainer":"Ece"}]` |
| Oturum detayı / kaydet | GET `/api/sessions/getSessionById/{id}`, PUT `/api/sessions/updateSession/{id}`, POST `/api/sessions/createSession` | SessionService.GetById / Update / Create | `{"id":5,"date":"2026-12-03","time":"19.00","lessonTypeId":1,"lesson":"Reformer","roomId":1,"room":"Salon 1","trainerId":1,"trainer":"Ece"}` |
| Üyeler | GET `/api/members/getMembers` | MemberService.GetMembers | `[{"id":1,"name":"Örnek Üye 01"}]` |
| Üye detayı / kaydet | GET `/api/members/getMemberById/{id}`, PUT `/api/members/updateMember/{id}`, POST `/api/members/createMember` | MemberService.GetById / Update / Create | `{"id":13,"name":"Kurgusal Üye"}` |
| Üyenin dersleri | GET `/api/members/getMemberLessons/{id}`, PUT `/api/members/updateMemberLessons/{id}` | MemberLessonService.GetLessons / UpdateLessons | `{"memberId":1,"lessons":[{"id":1,"name":"Reformer"}]}` |
| Aylık aidat tanımı | GET `/api/members/getMemberMonthlyFee/{id}`, PUT `/api/members/updateMemberMonthlyFee/{id}` | MembershipFeeService.GetMonthlyFee / UpdateMonthlyFee | `{"memberId":1,"monthlyFee":1800,"currency":"TRY"}` |
| Dönem ödeme durumu | GET `/api/members/getMemberDue/{id}/{period}`, PUT `/api/members/updateMemberDue/{id}/{period}` | MembershipFeeService.GetDue / UpdateDue | `{"memberId":1,"period":"2026-12","amount":1800,"isPaid":true,"isRecorded":true,"currency":"TRY"}` |

Tarih ve salon filtreleri isteğe bağlıdır; beraber kullanılırsa iki koşul da
uygulanır. `date` İzmir yerel günüdür; UTC zaman damgası değildir.
POST işlemleri 201 ve okunabilir kaydın `Location` başlığını; PUT işlemleri
200 ve güncel DTO'yu döndürür.

Swagger'ın **Request body** alanında kullanılabilecek yazma örnekleri:

| İşlem | Gönderilecek JSON |
|---|---|
| Oturum POST / PUT | `{"date":"2026-12-03","time":"19.00","lessonTypeId":1,"roomId":1,"trainerId":1}` |
| Üye POST / PUT | `{"name":"Kurgusal Üye"}` |
| Üyenin derslerini PUT | `{"lessonTypeIds":[1,3]}` |
| Aylık aidatı PUT | `{"monthlyFee":2200}` |
| Dönem ödemesini PUT | `{"amount":2200,"isPaid":true}` |
| Eğitmen ücretini PUT | `{"hourlyFee":650}` |

Örnek oturum tarihini bugüne uyarlayın. PUT gönderdiğiniz alanları tamamen
değiştirir; derslerde `[]` tüm kayıtları kaldırır. Üyenin dersleri ders türü
kayıtlarıdır, belirli bir oturuma katılım listesi değildir. Yeni üyenin aidatı
0, ders listesi boştur. Aylık aidat tanımı ödeme kaydı oluşturmaz. Bir dönem
henüz kaydedilmediyse GET, aylık tutarı öneri olarak `isPaid:false` ve
`isRecorded:false` ile döndürür. Dönem PUT işlemi tutarı ve ödeme durumunu
kaydeder. Sonraki aylık ücret değişiklikleri kayıtlı dönemleri değiştirmez.

## React bağlantısı

React arayüzü ayrı `studio-management-ui` deposundadır. Vite varsayılan adresi
`http://localhost:5173`, `appsettings.json` → `Cors:AllowedOrigins` içinde izinlidir.
Başka bir yerel port kullanıyorsanız yalnızca o origin'i ekleyip API'yi yeniden
başlatın. `127.0.0.1` ile `localhost` farklı origin'lerdir.

```js
const apiUrl = (import.meta.env.VITE_API_URL || "http://localhost:5050").replace(/\/$/, "");
const response = await fetch(`${apiUrl}/api/dashboard/getDashboardSummary`);
if (!response.ok) throw new Error("Özet alınamadı");
const summary = await response.json(); // summary.rooms, summary.members, summary.trainers

const sessionsResponse = await fetch(`${apiUrl}/api/sessions/getTodaySessions`);
if (!sessionsResponse.ok) throw new Error("Oturumlar alınamadı");
const sessions = await sessionsResponse.json(); // id, time, lesson, room, trainer
```

React Oda kartı doğrudan **`summary.rooms`** okur:
`<div>Oda: {summary.rooms}</div>`. Başlangıçta `4` görünür. Tablo satırları
`session.id`, `session.time`, `session.lesson`, `session.room`, `session.trainer`
alanlarını kullanır; `roomCount` veya `trainerName` gibi alanlar yoktur.

`Toolbar` içindeki `studio.name` yerel kalır. Sidebar, DashboardLayout,
AppFooter için endpoint yoktur.

## Örnek veri ve kalıcılık

Veriyi `Repositories/MockStudioRepository.cs` içinde değiştirin. Dört salon,
beş eğitmen, on iki kurgusal üye, altı ders türü, ders kayıtları ve ödenmiş /
ödenmemiş aidat örnekleri hazırdır. Oturumlar ilk veri oluşturulurken bugün,
dün ve yarına göre yerleştirilir. Uygulama günlerce açık kalırsa bu oturumların
tarihleri ilerlemez; yeni gün örneklerini almak için yeniden başlatın.

**Varsayılan Memory modunda yeniden başlatma bütün değişiklikleri sıfırlar.**
Postgres modunda değişiklikler veritabanında kalır. Giriş sistemi ve gerçek
ödeme entegrasyonu yoktur. Public demo yalnızca sentetik Memory verisi kullanır;
bu modda bugünkü örnek oturumların günü her okumada güncellenir.

## Aynı projede Supabase PostgreSQL (isteğe bağlı, yerel backend)

Bu adımlar yerel bellek örneği için gerekli değildir. SQL dosyaları mevcut
C# modellerinden türetilmiştir; daha önce var olan bir Supabase şeması varsayılmaz.

| Model | `studio` tablosu ve sütunları |
|---|---|
| Room | `rooms(id, name, capacity)` |
| Trainer | `trainers(id, name, hourly_fee)` |
| LessonType | `lesson_types(id, name)` |
| Session | `sessions(id, session_date, start_time, lesson_type_id, room_id, trainer_id)` |
| Member | `members(id, name, monthly_fee, phone, email)` |
| Enrollment | `enrollments(member_id, lesson_type_id)` |
| MembershipDue | `membership_dues(member_id, period, amount, is_paid, paid_at)` |
| SessionBooking | `session_bookings(member_id, session_id, attended)` |
| Eğitmen ücret geçmişi | `trainer_fees(trainer_id, effective_from, hourly_fee)` |
| Silinen üyelerin ödemeleri | `archived_payments(id, period, amount, paid_at)` |

İlişkiler: bir oturum bir ders türüne, bir salona ve bir eğitmene bağlıdır. `enrollments` üyeyi ders
türüne, `session_bookings` üyeyi oturuma bağlar (ikisi de çoktan çoğa). Aidat üyeye, ücret geçmişi
eğitmene bağlıdır. `archived_payments` üyeye bağlı değildir; üye silinse de tahsilat raporu değişmez.
Ek sütun ve tablolar `03`–`06` numaralı SQL dosyalarıyla gelir.

DTO'daki `lesson`, `room`, `trainer` ilgili kimliklerden okunur; `currency`
servisin `TRY` değeridir, `isRecorded` dönem kaydının varlığından hesaplanır.
JSON saat metni SQL `time` alanına çevrilir. Üye ve oturum kimliklerini DB üretir.

1. Ayrılmış boş bir Supabase ders projesinde **SQL Editor** açın; yönetici
   (`postgres`) rolüyle önce `database/01_schema.sql`, sonra `database/02_seed.sql`
   içeriğini çalıştırın. İlk dosya `studio` şemasını, yedi tabloyu, ilişkileri,
   RLS ve `studio_backend` rolünü oluşturur. İsimler zaten varsa hata verir;
   mevcut şemayı silmeyin. İkinci dosya yalnızca sentetik veri ekler ve tekrar
   çalıştırıldığında mevcut kayıtları ezmez. Tarihler ilk seed gününe göredir.
2. `studio_backend` için özel bir yönetici oturumunda güçlü bir parola atayın:
   `ALTER ROLE studio_backend PASSWORD '<yalnızca sizin belirlediğiniz parola>';`.
   Gerçek parolayı proje dosyasına veya paylaşılacak SQL'e kaydetmeyin.
3. Supabase **Connect** panelinden host, port ve database bilgisini alın.
   Direct bağlantıda kullanıcı `studio_backend`; IPv4 gereken ortamda
   **Session pooler** kullanıcı adı `studio_backend.<project-ref>` olur.
   Pooler host ve portunu panelden aynen alın; varsaymayın.
4. Bağlantıyı yalnızca backend user-secrets'e kaydedin (proje klasöründe):

```sh
dotnet user-secrets set "ConnectionStrings:StudioDatabase" "Host=<host>;Port=<port>;Database=postgres;Username=<backend-kullanici>;Password=<parola>;SSL Mode=VerifyFull;Timeout=15"
```

Sertifika doğrulaması için Supabase'in sağladığı CA gerekirse bağlantıya
`Root Certificate=<yerel-sertifika-yolu>` ekleyin; doğrulamayı kapatmayın.
Alternatif backend ortam değişkeninin tam adı **`ConnectionStrings__StudioDatabase`**.
Bağlantı dizesi `appsettings.json` ve uygulama komut satırından okunmaz.
User-secrets yalnızca Development ortamında okunur; ortam değişkeni önceliklidir.

Windows PowerShell:

```powershell
$env:Storage__Provider = "Postgres"
dotnet run --launch-profile http
```

Mac terminali:

```sh
Storage__Provider=Postgres dotnet run --launch-profile http
```

DB seçilmiş ama bağlantı eksik/bozuk, sunucu ulaşılamaz veya şema eksikse
uygulama anlaşılır hatayla durur; sessizce Memory moduna dönmez.
`studio` şemasını Supabase Data API exposed schemas listesine eklemeyin.
Backend rolü tablo sahibi veya RLS bypass rolü değildir; yalnızca repository'nin
gerektirdiği okuma/yazma yetkilerine sahiptir. `anon`, `authenticated` ve
`service_role` için bu şemanın erişimi kaldırılır. React'e DB parolası,
bağlantı dizesi veya `service_role` anahtarı verilmez.

**Kalıcılığı gösterme:** Swagger ile POST `/api/members/createMember`, gövde
`{"name":"Kalici Ornek Uye"}` gönderin. Dönen `id` ile GET `/api/members/getMemberById/{id}`
okuyun. API'yi `Ctrl+C` ile kapatın, aynı Postgres ayarıyla yeniden başlatıp
aynı GET'i çağırın: kayıt durmalıdır. Seed'i yeniden çalıştırmak gerekmez.
Memory'ye dönmek için Windows'ta `$env:Storage__Provider="Memory"`, Mac'te
`Storage__Provider=Memory dotnet run --launch-profile http` kullanın.

## Aynı projede Render public sınıf demosu

Repo kökündeki çok aşamalı `Dockerfile`, .NET 10 ile derleyip ASP.NET runtime
imajında root olmayan kullanıcıyla çalıştırır. `PORT` okunur ve
`http://0.0.0.0:<PORT>` dinlenir. Varsayılan container portu `10000`.

Render'da ileride **New → Web Service → Docker** seçildiğinde:

| Ayar | Değer |
|---|---|
| Root Directory / Docker Build Context | `StudioManagement.csproj` bulunan repo kökü (`.`) |
| Dockerfile Path | `./Dockerfile` |
| Docker Command | Boş bırakın; Dockerfile ENTRYPOINT kullanılır |
| Health Check Path | `/api/dashboard/getDashboardSummary` |
| `ASPNETCORE_ENVIRONMENT` | `Production` |
| `Storage__Provider` | `Memory` |
| `Demo__Public` | `true` |
| `PORT` | Render'ın verdiği değer; varsayılan `10000` |
| `AllowedHosts` | Dockerfile varsayılanı `*`; istenirse gerçek API hostname'i |
| `Cors__AllowedOrigins__0` | Gerçek React frontend origin'i, ör. `https://panel.example.com` |
| `Cors__AllowedOrigins__1` | Yalnızca gerekiyorsa ikinci frontend origin'i |

Origin'de path veya sonda `/` kullanmayın. İlk CORS girdisini değiştirince
varsayılan localhost girdisi de değiştirilir. CORS erişim yetkilendirmesi değildir.
Sunucu tarafında yalnızca şu iki sentetik okuma işlemi açıktır:

```text
GET /api/dashboard/getDashboardSummary
GET /api/sessions/getTodaySessions
```

Bu yollar için GET’e yönelik CORS preflight OPTIONS desteklenir. Üyeler, aidat, ücret,
diğer listeler, bütün yazma metotları ve Swagger public ortamda **404** döner.
Development dışındaki ortamlar, Render (`RENDER=true`) veya container her zaman
public sınırı uygular; `Demo__Public=false` bu sınırı kaldırmaz. Public + Postgres
seçimi başlangıçta reddedilir; public demo kalıcı/özel veritabanını okuyamaz.
Tam yönetici API'si yerel Development içindir.

Vite projesinde (bu teslim frontend dosyalarını değiştirmez):

```dotenv
VITE_API_URL=https://<servis-adiniz>.onrender.com
```

Vite'ı yeniden başlatın veya canlı frontend'i yeniden derleyin; `VITE_` ayarları
istemciye açıktır, yalnızca API adresini koyun. Yukarıdaki React fetch örneği
bu ayarı kullanır. Dağıtımdan sonra canlı GET doğrulaması:

```sh
curl https://<servis-adiniz>.onrender.com/api/dashboard/getDashboardSummary
curl https://<servis-adiniz>.onrender.com/api/sessions/getTodaySessions
```

İlk yanıt `{"rooms":4,"members":12,"trainers":5}` olmalı; ikinci yanıtta
`id,time,lesson,room,trainer` alanları görülmeli. `/api/members/getMembers` ise 404 dönmeli.
Bu teslim sırasında Render deploy veya canlı Supabase değişikliği yapılmadı.

Yerel container kontrolü (Docker kuruluysa):

```sh
docker build -t studio-management-api .
docker run --rm -p 5052:10000 -e Cors__AllowedOrigins__0=http://localhost:5173 studio-management-api
```

Container adresi `http://localhost:5052/api/dashboard/getDashboardSummary`; burada Swagger
kapalıdır. Yerel Swagger için en baştaki `dotnet run` komutunu kullanın.

## Sık takılınan yerler ve doğrulama

- `dotnet` bulunamıyor: runtime yerine **SDK 10** kurun, terminali yeniden açın.
- 5050 kullanımda: önce açık olan API'yi durdurun; aynı projeyi iki kez başlatmayın.
- Swagger 404: `--launch-profile http` ile Development ortamında çalıştırın.
- React ağ hatası: API'nin açık olduğunu, portu ve CORS origin'ini kontrol edin.
- 400: `title`, `detail` veya `errors` alanını okuyun. Saat `17.00`, tarih
  `yyyy-MM-dd`, dönem `yyyy-MM` olmalıdır. Para JSON sayısıdır: `725.50`;
  negatif değer, eksik alan, iki basamaktan fazla kuruş ve geçersiz seçim reddedilir.
- URL'deki bulunamayan kayıt 404; yazma gövdesindeki geçersiz seçim 400 döner.
- Aynı salon veya eğitmenin dersleri arasında en az 1 saat olmalıdır (409). Süre sabit 1 saattir; salon kapasitesi modellenmedi.

**Armanio'nun güncel testi:** `dotnet build`, ardından `node scripts/verify-api.mjs`.

Aşağıdaki PowerShell betikleri başlangıç sürümünün belgeleridir; Armanio verisiyle geçmezler.
Windows'ta API'yi temiz başlangıç verisiyle çalıştırdıktan sonra ikinci terminalde:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-api.ps1
```

Testi temiz Memory başlangıcında çalıştırın; bitince API'yi yeniden başlatın.
Postgres modunda aynı test kalıcı değişiklik yapar; yalnızca geçici test DB'si kullanın.
Mac'te PowerShell 7 kuruluysa `pwsh -File scripts/verify-api.ps1` kullanılabilir;
API'yi çalıştırmak için PowerShell gerekmez. Ek testler:

```powershell
# Docker ile geçici PostgreSQL 17 oluşturur, test edip kaldırır; Supabase'e bağlanmaz.
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-postgres.ps1
# Public container çalışırken (yukarıdaki localhost CORS ayarıyla):
powershell -NoProfile -ExecutionPolicy Bypass -File scripts/verify-public.ps1 -BaseUrl http://localhost:5052 -Origin http://localhost:5173
```

Test PostgreSQL'i yalnızca `127.0.0.1:55439` üzerinde geçici/parolasız açar;
bu test ayarı canlı kurulum için kullanılmaz. Test API portu `5053`.
Windows derlemesi, Memory/Postgres HTTP testleri, kalıcılık ve Linux Docker
public kontrolleri çalıştırıldı. macOS ve canlı Render/Supabase doğrulanmadı.
Bu sonuçlar ve `scripts/verify-*.ps1` başlangıç sürümüne aittir ve Armanio verisiyle çalışmaz. Güncel test:
`dotnet build` ardından `node scripts/verify-api.mjs` (Mac ve Windows; geçici bellek verisiyle çalışır, Supabase'e bağlanmaz).

Kurulum referansları: [Render Web Services](https://render.com/docs/web-services),
[Supabase bağlantıları](https://supabase.com/docs/guides/database/connecting-to-postgres),
[Npgsql veri erişimi](https://www.npgsql.org/doc/basic-usage.html).

Swagger için [.NET 10 desteği bulunan Swashbuckle.AspNetCore](https://www.nuget.org/packages/Swashbuckle.AspNetCore/10.3.1)
kullanılır; paket sürümü ve bağımlılıklar kilitlidir.
