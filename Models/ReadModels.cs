namespace StudioManagement.Models;

// [Armanio] Veritabanına gidiş sayısını azaltmak için birlikte okunan veriler.
public record SessionDetail(Session Session, string Lesson, string Room, string Trainer);

public record Catalog(IReadOnlyList<Room> Rooms, IReadOnlyList<Trainer> Trainers, IReadOnlyList<LessonType> LessonTypes);

public record SummaryCounts(int Rooms, int Members, int Trainers);

// Haftayı kopyalarken eklenecek oturum ve ona kaydedilecek üyeler.
public record NewSession(Session Session, IReadOnlyList<int> MemberIds);
