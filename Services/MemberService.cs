using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Üye profillerini yönetir; oluşturma veya güncellemede üye adını doğrular.
public class MemberService(IStudioRepository repository)
{
    // Repository'den gelen üye kayıtlarını, ekrana gereken alanları taşıyan DTO'lara çevirir.
    public IReadOnlyList<MemberDto> GetMembers() => repository.GetMembers().Select(ToDto).ToArray();
    public MemberDto GetById(int id) => ToDto(GetRequiredMember(id));
    public MemberDto Create(MemberRequest request) => ToDto(repository.AddMember(ValidateName(request.Name),
        request.MonthlyFee is null ? 0 : InputRules.Money(request.MonthlyFee, "Aylık aidat"),
        InputRules.Phone(request.Phone), InputRules.Email(request.Email)));

    public MemberDto Update(int id, MemberRequest request)
    {
        var member = GetRequiredMember(id);
        repository.UpdateMember(member with
        {
            Name = ValidateName(request.Name),
            MonthlyFee = request.MonthlyFee is null ? member.MonthlyFee : InputRules.Money(request.MonthlyFee, "Aylık aidat"),
            Phone = request.Phone is null ? member.Phone : InputRules.Phone(request.Phone),
            Email = request.Email is null ? member.Email : InputRules.Email(request.Email)
        });
        return GetById(id);
    }

    // [Armanio] Yalnızca bu kimlikteki üye silinir; aynı adlı başka üye etkilenmez.
    // Üyenin ders türü kayıtları, oturum katılımları ve aidatları da kaldırılır.
    // Ödenmiş aidatlar adsız olarak arşivlenir; geçmiş ayların tahsilat raporu değişmez.
    public void Delete(int id)
    {
        GetRequiredMember(id);
        repository.DeleteMember(id);
    }

    internal Member GetRequiredMember(int id) => repository.GetMember(id) ?? throw new KeyNotFoundException("Üye bulunamadı.");
    // [Armanio] Üye kimliği URL'de değil istek gövdesinde gelirse bulunamaması 404 değil 400'dür.
    internal Member GetRequiredMemberForInput(int id) => repository.GetMember(id)
        ?? throw new System.ComponentModel.DataAnnotations.ValidationException("Seçilen üye mevcut değil.");
    private static MemberDto ToDto(Member member) => new(member.Id, member.Name, member.MonthlyFee, member.Phone, member.Email);

    private static string ValidateName(string? name) => InputRules.Name(name, "Üye adı");
}
