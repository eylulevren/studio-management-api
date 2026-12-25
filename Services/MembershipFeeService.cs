using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Varsayılan aylık aidatı ve her aya ait gerçek ödeme kaydını ayrı yönetir.
// [Armanio] Aidat listesi, yeni aidat kaydı, hatalı kaydı silme ve ödeme günü (paidAt) eklendi.
public class MembershipFeeService(IStudioRepository repository, MemberService members, StudioClock clock)
{
    public async Task<MonthlyFeeDto> GetMonthlyFeeAsync(int id) => new(id, (await members.GetRequiredMemberAsync(id)).MonthlyFee, "TRY");

    // Aylık aidat tutarını değiştirir; örneğin Aralık ayına ait bir ödeme kaydı oluşturmaz.
    public async Task<MonthlyFeeDto> UpdateMonthlyFeeAsync(int id, MonthlyFeeRequest request)
    {
        await members.GetRequiredMemberAsync(id);
        await repository.UpdateMonthlyFeeAsync(id, InputRules.Money(request.MonthlyFee, "Aylık aidat"));
        return await GetMonthlyFeeAsync(id);
    }

    public async Task<MembershipDueDto> GetDueAsync(int id, string period)
    {
        var member = await members.GetRequiredMemberAsync(id);
        InputRules.Period(period);
        var due = await repository.GetDueAsync(id, period);
        // Kayıt yoksa sadece önerilen tutar gösterilir; ödeme yapılmış sayılmaz.
        return new MembershipDueDto(id, period, due?.Amount ?? member.MonthlyFee,
            due?.IsPaid ?? false, due is not null, "TRY", due is { IsPaid: true } ? due.PaidAt : null);
    }

    // Kayıt yoksa oluşturur, varsa tutarı ve ödendi/bekliyor durumunu değiştirir.
    public async Task<MembershipDueDto> UpdateDueAsync(int id, string period, MembershipDueRequest request)
    {
        await members.GetRequiredMemberAsync(id);
        InputRules.Period(period);
        var amount = InputRules.Money(request.Amount, "Dönem tutarı");
        if (request.IsPaid is null) throw new ValidationException("isPaid alanı zorunludur.");
        var existing = await repository.GetDueAsync(id, period);
        if (existing is null) RequireReasonablePeriod(period);
        var paidAt = ResolvePaidAt(request.IsPaid.Value, request.PaidAt, existing?.PaidAt);
        await repository.SaveDueAsync(new MembershipDue(id, period, amount, request.IsPaid.Value, paidAt));
        return await GetDueAsync(id, period);
    }

    // [Armanio] Aidat listesi: dönem, üye ve durum (paid / pending) filtreleri isteğe bağlıdır.
    public async Task<IReadOnlyList<DueListItemDto>> GetDuesAsync(string? period, int? memberId, string? status)
    {
        if (!string.IsNullOrEmpty(period)) InputRules.Period(period);
        bool? isPaid = status switch
        {
            null or "" or "all" => null,
            "paid" => true,
            "pending" => false,
            _ => throw new ValidationException("status yalnızca all, paid veya pending olabilir.")
        };
        return (await repository.GetDuesAsync(string.IsNullOrEmpty(period) ? null : period, memberId, isPaid))
            .Select(x => new DueListItemDto(x.MemberId, x.MemberName, x.Period, x.Amount, x.IsPaid, x.IsPaid ? x.PaidAt : null, "TRY"))
            .ToArray();
    }

    // [Armanio] Bu dönem için hiç aidat kaydı açılmamış üyeler; bekleyen veya gecikmiş listesinde görünmezler.
    public async Task<IReadOnlyList<MemberWithoutDueDto>> GetMembersWithoutDueAsync(string? period)
    {
        var recorded = (await repository.GetDuesAsync(InputRules.Period(period), null, null)).Select(x => x.MemberId).ToHashSet();
        return (await repository.GetMembersAsync()).Where(x => !recorded.Contains(x.Id))
            .Select(x => new MemberWithoutDueDto(x.Id, x.Name, x.MonthlyFee)).ToArray();
    }

    // [Armanio] Yeni aidat kaydı. Aynı üye ve dönem için ikinci kayıt açılmaz (409).
    public async Task<MembershipDueDto> CreateDueAsync(CreateDueRequest request)
    {
        var member = await members.GetRequiredMemberForInputAsync(request.MemberId);
        var period = InputRules.Period(request.Period);
        RequireReasonablePeriod(period);
        // Tutar boş bırakılırsa üyenin tanımlı aylık aidatı kullanılır.
        if (request.Amount is null && member.MonthlyFee <= 0)
            throw new ValidationException("Bu üyenin aylık aidatı tanımlı değil; tutar girin.");
        var amount = InputRules.Money(request.Amount ?? member.MonthlyFee, "Tutar");
        if (request.IsPaid is null) throw new ValidationException("isPaid alanı zorunludur.");
        if (await repository.GetDueAsync(request.MemberId, period) is not null)
            throw new ConflictException("Bu üyenin bu döneme ait aidat kaydı zaten var. Listeden durumunu değiştirin.");
        var paidAt = ResolvePaidAt(request.IsPaid.Value, request.PaidAt, null);
        await repository.SaveDueAsync(new MembershipDue(request.MemberId, period, amount, request.IsPaid.Value, paidAt));
        return await GetDueAsync(request.MemberId, period);
    }

    // [Armanio] Dönemde kaydı olmayan ve aylık aidatı tanımlı üyelere bekleyen aidat açar. Var olan kayıtlara dokunmaz.
    public async Task<CreateMissingDuesDto> CreateMissingDuesAsync(CreateMissingDuesRequest request)
    {
        var period = InputRules.Period(request.Period);
        RequireReasonablePeriod(period);
        return new CreateMissingDuesDto(period, await repository.AddMissingDuesAsync(period));
    }

    // Yanlış yazılan yıl (ör. 9999) için kayıt açılmaz; en fazla 12 ay sonrası girilebilir.
    private void RequireReasonablePeriod(string period)
    {
        var last = clock.Today.AddMonths(12).ToString("yyyy-MM", System.Globalization.CultureInfo.InvariantCulture);
        if (string.CompareOrdinal(period, last) > 0)
            throw new ValidationException("Aidat en fazla 12 ay sonrası için açılabilir.");
    }

    // [Armanio] Hatalı aidat kaydını siler; üye ve diğer dönemler etkilenmez.
    public async Task DeleteDueAsync(int id, string period)
    {
        await members.GetRequiredMemberAsync(id);
        InputRules.Period(period);
        await repository.DeleteDueAsync(id, period);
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
