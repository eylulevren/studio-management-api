using System.ComponentModel.DataAnnotations;
using StudioManagement.DTOs;
using StudioManagement.Models;
using StudioManagement.Repositories;
using StudioManagement.Services;

namespace StudioManagement.Tests;

// [Armanio] İş kuralları, veritabanı olmadan bellek deposuyla sınanır. Çalıştırma: dotnet test tests/StudioManagement.Tests
public class ServiceTests
{
    private readonly StudioClock clock = new();
    private readonly MockStudioRepository repository;
    private readonly WaitlistService waitlist;
    private readonly MemberService members;
    private readonly RoomService rooms;
    private readonly SessionService sessions;
    private readonly MemberLessonService lessons;
    private readonly MembershipFeeService fees;

    // xUnit her test için sınıfı yeniden kurar; testler birbirinin verisini görmez.
    public ServiceTests()
    {
        repository = new MockStudioRepository(clock);
        waitlist = new WaitlistService(repository, clock);
        members = new MemberService(repository, waitlist);
        rooms = new RoomService(repository, clock, waitlist);
        sessions = new SessionService(repository, clock, waitlist);
        lessons = new MemberLessonService(repository, members, sessions, clock, waitlist);
        fees = new MembershipFeeService(repository, members, clock);
    }

    private SessionRequest Request(string time, int roomId = 1, int trainerId = 1, int days = 30) => new()
    {
        Date = clock.Today.AddDays(days), Time = time, LessonTypeId = 1, RoomId = roomId, TrainerId = trainerId
    };

    private async Task<int> AddDancerAsync(string name)
    {
        var member = await members.CreateAsync(new MemberRequest { Name = name });
        await lessons.UpdateLessonsAsync(member.Id, new MemberLessonsRequest { LessonTypeIds = [1] });
        return member.Id;
    }

    private async Task<int[]> BookedAsync(int sessionId) =>
        (await repository.GetBookingsForSessionAsync(sessionId)).Select(x => x.MemberId).ToArray();

    [Fact]
    public async Task Ayni_adli_uyelerden_yalnizca_secilen_silinir()
    {
        await members.DeleteAsync(7);
        var left = (await members.GetMembersAsync()).Where(x => x.Name == "Deniz Kara").Select(x => x.Id);
        Assert.Equal([8], left);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("a")]
    [InlineData("--")]
    public async Task Gecersiz_uye_adi_reddedilir(string name) =>
        await Assert.ThrowsAsync<ValidationException>(() => members.CreateAsync(new MemberRequest { Name = name }));

    [Fact]
    public async Task Oturumu_olan_salon_silinmez() =>
        await Assert.ThrowsAsync<ConflictException>(() => rooms.DeleteAsync(1));

    [Fact]
    public async Task Ayni_salonda_kesisen_iki_ders_olmaz()
    {
        await sessions.CreateAsync(Request("10.00"));
        await Assert.ThrowsAsync<ConflictException>(() => sessions.CreateAsync(Request("10.30", trainerId: 2)));
        await sessions.CreateAsync(Request("11.00", trainerId: 2));
    }

    [Fact]
    public async Task Odenmis_aidat_uye_silinince_tahsilatta_kalir()
    {
        var period = clock.Today.ToString("yyyy-MM");
        var reports = new ReportService(repository, clock);
        var before = (await reports.GetCollectionReportAsync("monthly", null)).Collected;
        var id = await AddDancerAsync("Aidat Üyesi");
        await fees.CreateDueAsync(new CreateDueRequest { MemberId = id, Period = period, Amount = 1000, IsPaid = true });
        await members.DeleteAsync(id);
        Assert.Equal(before + 1000, (await reports.GetCollectionReportAsync("monthly", null)).Collected);
    }

    [Fact]
    public async Task Dolu_derste_yer_acilinca_siradaki_uye_alinir()
    {
        var room = await rooms.CreateAsync(new RoomRequest { Name = "Tek Kişilik", Capacity = 1 });
        var lesson = await sessions.CreateAsync(Request("10.00", room.Id));
        var (first, second) = (await AddDancerAsync("Birinci Üye"), await AddDancerAsync("İkinci Üye"));
        await lessons.AddSessionAsync(first, new MemberSessionRequest { SessionId = lesson.Id });
        await waitlist.AddAsync(lesson.Id, second);

        await lessons.RemoveSessionAsync(first, lesson.Id);

        Assert.Equal([second], await BookedAsync(lesson.Id));
        Assert.Empty((await waitlist.GetAsync(lesson.Id)).Members);
    }

    [Fact]
    public async Task Derste_yer_varken_bekleme_listesine_yazilmaz()
    {
        var lesson = await sessions.CreateAsync(Request("10.00"));
        var id = await AddDancerAsync("Üçüncü Üye");
        await Assert.ThrowsAsync<ConflictException>(() => waitlist.AddAsync(lesson.Id, id));
    }

    [Fact]
    public void Ders_bir_saat_surer()
    {
        var first = new Session(1, new DateOnly(2026, 12, 1), new TimeOnly(23, 30), 1, 1, 1);
        Assert.True(first.Overlaps(first with { Date = new DateOnly(2026, 12, 2), Time = new TimeOnly(0, 15) }));
        Assert.False(first.Overlaps(first with { Date = new DateOnly(2026, 12, 2), Time = new TimeOnly(0, 30) }));
    }
}
