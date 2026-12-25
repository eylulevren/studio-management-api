using StudioManagement.Models;

namespace StudioManagement.Repositories;

// Veri okumak veya yazmak için hangi metotların kullanılacağını tanımlar.
// Servis aynı metotları çağırır; verinin bellekten mi veritabanından mı geldiğini bilmez.
// [Armanio] ile işaretli metotlar başlangıç projesine sonradan eklendi.
public record OccupancyData(IReadOnlyList<Session> Sessions, IReadOnlyList<SessionBooking> Bookings,
    IReadOnlyList<Room> Rooms, IReadOnlyList<LessonType> LessonTypes);
public record PayoutData(IReadOnlyList<Session> Sessions, IReadOnlyList<TrainerFee> Fees, IReadOnlyList<Trainer> Trainers);
public record CollectionData(CollectionTotals Totals, IReadOnlyList<DailyCollection> Daily);

public interface IStudioRepository
{
    // [Armanio] Rapor ekranlarının ihtiyaç duyduğu listeler birlikte istenir. PostgreSQL bunları tek gidişte okur;
    // bellek deposu aşağıdaki hazır gövdeleri kullanır.
    async Task<OccupancyData> GetOccupancyDataAsync(DateOnly from, DateOnly to) =>
        new(await GetSessionsBetweenAsync(from, to), await GetBookingsBetweenAsync(from, to), await GetRoomsAsync(), await GetLessonTypesAsync());
    async Task<PayoutData> GetPayoutDataAsync(DateOnly from, DateOnly to) =>
        new(await GetSessionsBetweenAsync(from, to), await GetTrainerFeesAsync(), await GetTrainersAsync());
    async Task<CollectionData> GetCollectionDataAsync(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods) =>
        new(await GetCollectionTotalsAsync(from, to, pendingPeriods), await GetDailyCollectionsAsync(from, to));

    // Salon
    Task<IReadOnlyList<Room>> GetRoomsAsync();
    Task<Room> AddRoomAsync(string name, int? capacity);        // [Armanio]
    Task UpdateRoomAsync(Room room);                      // [Armanio]
    Task DeleteRoomAsync(int id);                         // [Armanio]

    // Eğitmen
    Task<IReadOnlyList<Trainer>> GetTrainersAsync();
    Task<Trainer?> GetTrainerAsync(int id);
    Task<IReadOnlyList<TrainerFee>> GetTrainerFeesAsync();      // [Armanio] ücret geçmişi
    Task<Trainer> AddTrainerAsync(string name, decimal hourlyFee, DateOnly feeFrom); // [Armanio]
    Task UpdateTrainerAsync(Trainer trainer, DateOnly feeFrom); // ücret feeFrom gününden itibaren geçerli olur
    Task DeleteTrainerAsync(int id);                      // [Armanio]

    // Ders türü
    Task<IReadOnlyList<LessonType>> GetLessonTypesAsync();
    Task<LessonType> AddLessonTypeAsync(string name);           // [Armanio]
    Task UpdateLessonTypeAsync(LessonType lessonType);    // [Armanio]
    Task DeleteLessonTypeAsync(int id);                   // [Armanio]
    Task<int> CountEnrollmentsForLessonTypeAsync(int lessonTypeId); // [Armanio]

    // [Armanio] Üç listeyi ve özet sayıları veritabanına tek gidişte okur.
    Task<Catalog> GetCatalogAsync();
    Task<SummaryCounts> GetSummaryCountsAsync();

    // Ders programı
    // [Armanio] Oturumlar ders, salon ve eğitmen adlarıyla birlikte tek sorguda gelir.
    Task<IReadOnlyList<SessionDetail>> GetSessionDetailsAsync(DateOnly? from = null, DateOnly? to = null, int? roomId = null, int? id = null);
    Task AddSessionsWithBookingsAsync(IReadOnlyList<NewSession> items); // [Armanio] ya hepsi eklenir ya hiçbiri
    Task<IReadOnlyList<Session>> GetSessionsAsync(DateOnly? date = null, int? roomId = null);
    Task<IReadOnlyList<Session>> GetSessionsBetweenAsync(DateOnly from, DateOnly to); // [Armanio] haftalık takvim
    Task<IReadOnlyList<Session>> GetSessionsForMemberAsync(int memberId); // [Armanio] üyenin katıldığı oturumlar tek sorguda
    Task<Session?> GetSessionAsync(int id);
    Task<Session> AddSessionAsync(Session session);
    Task UpdateSessionAsync(Session session);
    Task DeleteSessionAsync(int id);                      // [Armanio] oturumun katılım kayıtlarıyla birlikte
    Task<int> CountSessionsAsync(int? roomId = null, int? trainerId = null, int? lessonTypeId = null); // [Armanio]

    // Üye ve aylık aidat tutarı
    Task<IReadOnlyList<Member>> GetMembersAsync();
    Task<Member?> GetMemberAsync(int id);
    Task<Member> AddMemberAsync(string name, decimal monthlyFee, string? phone, string? email);
    Task UpdateMemberAsync(Member member);
    Task UpdateMonthlyFeeAsync(int id, decimal amount);
    Task DeleteMemberAsync(int id);                       // [Armanio] yalnızca bu kimlikteki üye; ödenmiş aidatları adsız arşivlenir

    // Üye ders türü kayıtları
    Task<IReadOnlyList<Enrollment>> GetEnrollmentsAsync(int memberId);
    Task<IReadOnlyList<int>> GetEnrolledMemberIdsAsync(int lessonTypeId); // [Armanio]
    Task ReplaceEnrollmentsAsync(int memberId, IReadOnlyList<int> lessonTypeIds);

    // [Armanio] Üye–oturum katılım kayıtları
    Task<IReadOnlyList<SessionBooking>> GetBookingsForMemberAsync(int memberId);
    Task<IReadOnlyList<SessionBooking>> GetBookingsForSessionAsync(int sessionId);
    Task AddBookingAsync(SessionBooking booking);
    Task DeleteBookingAsync(int sessionId, int memberId);
    Task SetAttendanceAsync(int sessionId, int memberId, bool? attended);              // [Armanio] yoklama
    Task<IReadOnlyList<SessionBooking>> GetBookingsBetweenAsync(DateOnly from, DateOnly to); // [Armanio] doluluk raporu

    // Aylık ödeme kayıtları
    Task<MembershipDue?> GetDueAsync(int memberId, string period);
    Task SaveDueAsync(MembershipDue due);
    Task<int> AddMissingDuesAsync(string period);
    Task DeleteDueAsync(int memberId, string period);     // [Armanio]
    Task<IReadOnlyList<DueRecord>> GetDuesAsync(string? period, int? memberId, bool? isPaid); // [Armanio]

    // Silinen üyelerin arşivlenmiş ödemeleri de tahsilata dahildir.
    // [Armanio] Rapor: toplamlar veritabanında hesaplanır, tüm satırlar servise taşınmaz.
    Task<CollectionTotals> GetCollectionTotalsAsync(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods);
    Task<IReadOnlyList<DailyCollection>> GetDailyCollectionsAsync(DateOnly from, DateOnly to);

    // [Armanio] Bekleme listesi (database/07_waitlist_overlap.sql). Tablo yoksa HasWaitlist false döner.
    bool HasWaitlist { get; }
    Task<IReadOnlyList<int>> GetWaitlistAsync(int sessionId);   // üye numaraları, sıraya giriş sırasıyla
    Task AddToWaitlistAsync(int sessionId, int memberId);
    Task RemoveFromWaitlistAsync(int sessionId, int memberId); // listede yoksa bir şey yapmaz
}
