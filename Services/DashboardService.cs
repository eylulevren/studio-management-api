using StudioManagement.DTOs;
using StudioManagement.Repositories;

namespace StudioManagement.Services;

// Kartlardaki sayıları sabit yazmak yerine o anki kayıtlardan hesaplar.
public class DashboardService(IStudioRepository repository)
{
    public DashboardSummaryDto GetSummary()
    {
        // [Armanio] Listeler indirilmez; üç sayı tek sorguda sayılır.
        var counts = repository.GetSummaryCounts();
        return new DashboardSummaryDto(counts.Rooms, counts.Members, counts.Trainers);
    }
}
