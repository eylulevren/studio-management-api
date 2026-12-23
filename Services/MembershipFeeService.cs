using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Varsayılan aylık aidatı ve her aya ait gerçek ödeme kaydını ayrı yönetir.
// [Armanio] Aidat listesi, yeni aidat kaydı, hatalı kaydı silme ve ödeme günü (paidAt) eklendi.
public class MembershipFeeService(IStudioRepository repository, MemberService members, StudioClock clock)
{
    public MonthlyFeeDto GetMonthlyFee(int id) => new(id, members.GetRequiredMember(id).MonthlyFee, "TRY");

    // Aylık aidat tutarını değiştirir; örneğin Aralık ayına ait bir ödeme kaydı oluşturmaz.
    public MonthlyFeeDto UpdateMonthlyFee(int id, MonthlyFeeRequest request)
    {
        members.GetRequiredMember(id);
        repository.UpdateMonthlyFee(id, InputRules.Money(request.MonthlyFee, "Aylık aidat"));
        return GetMonthlyFee(id);
    }

    public MembershipDueDto GetDue(int id, string period)
    {
        var member = members.GetRequiredMember(id);
        InputRules.Period(period);
        var due = repository.GetDue(id, period);
        // Kayıt yoksa sadece önerilen tutar gösterilir; ödeme yapılmış sayılmaz.
        return new MembershipDueDto(id, period, due?.Amount ?? member.MonthlyFee,
            due?.IsPaid ?? false, due is not null, "TRY", due is { IsPaid: true } ? due.PaidAt : null);
    }

    // Kayıt yoksa oluşturur, varsa tutarı ve ödendi/bekliyor durumunu değiştirir.
    public MembershipDueDto UpdateDue(int id, string period, MembershipDueRequest request)
    {
        members.GetRequiredMember(id);
        InputRules.Period(period);
        var amount = InputRules.Money(request.Amount, "Dönem tutarı");
        if (request.IsPaid is null) throw new ValidationException("isPaid alanı zorunludur.");
        var existing = repository.GetDue(id, period);
        if (existing is null) RequireReasonablePeriod(period);
        var paidAt = ResolvePaidAt(request.IsPaid.Value, request.PaidAt, existing?.PaidAt);
        repository.SaveDue(new MembershipDue(id, period, amount, request.IsPaid.Value, paidAt));
        return GetDue(id, period);
    }

    // [Armanio] Aidat listesi: dönem, üye ve durum (paid / pending) filtreleri isteğe bağlıdır.
    public IReadOnlyList<DueListItemDto> GetDues(string? period, int? memberId, string? status)
    {
        if (!string.IsNullOrEmpty(period)) InputRules.Period(period);
        bool? isPaid = status switch
        {
            null or "" or "all" => null,
            "paid" => true,
            "pending" => false,
            _ => throw new ValidationException("status yalnızca all, paid veya pending olabilir.")
        };
        return repository.GetDues(string.IsNullOrEmpty(period) ? null : period, memberId, isPaid)
            .Select(x => new DueListItemDto(x.MemberId, x.MemberName, x.Period, x.Amount, x.IsPaid, x.IsPaid ? x.PaidAt : null, "TRY"))
            .ToArray();
    }

    // [Armanio] Bu dönem için hiç aidat kaydı açılmamış üyeler; bekleyen veya gecikmiş listesinde görünmezler.
    public IReadOnlyList<MemberWithoutDueDto> GetMembersWithoutDue(string? period)
    {
        var recorded = repository.GetDues(InputRules.Period(period), null, null).Select(x => x.MemberId).ToHashSet();
        return repository.GetMembers().Where(x => !recorded.Contains(x.Id))
            .Select(x => new MemberWithoutDueDto(x.Id, x.Name, x.MonthlyFee)).ToArray();
    }

    // [Armanio] Yeni aidat kaydı. Aynı üye ve dönem için ikinci kayıt açılmaz (409).
    public MembershipDueDto CreateDue(CreateDueRequest request)
    {
        var member = members.GetRequiredMemberForInput(request.MemberId);
        var period = InputRules.Period(request.Period);
        RequireReasonablePeriod(period);
        // Tutar boş bırakılırsa üyenin tanımlı aylık aidatı kullanılır.
        if (request.Amount is null && member.MonthlyFee <= 0)
            throw new ValidationException("Bu üyenin aylık aidatı tanımlı değil; tutar girin.");
        var amount = InputRules.Money(request.Amount ?? member.MonthlyFee, "Tutar");
        if (request.IsPaid is null) throw new ValidationException("isPaid alanı zorunludur.");
        if (repository.GetDue(request.MemberId, period) is not null)
            throw new ConflictException("Bu üyenin bu döneme ait aidat kaydı zaten var. Listeden durumunu değiştirin.");
        var paidAt = ResolvePaidAt(request.IsPaid.Value, request.PaidAt, null);
        repository.SaveDue(new MembershipDue(request.MemberId, period, amount, request.IsPaid.Value, paidAt));
        return GetDue(request.MemberId, period);
    }

    // [Armanio] Dönemde kaydı olmayan ve aylık aidatı tanımlı üyelere bekleyen aidat açar. Var olan kayıtlara dokunmaz.
    public CreateMissingDuesDto CreateMissingDues(CreateMissingDuesRequest request)
    {
        var period = InputRules.Period(request.Period);
        RequireReasonablePeriod(period);
        return new CreateMissingDuesDto(period, repository.AddMissingDues(period));
    }

    // Yanlış yazılan yıl (ör. 9999) için kayıt açılmaz; en fazla 12 ay sonrası girilebilir.
    private void RequireReasonablePeriod(string period)
    {
        var last = clock.Today.AddMonths(12).ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        if (string.CompareOrdinal(period, last) > 0)
            throw new ValidationException("Aidat en fazla 12 ay sonrası için açılabilir.");
    }

    // [Armanio] Hatalı aidat kaydını siler; üye ve diğer dönemler etkilenmez.
    public void DeleteDue(int id, string period)
    {
        members.GetRequiredMember(id);
        InputRules.Period(period);
        repository.DeleteDue(id, period);
    }

    // Ödendi ise ödeme günü: gönderilen gün > önceki kayıttaki gün > bugün.
    // Bekliyor ise ödeme günü boşaltılır; veritabanındaki membership_dues_paid_at_check kuralı da bunu ister.
    private DateOnly? ResolvePaidAt(bool isPaid, DateOnly? requested, DateOnly? previous)
    {
        if (!isPaid) return null;
        var paidAt = requested ?? previous ?? clock.Today;
        if (paidAt > clock.Today) throw new ValidationException("Ödeme günü bugünden sonra olamaz.");
        if (paidAt.Year < 2000) throw new ValidationException("Geçerli bir ödeme günü girin.");
        return paidAt;
    }
}
