using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Üye profillerini yönetir; oluşturma veya güncellemede üye adını doğrular.
public class MemberService(IStudioRepository repository, WaitlistService waitlist)
{
    // Repository'den gelen üye kayıtlarını, ekrana gereken alanları taşıyan DTO'lara çevirir.
    public async Task<IReadOnlyList<MemberDto>> GetMembersAsync() => (await repository.GetMembersAsync()).Select(ToDto).ToArray();
    public async Task<MemberDto> GetByIdAsync(int id) => ToDto(await GetRequiredMemberAsync(id));
    public async Task<MemberDto> CreateAsync(MemberRequest request) => ToDto(await repository.AddMemberAsync(ValidateName(request.Name),
        request.MonthlyFee is null ? 0 : InputRules.Money(request.MonthlyFee, "Aylık aidat"),
        InputRules.Phone(request.Phone), InputRules.Email(request.Email)));

    public async Task<MemberDto> UpdateAsync(int id, MemberRequest request)
    {
        var member = await GetRequiredMemberAsync(id);
        await repository.UpdateMemberAsync(member with
        {
            Name = ValidateName(request.Name),
            MonthlyFee = request.MonthlyFee is null ? member.MonthlyFee : InputRules.Money(request.MonthlyFee, "Aylık aidat"),
            Phone = request.Phone is null ? member.Phone : InputRules.Phone(request.Phone),
            Email = request.Email is null ? member.Email : InputRules.Email(request.Email)
        });
        return await GetByIdAsync(id);
    }

    // [Armanio] Yalnızca bu kimlikteki üye silinir; aynı adlı başka üye etkilenmez.
    // Üyenin ders türü kayıtları, oturum katılımları ve aidatları da kaldırılır.
    // Ödenmiş aidatlar adsız olarak arşivlenir; geçmiş ayların tahsilat raporu değişmez.
    public async Task DeleteAsync(int id)
    {
        await GetRequiredMemberAsync(id);
        var booked = await repository.GetSessionsForMemberAsync(id);
        await repository.DeleteMemberAsync(id);
        // Silinen üyenin boşalttığı yerlere bekleme listesinden üye alınır.
        foreach (var session in booked) await waitlist.PromoteAsync(session.Id);
    }

    internal async Task<Member> GetRequiredMemberAsync(int id) => await repository.GetMemberAsync(id) ?? throw new KeyNotFoundException("Üye bulunamadı.");
    // [Armanio] Üye kimliği URL'de değil istek gövdesinde gelirse bulunamaması 404 değil 400'dür.
    internal async Task<Member> GetRequiredMemberForInputAsync(int id) => await repository.GetMemberAsync(id)
        ?? throw new System.ComponentModel.DataAnnotations.ValidationException("Seçilen üye mevcut değil.");
    private static MemberDto ToDto(Member member) => new(member.Id, member.Name, member.MonthlyFee, member.Phone, member.Email);

    private static string ValidateName(string? name) => InputRules.Name(name, "Üye adı");
}
