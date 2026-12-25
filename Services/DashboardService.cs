using StudioManagement.DTOs;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Kartlardaki sayıları sabit yazmak yerine o anki kayıtlardan hesaplar.
public class DashboardService(IStudioRepository repository)
{
    public async Task<DashboardSummaryDto> GetSummaryAsync()
    {
        // [Armanio] Listeler indirilmez; üç sayı tek sorguda sayılır.
        var counts = await repository.GetSummaryCountsAsync();
        return new DashboardSummaryDto(counts.Rooms, counts.Members, counts.Trainers);
    }
}
