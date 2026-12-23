namespace StudioManagement.Models;

// Üyenin belirli bir aya ait ödeme tutarını, ödeme durumunu ve ödendiyse ödeme gününü temsil eder.
// PaidAt, haftalık/aylık tahsilat raporunun hangi güne yazılacağını belirler.
public record MembershipDue(
    int MemberId,
    string Period,
    decimal Amount,
    bool IsPaid,
    DateOnly? PaidAt = null);

// [Armanio] Silinen üyenin ödenmiş aidatı: kime ait olduğu tutulmaz, yalnızca tahsilat raporunda sayılır.
public record ArchivedPayment(string Period, decimal Amount, DateOnly PaidAt);
