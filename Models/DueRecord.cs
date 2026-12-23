namespace StudioManagement.Models;

// [Armanio] Aidat listesinde ve raporda üyenin adıyla birlikte okunan aidat satırı.
public record DueRecord(
    int MemberId,
    string MemberName,
    string Period,
    decimal Amount,
    bool IsPaid,
    DateOnly? PaidAt);

// [Armanio] Raporun toplamları; veritabanında SUM/COUNT ile tek sorguda hesaplanır.
public record CollectionTotals(
    decimal Collected,
    int PaidCount,
    decimal Pending,
    int PendingCount,
    decimal PeriodPaid);

// [Armanio] Raporun gün gün tahsilat dağılımı.
public record DailyCollection(DateOnly Date, decimal Amount);
