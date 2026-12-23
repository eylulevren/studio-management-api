namespace StudioManagement.DTOs;

// [Armanio] Haftalık/aylık tahsilat raporu. Tahsilat (ödenen) ile bekleyen aidat ayrı tutulur:
// biri ödenmiş, biri bekleyen iki 1.000 TL aidatta collected = 1000, pending = 1000 olur.
public record CollectionReportDto(
    string Type,
    DateOnly From,
    DateOnly To,
    decimal Collected,
    int PaidCount,
    decimal Pending,
    int PendingCount,
    string Currency,
    IReadOnlyList<DailyCollectionDto> Days,
    // Tahsilat oranı için: Period dönemine ait ödenmiş aidatların toplamı (ödeme günü fark etmez).
    string Period,
    decimal PeriodPaid);

public record DailyCollectionDto(DateOnly Date, decimal Amount);
