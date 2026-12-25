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
| 1. Üyeler CRUD | `DELETE /api/members/deleteMember/{id}` — kimlikle siler; aynı adlı diğer üye kalır. Üyenin ders kayıtları, oturum katılımları ve aidatları tek transaction'da silinir; ödenmiş aidatlar adsız olarak `archived_payments` tablosuna geçer, geçmiş tahsilat raporu azalmaz | `MembersController`, `MemberService.DeleteAsync`, `IStudioRepository.DeleteMemberAsync` |
| 2. Salon / Eğitmen / Ders türü CRUD | Her biri için `create…`, `update…`, `delete…`, `get…ById`. Oturumu olan salon, eğitmen veya ders türü **409 Conflict** ile korunur ("önce oturumları başka salona taşıyın") | `RoomsController`, `RoomService.Delete`, `TrainerService`, `LessonTypeService` |
| 3. Ders programı ve ders kayıtları | `deleteSession`, haftalık takvim (`getWeeklySessions`), üye–oturum kaydı: `getMemberSessions`, `createMemberSession`, `deleteMemberSession` (yalnızca bağlantı silinir). Her ders 1 saat sürer: aynı salon, eğitmen veya üye süresi kesişen iki derste olamaz (409). Üyenin yaklaşan dersi olan tür kaldırılamaz; "geldi" işaretli ders ileri taşınamaz (409) | `SessionService`, `MemberLessonService`, `Models/SessionBooking.cs` |
| 4. Aidatlar | `DuesController`: `getDues` (dönem / üye / durum filtresi), `createDue`, `updateDue` (ödendi ↔ bekliyor), `deleteDue`. `getMembersWithoutDue?period=` o ay kaydı olmayan üyeleri verir. Ödeme günü (`paidAt`) tutulur | `DuesController`, `MembershipFeeService` |
| 5. Raporlar | `GET /api/reports/getCollectionReport?type=weekly|monthly&date=` — tahsil edilen ve bekleyen ayrı. Toplamlar PostgreSQL'de `SUM … FILTER` ile tek sorguda hesaplanır, `paid_at` indeksi kullanılır | `ReportsController`, `ReportService`, `PostgresStudioRepository.GetCollectionTotals` |
| 6. Doğrulama | Boş / yalnızca boşluk ad, geçersiz dönem, negatif tutar, gelecek ödeme günü API'de 400 ile reddedilir; çakışmalar 409 | `Services/InputRules.cs`, `ConflictException.cs`, `ApiExceptionFilter.cs` |
| Performans | Oturum listesinde ders/salon/eğitmen adları her satır için ayrı sorgulanmaz; listeler bir kez okunur | `SessionService.ToDtos` |
| Hafta kopyalama | `POST /api/sessions/copyWeek` gövde `{"from":"2026-12-14","to":"2026-12-21","includeMembers":true}` — `from` haftasının dersleri `to` haftasının aynı gün ve saatine eklenir. Başlama saati geçmiş, zaten programda olan veya salonu / eğitmeni dolu dersler atlanır ve nedeniyle döner. Katılımcılar yoklaması boş olarak eklenir; ders türünden çıkmış veya o saatte dersi olan üye eklenmez. Yeni SQL gerekmez | `SessionService.CopyWeek`, `IStudioRepository.AddSessionsWithBookings` |
| Performans | Oturumlar adlarıyla tek `JOIN` sorgusunda, salon / eğitmen / ders türü listeleri ve özet sayıları veritabanına tek gidişte okunur; bağlantılar açık tutulur | `GetSessionDetails`, `GetCatalog`, `GetSummaryCounts`, `Program.cs` |
| Performans | Üyenin oturumları ve oturum taşırken çakışma kontrolü, kayıt başına değil toplu sorguyla okunur | `GetSessionsForMember`, `SessionService.ValidateBookings` |
| Performans | Rapor, hakediş ve doluluk ekranlarının listeleri veritabanına tek gidişte istenir | `GetCollectionData`, `GetPayoutData`, `GetOccupancyData` |
| Giriş (isteğe bağlı) | `POST /api/auth/login`; şifre tanımlıysa diğer istekler anahtar ister, 5 yanlış denemede 1 dakika kilit | `AuthController`, `AuthService`, `Program.cs` |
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
   (üye telefon / e-posta, salon kontenjanı). Biri eksikse API başlamaz ve nedenini yazar. Ardından
   **`07_waitlist_overlap.sql`** (saati kesişen dersleri veritabanı da reddeder, bekleme listesi). 07 çalıştırılmadıysa
   API yine açılır; yalnızca bekleme listesi kapalı kalır.
2. Başlangıç şeması zaten kuruluysa **`database/03_armanio.sql`**, ardından **`database/04_attendance.sql`** **`database/05_history.sql`** ve **`database/06_contacts_capacity.sql`** dosyalarını bir kez çalıştırın
   (`postgres` rolüyle). Dosya tekrar çalıştırılabilir: `paid_at` sütunu, `session_bookings` tablosu,
   RLS politikası, `studio_backend` için ekleme/silme yetkileri ve dans kursu örnek verisi gelir.
3. Bağlantıyı user-secrets ile verin ve API'yi `dotnet run --launch-profile supabase` ile başlatın (aşağıdaki
   "Supabase PostgreSQL" bölümü). Eksik SQL dosyası, yanlış parola veya
   ulaşılamayan sunucu varsa API başlarken nedenini yazar. `http` profili ise geçici bellek verisiyle çalışır;
   kayıtlar yeniden başlatınca silinir.

| Bekleme listesi | Dolu ve başlamamış derse üye sıraya yazılır; yer açılınca (katılım kaldırma, üye silme, kontenjan artışı, büyük salona taşıma) ilk uygun üye derse alınır | `WaitlistController`, `WaitlistService`, `database/07_waitlist_overlap.sql` |
| Veritabanı koruması | Aynı salonda veya eğitmende saati kesişen ders, API atlansa da PostgreSQL `EXCLUDE` kısıtıyla reddedilir (409) | `database/07_waitlist_overlap.sql`, `ApiExceptionFilter` |
| Asenkron erişim | Controller → Service → Repository zinciri `async` / `await` kullanır (ör. `DeleteMemberAsync`); veritabanı yanıtı beklenirken sunucu iş parçacığı boşta kalır | tüm katmanlar |
| Birim testleri | İş kuralları bellek deposuyla sınanır | `tests/StudioManagement.Tests` |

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
| GET `/api/waitlist/getWaitlist/{sessionId}` | — | 200 `{enabled,full,capacity,bookedCount,members,candidates}` |
| POST `/api/waitlist/createEntry/{sessionId}` | `{"memberId":3}` | 201; derste yer varsa veya zaten listedeyse 409 |
| DELETE `/api/waitlist/deleteEntry/{sessionId}/{memberId}` | — | 204; listede değilse 404 |
| GET `/api/insights/getAttendance/{sessionId}` | — | 200; oturum yoksa 404 |
| PUT `/api/insights/updateAttendance/{sessionId}/{memberId}` | `{"attended":true}` | 200; başlamamış derse "geldi" 400; kayıt yoksa 404 |

**Sunumda gösterilecek koruma:** Swagger'da `DELETE /api/rooms/deleteRoom/1` → 409 ve
"Bu salona bağlı N oturum var…" mesajı. Kodda: `Services/RoomService.cs` → `Delete`.

---

## Mimari

Tek C# projesi (`StudioManagement.csproj`), controller tabanlı .NET 10 Web API. Bir istek şu yolu izler:

```
React → Controller → Service → Repository (IStudioRepository) → PostgreSQL (studio şeması)
```

- `Controllers/`: HTTP isteğini alır, servisi çağırır, durum kodunu döndürür. Veritabanına erişmez.
- `Services/`: İş kuralları ve doğrulama (çakışma, kontenjan, aidat, rapor).
- `Repositories/`: Veri erişimi. `PostgresStudioRepository` SQL çalıştırır; `MockStudioRepository` aynı arayüzü bellekte uygular.
- `Models/` veri kayıtları, `DTOs/` JSON istek ve yanıt sözleşmeleridir.
- `Program.cs`: `Storage:Provider` ayarına göre repository'yi ve servisleri kaydeder; CORS ve Swagger'ı açar.

**Örnek: salon silme.** `DELETE /api/rooms/deleteRoom/{id}` → `RoomsController.Delete` → `RoomService.Delete`
(oturum varsa 409) → `IStudioRepository.DeleteRoom` → `DELETE FROM studio.rooms WHERE id = @id` → 204.

Hata kodları `Controllers/ApiExceptionFilter.cs` içinde belirlenir: geçersiz giriş 400, bulunamayan kayıt 404,
çakışma 409, veritabanına ulaşılamaması 503.

## Çalıştırma

Ön koşul: [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

```sh
dotnet run --launch-profile supabase   # Supabase (kalıcı veri; önce aşağıdaki bağlantı kurulumu)
dotnet run --launch-profile http       # bellekte örnek veri; kapatınca sıfırlanır
```

Arayüz ayrı depodadır ([studio-management-ui](https://github.com/eylulevren/studio-management-ui), başlangıç:
[goncakoprulu/studio-management-starter](https://github.com/goncakoprulu/studio-management-starter)). API açıkken o klasörde:

```sh
npm ci
npm run dev   # http://localhost:5173
```

API: <http://localhost:5050>, Swagger: <http://localhost:5050/swagger>.

## Giriş şifresi (isteğe bağlı)

`Auth:Password` tanımlıysa arayüz giriş ekranı gösterir ve API, `POST /api/auth/login` dışındaki isteklerde oturum anahtarı ister. Tanımlı değilse giriş istenmez. Şifre koda veya `appsettings.json` dosyasına yazılmaz:

```bash
dotnet user-secrets set "Auth:Password" "kendi-şifreniz"
```

Şifre açıkken Swagger'da önce `POST /api/auth/login` çalıştırılır, dönen `token` **Authorize** düğmesine yapıştırılır.

Komuttan sonra API yeniden başlatılır. Şifreyi kaldırmak için: `dotnet user-secrets remove "Auth:Password"`. Oturum 12 saat sürer; API yeniden başlayınca tekrar giriş yapılır.

## Veritabanı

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
| Bekleme listesi | `session_waitlist(session_id, member_id, added_at)` |

İlişkiler: bir oturum bir ders türüne, bir salona ve bir eğitmene bağlıdır. `enrollments` üyeyi ders
türüne, `session_bookings` üyeyi oturuma bağlar (ikisi de çoktan çoğa). Aidat üyeye, ücret geçmişi
eğitmene bağlıdır. `archived_payments` üyeye bağlı değildir; üye silinse de tahsilat raporu değişmez.
Ek sütun ve tablolar `03`–`06` numaralı SQL dosyalarıyla gelir.

### Bağlantı kurulumu

1. SQL dosyalarını yukarıdaki "Supabase kurulumu" sırasıyla (`01`–`07`) `postgres` rolüyle çalıştırın.
2. `studio_backend` rolüne parola atayın (parolayı dosyaya yazmayın):
   `ALTER ROLE studio_backend PASSWORD '<parola>';`
3. Supabase **Connect** panelinden host ve port bilgisini alın. Session pooler kullanıcı adı `studio_backend.<project-ref>` olur.
4. Bağlantıyı user-secrets'e kaydedin:

```sh
dotnet user-secrets set "ConnectionStrings:StudioDatabase" "Host=<host>;Port=<port>;Database=postgres;Username=<kullanici>;Password=<parola>;SSL Mode=VerifyFull;Timeout=15"
```

Bağlantı `appsettings.json` dosyasından okunmaz ve React'e verilmez. `studio` şeması Supabase Data API'ye açılmaz;
tablolarda RLS vardır ve `anon`, `authenticated`, `service_role` rollerinin erişimi kaldırılmıştır.

## Test

Uçtan uca kontrol: `dotnet build StudioManagement.csproj`, ardından `node scripts/verify-api.mjs` (geçici bellek verisiyle çalışır, Supabase'e bağlanmaz).
Birim testleri (xUnit, veritabanı gerekmez): `dotnet test tests/StudioManagement.Tests`.

## Public demo (isteğe bağlı)

`Dockerfile` ve `Production` ortamında API yalnızca bellek verisiyle çalışır ve yalnızca
`getDashboardSummary` ile `getTodaySessions` isteklerine yanıt verir.
