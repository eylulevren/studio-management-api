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
    OccupancyData GetOccupancyData(DateOnly from, DateOnly to) =>
        new(GetSessionsBetween(from, to), GetBookingsBetween(from, to), GetRooms(), GetLessonTypes());
    PayoutData GetPayoutData(DateOnly from, DateOnly to) =>
        new(GetSessionsBetween(from, to), GetTrainerFees(), GetTrainers());
    CollectionData GetCollectionData(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods) =>
        new(GetCollectionTotals(from, to, pendingPeriods), GetDailyCollections(from, to));

    // Salon
    IReadOnlyList<Room> GetRooms();
    Room AddRoom(string name, int? capacity);        // [Armanio]
    void UpdateRoom(Room room);                      // [Armanio]
    void DeleteRoom(int id);                         // [Armanio]

    // Eğitmen
    IReadOnlyList<Trainer> GetTrainers();
    Trainer? GetTrainer(int id);
    IReadOnlyList<TrainerFee> GetTrainerFees();      // [Armanio] ücret geçmişi
    Trainer AddTrainer(string name, decimal hourlyFee, DateOnly feeFrom); // [Armanio]
    void UpdateTrainer(Trainer trainer, DateOnly feeFrom); // ücret feeFrom gününden itibaren geçerli olur
    void DeleteTrainer(int id);                      // [Armanio]

    // Ders türü
    IReadOnlyList<LessonType> GetLessonTypes();
    LessonType AddLessonType(string name);           // [Armanio]
    void UpdateLessonType(LessonType lessonType);    // [Armanio]
    void DeleteLessonType(int id);                   // [Armanio]
    int CountEnrollmentsForLessonType(int lessonTypeId); // [Armanio]

    // [Armanio] Üç listeyi ve özet sayıları veritabanına tek gidişte okur.
    Catalog GetCatalog();
    SummaryCounts GetSummaryCounts();

    // Ders programı
    // [Armanio] Oturumlar ders, salon ve eğitmen adlarıyla birlikte tek sorguda gelir.
    IReadOnlyList<SessionDetail> GetSessionDetails(DateOnly? from = null, DateOnly? to = null, int? roomId = null, int? id = null);
    void AddSessionsWithBookings(IReadOnlyList<NewSession> items); // [Armanio] ya hepsi eklenir ya hiçbiri
    IReadOnlyList<Session> GetSessions(DateOnly? date = null, int? roomId = null);
    IReadOnlyList<Session> GetSessionsBetween(DateOnly from, DateOnly to); // [Armanio] haftalık takvim
    IReadOnlyList<Session> GetSessionsForMember(int memberId); // [Armanio] üyenin katıldığı oturumlar tek sorguda
    Session? GetSession(int id);
    Session AddSession(Session session);
    void UpdateSession(Session session);
    void DeleteSession(int id);                      // [Armanio] oturumun katılım kayıtlarıyla birlikte
    int CountSessions(int? roomId = null, int? trainerId = null, int? lessonTypeId = null); // [Armanio]

    // Üye ve aylık aidat tutarı
    IReadOnlyList<Member> GetMembers();
    Member? GetMember(int id);
    Member AddMember(string name, decimal monthlyFee, string? phone, string? email);
    void UpdateMember(Member member);
    void UpdateMonthlyFee(int id, decimal amount);
    void DeleteMember(int id);                       // [Armanio] yalnızca bu kimlikteki üye; ödenmiş aidatları adsız arşivlenir

    // Üye ders türü kayıtları
    IReadOnlyList<Enrollment> GetEnrollments(int memberId);
    IReadOnlyList<int> GetEnrolledMemberIds(int lessonTypeId); // [Armanio]
    void ReplaceEnrollments(int memberId, IReadOnlyList<int> lessonTypeIds);

    // [Armanio] Üye–oturum katılım kayıtları
    IReadOnlyList<SessionBooking> GetBookingsForMember(int memberId);
    IReadOnlyList<SessionBooking> GetBookingsForSession(int sessionId);
    void AddBooking(SessionBooking booking);
    void DeleteBooking(int sessionId, int memberId);
    void SetAttendance(int sessionId, int memberId, bool? attended);              // [Armanio] yoklama
    IReadOnlyList<SessionBooking> GetBookingsBetween(DateOnly from, DateOnly to); // [Armanio] doluluk raporu

    // Aylık ödeme kayıtları
    MembershipDue? GetDue(int memberId, string period);
    void SaveDue(MembershipDue due);
    int AddMissingDues(string period);
    void DeleteDue(int memberId, string period);     // [Armanio]
    IReadOnlyList<DueRecord> GetDues(string? period, int? memberId, bool? isPaid); // [Armanio]

    // Silinen üyelerin arşivlenmiş ödemeleri de tahsilata dahildir.
    // [Armanio] Rapor: toplamlar veritabanında hesaplanır, tüm satırlar servise taşınmaz.
    CollectionTotals GetCollectionTotals(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods);
    IReadOnlyList<DailyCollection> GetDailyCollections(DateOnly from, DateOnly to);
}
