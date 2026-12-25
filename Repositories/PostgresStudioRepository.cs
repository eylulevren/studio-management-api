using Npgsql;
using StudioManagement.Models;

namespace StudioManagement.Repositories;

// Kayıtları kalıcı saklamak için aynı veri işlemlerini PostgreSQL’de (Supabase) yürütür.
// Aynı sözleşme ve modeller: Controller / Service / DTO katmanları değişmez.
// [Armanio] Silme, CRUD, katılım kaydı ve rapor sorguları eklendi (database/03_armanio.sql gerekir).
public class PostgresStudioRepository(NpgsqlDataSource dataSource) : IStudioRepository
{
    private const string SessionsBetweenSql = """
        SELECT id, session_date, start_time, lesson_type_id, room_id, trainer_id FROM studio.sessions
        WHERE session_date BETWEEN @from AND @to ORDER BY session_date, start_time, id
        """;
    private const string BookingsBetweenSql = """
        SELECT b.session_id, b.member_id, b.attended FROM studio.session_bookings b
        JOIN studio.sessions s ON s.id = b.session_id WHERE s.session_date BETWEEN @from AND @to
        """;
    private const string CollectionTotalsSql = """
        SELECT
        coalesce(sum(amount) FILTER (WHERE is_paid AND paid_at BETWEEN @from AND @to), 0),
        count(*) FILTER (WHERE is_paid AND paid_at BETWEEN @from AND @to)::int,
        coalesce(sum(amount) FILTER (WHERE NOT is_paid AND period = ANY(@periods)), 0),
        count(*) FILTER (WHERE NOT is_paid AND period = ANY(@periods))::int,
        coalesce(sum(amount) FILTER (WHERE is_paid AND period = ANY(@periods)), 0)
        FROM (
        SELECT period, amount, is_paid, paid_at FROM studio.membership_dues
        UNION ALL SELECT period, amount, true, paid_at FROM studio.archived_payments
        ) AS payments
        WHERE (is_paid AND paid_at BETWEEN @from AND @to) OR period = ANY(@periods)
        """;
    private const string DailyCollectionsSql = """
        SELECT paid_at, sum(amount) FROM (
        SELECT paid_at, amount FROM studio.membership_dues WHERE is_paid
        UNION ALL SELECT paid_at, amount FROM studio.archived_payments
        ) AS payments
        WHERE paid_at BETWEEN @from AND @to GROUP BY paid_at ORDER BY paid_at
        """;
    private const string RoomsSql = "SELECT id, name, capacity FROM studio.rooms ORDER BY id";
    private const string TrainersSql = "SELECT id, name, hourly_fee FROM studio.trainers ORDER BY id";
    private const string LessonTypesSql = "SELECT id, name FROM studio.lesson_types ORDER BY id";
    private const string TrainerFeesSql = "SELECT trainer_id, effective_from, hourly_fee FROM studio.trainer_fees ORDER BY trainer_id, effective_from";

    public void CheckConnection()
    {
        using var command = dataSource.CreateCommand("""
            SELECT id, name, capacity FROM studio.rooms LIMIT 0;
            SELECT id, name, hourly_fee FROM studio.trainers LIMIT 0;
            SELECT id, name FROM studio.lesson_types LIMIT 0;
            SELECT id, session_date, start_time, lesson_type_id, room_id, trainer_id FROM studio.sessions LIMIT 0;
            SELECT id, name, monthly_fee, phone, email FROM studio.members LIMIT 0;
            SELECT member_id, lesson_type_id FROM studio.enrollments LIMIT 0;
            SELECT member_id, period, amount, is_paid, paid_at FROM studio.membership_dues LIMIT 0;
            SELECT session_id, member_id, attended FROM studio.session_bookings LIMIT 0;
            SELECT trainer_id, effective_from, hourly_fee FROM studio.trainer_fees LIMIT 0;
            SELECT period, amount, paid_at FROM studio.archived_payments LIMIT 0;
            """);
        command.ExecuteNonQuery();
    }

    // Salon
    public IReadOnlyList<Room> GetRooms() => Query(RoomsSql, ReadRoom);
    public Room AddRoom(string name, int? capacity) => Query("INSERT INTO studio.rooms (name, capacity) VALUES (@name, @capacity) RETURNING id, name, capacity",
        ReadRoom, ("name", name), ("capacity", capacity)).Single();
    public void UpdateRoom(Room room) => Update("UPDATE studio.rooms SET name = @name, capacity = @capacity WHERE id = @id",
        ("name", room.Name), ("capacity", room.Capacity), ("id", room.Id));
    public void DeleteRoom(int id) => Update("DELETE FROM studio.rooms WHERE id = @id", ("id", id));

    // Eğitmen
    public IReadOnlyList<Trainer> GetTrainers() => Query(TrainersSql, ReadTrainer);
    public Trainer? GetTrainer(int id) => Query("SELECT id, name, hourly_fee FROM studio.trainers WHERE id = @id",
        ReadTrainer, ("id", id)).SingleOrDefault();
    // Ücret geçmişi (database/05_history.sql): eğitmen ve geçmiş satırı aynı transaction'da yazılır.
    public IReadOnlyList<TrainerFee> GetTrainerFees() => Query(
        TrainerFeesSql,
        ReadFee);
    public Trainer AddTrainer(string name, decimal hourlyFee, DateOnly feeFrom)
    {
        using var connection = dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var insert = new NpgsqlCommand("INSERT INTO studio.trainers (name, hourly_fee) VALUES (@name, @fee) RETURNING id", connection, transaction);
        insert.Parameters.AddWithValue("name", name);
        insert.Parameters.AddWithValue("fee", hourlyFee);
        var trainer = new Trainer((int)insert.ExecuteScalar()!, name, hourlyFee);
        SaveTrainerFee(connection, transaction, trainer, feeFrom);
        transaction.Commit();
        return trainer;
    }
    public void UpdateTrainer(Trainer trainer, DateOnly feeFrom)
    {
        using var connection = dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var update = new NpgsqlCommand("UPDATE studio.trainers SET name = @name, hourly_fee = @fee WHERE id = @id", connection, transaction);
        update.Parameters.AddWithValue("name", trainer.Name);
        update.Parameters.AddWithValue("fee", trainer.HourlyFee);
        update.Parameters.AddWithValue("id", trainer.Id);
        if (update.ExecuteNonQuery() == 0) throw new KeyNotFoundException("Kayıt bulunamadı.");
        SaveTrainerFee(connection, transaction, trainer, feeFrom);
        transaction.Commit();
    }
    // Aynı gün ikinci değişiklik yeni satır açmaz, o günün ücretini düzeltir.
    private static void SaveTrainerFee(NpgsqlConnection connection, NpgsqlTransaction transaction, Trainer trainer, DateOnly feeFrom)
    {
        using var command = new NpgsqlCommand("""
            INSERT INTO studio.trainer_fees (trainer_id, effective_from, hourly_fee) VALUES (@id, @from, @fee)
            ON CONFLICT (trainer_id, effective_from) DO UPDATE SET hourly_fee = EXCLUDED.hourly_fee
            """, connection, transaction);
        command.Parameters.AddWithValue("id", trainer.Id);
        command.Parameters.AddWithValue("from", feeFrom);
        command.Parameters.AddWithValue("fee", trainer.HourlyFee);
        command.ExecuteNonQuery();
    }
    public void DeleteTrainer(int id) => InTransaction(
        ("DELETE FROM studio.trainer_fees WHERE trainer_id = @id", false),
        ("DELETE FROM studio.trainers WHERE id = @id", true), id);

    // Ders türü
    public IReadOnlyList<LessonType> GetLessonTypes() => Query(LessonTypesSql, ReadLessonType);
    public LessonType AddLessonType(string name) => Query("INSERT INTO studio.lesson_types (name) VALUES (@name) RETURNING id, name",
        ReadLessonType, ("name", name)).Single();
    public void UpdateLessonType(LessonType lessonType) => Update("UPDATE studio.lesson_types SET name = @name WHERE id = @id",
        ("name", lessonType.Name), ("id", lessonType.Id));
    public void DeleteLessonType(int id) => Update("DELETE FROM studio.lesson_types WHERE id = @id", ("id", id));
    public int CountEnrollmentsForLessonType(int lessonTypeId) => Scalar(
        "SELECT count(*)::int FROM studio.enrollments WHERE lesson_type_id = @id", ("id", lessonTypeId));

    public Catalog GetCatalog()
    {
        using var command = dataSource.CreateCommand("""
            SELECT id, name, capacity FROM studio.rooms ORDER BY id;
            SELECT id, name, hourly_fee FROM studio.trainers ORDER BY id;
            SELECT id, name FROM studio.lesson_types ORDER BY id
            """);
        using var reader = command.ExecuteReader();
        var rooms = new List<Room>();
        while (reader.Read()) rooms.Add(ReadRoom(reader));
        reader.NextResult();
        var trainers = new List<Trainer>();
        while (reader.Read()) trainers.Add(ReadTrainer(reader));
        reader.NextResult();
        var lessons = new List<LessonType>();
        while (reader.Read()) lessons.Add(ReadLessonType(reader));
        return new Catalog(rooms, trainers, lessons);
    }

    public SummaryCounts GetSummaryCounts() => Query("""
        SELECT (SELECT count(*)::int FROM studio.rooms), (SELECT count(*)::int FROM studio.members),
               (SELECT count(*)::int FROM studio.trainers)
        """, row => new SummaryCounts(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2))).Single();

    // Ders programı
    public IReadOnlyList<SessionDetail> GetSessionDetails(DateOnly? from = null, DateOnly? to = null, int? roomId = null, int? id = null)
    {
        var sql = """
            SELECT s.id, s.session_date, s.start_time, s.lesson_type_id, s.room_id, s.trainer_id, l.name, r.name, t.name
            FROM studio.sessions s
            JOIN studio.lesson_types l ON l.id = s.lesson_type_id
            JOIN studio.rooms r ON r.id = s.room_id
            JOIN studio.trainers t ON t.id = s.trainer_id
            WHERE true
            """;
        var parameters = new List<(string, object?)>();
        if (from.HasValue) { sql += " AND s.session_date >= @from"; parameters.Add(("from", from.Value)); }
        if (to.HasValue) { sql += " AND s.session_date <= @to"; parameters.Add(("to", to.Value)); }
        if (roomId.HasValue) { sql += " AND s.room_id = @room"; parameters.Add(("room", roomId.Value)); }
        if (id.HasValue) { sql += " AND s.id = @id"; parameters.Add(("id", id.Value)); }
        return Query(sql + " ORDER BY s.session_date, s.start_time, s.id",
            row => new SessionDetail(ReadSession(row), row.GetString(6), row.GetString(7), row.GetString(8)), parameters.ToArray());
    }

    // Oturumlar ve katılımları tek pakette (tek gidiş) ve tek transaction'da yazılır.
    public void AddSessionsWithBookings(IReadOnlyList<NewSession> items)
    {
        if (items.Count == 0) return;
        using var connection = dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        using var batch = new NpgsqlBatch(connection, transaction);
        foreach (var (session, memberIds) in items)
        {
            var command = new NpgsqlBatchCommand("""
                WITH added AS (
                    INSERT INTO studio.sessions (session_date, start_time, lesson_type_id, room_id, trainer_id)
                    VALUES (@date, @time, @lesson, @room, @trainer) RETURNING id)
                INSERT INTO studio.session_bookings (session_id, member_id)
                SELECT added.id, member.id FROM added CROSS JOIN unnest(@members) AS member(id)
                """);
            command.Parameters.AddWithValue("date", session.Date);
            command.Parameters.AddWithValue("time", session.Time);
            command.Parameters.AddWithValue("lesson", session.LessonTypeId);
            command.Parameters.AddWithValue("room", session.RoomId);
            command.Parameters.AddWithValue("trainer", session.TrainerId);
            command.Parameters.AddWithValue("members", memberIds.ToArray());
            batch.BatchCommands.Add(command);
        }
        batch.ExecuteNonQuery();
        transaction.Commit();
    }

    public IReadOnlyList<Session> GetSessions(DateOnly? date = null, int? roomId = null)
    {
        var sql = "SELECT id, session_date, start_time, lesson_type_id, room_id, trainer_id FROM studio.sessions WHERE true";
        var parameters = new List<(string, object?)>();
        if (date.HasValue) { sql += " AND session_date = @date"; parameters.Add(("date", date.Value)); }
        if (roomId.HasValue) { sql += " AND room_id = @room"; parameters.Add(("room", roomId.Value)); }
        return Query(sql + " ORDER BY session_date, start_time, id", ReadSession, parameters.ToArray());
    }
    public IReadOnlyList<Session> GetSessionsBetween(DateOnly from, DateOnly to) => Query(SessionsBetweenSql, ReadSession, ("from", from), ("to", to));
    public IReadOnlyList<Session> GetSessionsForMember(int memberId) => Query("""
        SELECT s.id, s.session_date, s.start_time, s.lesson_type_id, s.room_id, s.trainer_id
        FROM studio.sessions s JOIN studio.session_bookings b ON b.session_id = s.id
        WHERE b.member_id = @id ORDER BY s.session_date, s.start_time, s.id
        """, ReadSession, ("id", memberId));
    public Session? GetSession(int id) => Query("""
        SELECT id, session_date, start_time, lesson_type_id, room_id, trainer_id
        FROM studio.sessions WHERE id = @id
        """, ReadSession, ("id", id)).SingleOrDefault();
    public Session AddSession(Session session) => Query("""
        INSERT INTO studio.sessions (session_date, start_time, lesson_type_id, room_id, trainer_id)
        VALUES (@date, @time, @lesson, @room, @trainer)
        RETURNING id, session_date, start_time, lesson_type_id, room_id, trainer_id
        """, ReadSession, ("date", session.Date), ("time", session.Time), ("lesson", session.LessonTypeId),
        ("room", session.RoomId), ("trainer", session.TrainerId)).Single();
    public void UpdateSession(Session session) => Update("""
        UPDATE studio.sessions SET session_date = @date, start_time = @time,
        lesson_type_id = @lesson, room_id = @room, trainer_id = @trainer WHERE id = @id
        """, ("date", session.Date), ("time", session.Time), ("lesson", session.LessonTypeId),
        ("room", session.RoomId), ("trainer", session.TrainerId), ("id", session.Id));
    // Oturum ve o oturumun katılım kayıtları tek transaction'da silinir; üyeler etkilenmez.
    public void DeleteSession(int id) => InTransaction(
        ("DELETE FROM studio.session_bookings WHERE session_id = @id", false),
        ("DELETE FROM studio.sessions WHERE id = @id", true), id);
    public int CountSessions(int? roomId = null, int? trainerId = null, int? lessonTypeId = null) => Scalar("""
        SELECT count(*)::int FROM studio.sessions
        WHERE (@room::int IS NULL OR room_id = @room) AND (@trainer::int IS NULL OR trainer_id = @trainer)
          AND (@lesson::int IS NULL OR lesson_type_id = @lesson)
        """, ("room", roomId), ("trainer", trainerId), ("lesson", lessonTypeId));

    // Üye ve aylık aidat tutarı
    public IReadOnlyList<Member> GetMembers() => Query("SELECT id, name, monthly_fee, phone, email FROM studio.members ORDER BY id", ReadMember);
    public Member? GetMember(int id) => Query("SELECT id, name, monthly_fee, phone, email FROM studio.members WHERE id = @id",
        ReadMember, ("id", id)).SingleOrDefault();
    public Member AddMember(string name, decimal monthlyFee, string? phone, string? email) => Query("""
        INSERT INTO studio.members (name, monthly_fee, phone, email) VALUES (@name, @fee, @phone, @email)
        RETURNING id, name, monthly_fee, phone, email
        """, ReadMember, ("name", name), ("fee", monthlyFee), ("phone", phone), ("email", email)).Single();
    public void UpdateMember(Member member) => Update("UPDATE studio.members SET name = @name, monthly_fee = @fee, phone = @phone, email = @email WHERE id = @id",
        ("name", member.Name), ("fee", member.MonthlyFee), ("phone", member.Phone), ("email", member.Email), ("id", member.Id));
    public void UpdateMonthlyFee(int id, decimal amount) => Update("UPDATE studio.members SET monthly_fee = @amount WHERE id = @id",
        ("amount", amount), ("id", id));
    // WHERE id = @id: aynı adı taşıyan diğer üyeye dokunulmaz. Bağlı kayıtlar önce silinir.
    // Ödenmiş aidatlar üye bilgisi olmadan arşive kopyalanır; geçmiş tahsilat raporu azalmaz.
    public void DeleteMember(int id) => InTransaction([
        ("INSERT INTO studio.archived_payments (period, amount, paid_at) SELECT period, amount, paid_at FROM studio.membership_dues WHERE member_id = @id AND is_paid", false),
        ("DELETE FROM studio.session_bookings WHERE member_id = @id", false),
        ("DELETE FROM studio.enrollments WHERE member_id = @id", false),
        ("DELETE FROM studio.membership_dues WHERE member_id = @id", false),
        ("DELETE FROM studio.members WHERE id = @id", true)], id);

    // Üye ders türü kayıtları
    public IReadOnlyList<Enrollment> GetEnrollments(int memberId) => Query("""
        SELECT member_id, lesson_type_id FROM studio.enrollments WHERE member_id = @id ORDER BY lesson_type_id
        """, row => new Enrollment(row.GetInt32(0), row.GetInt32(1)), ("id", memberId));

    public IReadOnlyList<int> GetEnrolledMemberIds(int lessonTypeId) => Query(
        "SELECT member_id FROM studio.enrollments WHERE lesson_type_id = @id", row => row.GetInt32(0), ("id", lessonTypeId));

    public void ReplaceEnrollments(int memberId, IReadOnlyList<int> lessonTypeIds)
    {
        using var connection = dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        // Aynı üyenin iki eşzamanlı değişikliği birbirinin derslerini karıştırmaz.
        using var memberLock = new NpgsqlCommand("SELECT id FROM studio.members WHERE id = @id FOR UPDATE", connection, transaction);
        memberLock.Parameters.AddWithValue("id", memberId);
        if (memberLock.ExecuteScalar() is null) throw new KeyNotFoundException("Üye bulunamadı.");
        using var delete = new NpgsqlCommand("DELETE FROM studio.enrollments WHERE member_id = @id", connection, transaction);
        delete.Parameters.AddWithValue("id", memberId);
        delete.ExecuteNonQuery();
        foreach (var lessonId in lessonTypeIds)
        {
            using var insert = new NpgsqlCommand("INSERT INTO studio.enrollments (member_id, lesson_type_id) VALUES (@member, @lesson)", connection, transaction);
            insert.Parameters.AddWithValue("member", memberId);
            insert.Parameters.AddWithValue("lesson", lessonId);
            insert.ExecuteNonQuery();
        }
        transaction.Commit();
    }

    // Üye–oturum katılım kayıtları
    public IReadOnlyList<SessionBooking> GetBookingsForMember(int memberId) => Query(
        "SELECT session_id, member_id, attended FROM studio.session_bookings WHERE member_id = @id",
        ReadBooking, ("id", memberId));
    public IReadOnlyList<SessionBooking> GetBookingsForSession(int sessionId) => Query(
        "SELECT session_id, member_id, attended FROM studio.session_bookings WHERE session_id = @id ORDER BY member_id",
        ReadBooking, ("id", sessionId));
    public void AddBooking(SessionBooking booking) => Update(
        "INSERT INTO studio.session_bookings (session_id, member_id) VALUES (@session, @member)",
        ("session", booking.SessionId), ("member", booking.MemberId));
    // Yalnızca bu üye–oturum satırı silinir; üye ve oturum kayıtları korunur.
    public void DeleteBooking(int sessionId, int memberId) => Update(
        "DELETE FROM studio.session_bookings WHERE session_id = @session AND member_id = @member",
        ("session", sessionId), ("member", memberId));

    public void SetAttendance(int sessionId, int memberId, bool? attended) => Update(
        "UPDATE studio.session_bookings SET attended = @attended WHERE session_id = @session AND member_id = @member",
        ("attended", attended), ("session", sessionId), ("member", memberId));
    // Tarih aralığındaki oturumların katılım kayıtları tek sorguda okunur.
    public IReadOnlyList<SessionBooking> GetBookingsBetween(DateOnly from, DateOnly to) => Query(BookingsBetweenSql, ReadBooking, ("from", from), ("to", to));

    // Aylık ödeme kayıtları
    public MembershipDue? GetDue(int memberId, string period) => Query("""
        SELECT member_id, period, amount, is_paid, paid_at FROM studio.membership_dues
        WHERE member_id = @id AND period = @period
        """, row => new MembershipDue(row.GetInt32(0), row.GetString(1), row.GetDecimal(2), row.GetBoolean(3),
            row.IsDBNull(4) ? null : row.GetFieldValue<DateOnly>(4)),
        ("id", memberId), ("period", period)).SingleOrDefault();
    public void SaveDue(MembershipDue due) => Update("""
        INSERT INTO studio.membership_dues (member_id, period, amount, is_paid, paid_at)
        VALUES (@id, @period, @amount, @paid, @paidAt)
        ON CONFLICT (member_id, period) DO UPDATE
        SET amount = EXCLUDED.amount, is_paid = EXCLUDED.is_paid, paid_at = EXCLUDED.paid_at
        """, ("id", due.MemberId), ("period", due.Period), ("amount", due.Amount), ("paid", due.IsPaid), ("paidAt", due.PaidAt));
    // Eksik aidatlar tek sorguda eklenir; var olan kayıtlar değişmez.
    public int AddMissingDues(string period)
    {
        using var command = CreateCommand("""
            INSERT INTO studio.membership_dues (member_id, period, amount, is_paid)
            SELECT id, @period, monthly_fee, false FROM studio.members WHERE monthly_fee > 0
            ON CONFLICT (member_id, period) DO NOTHING
            """, [("period", period)]);
        return command.ExecuteNonQuery();
    }
    public void DeleteDue(int memberId, string period) => Update(
        "DELETE FROM studio.membership_dues WHERE member_id = @id AND period = @period",
        ("id", memberId), ("period", period));
    public IReadOnlyList<DueRecord> GetDues(string? period, int? memberId, bool? isPaid) => Query("""
        SELECT d.member_id, m.name, d.period, d.amount, d.is_paid, d.paid_at
        FROM studio.membership_dues d JOIN studio.members m ON m.id = d.member_id
        WHERE (@period::text IS NULL OR d.period = @period) AND (@member::int IS NULL OR d.member_id = @member)
          AND (@paid::boolean IS NULL OR d.is_paid = @paid)
        ORDER BY d.period DESC, m.name, d.member_id
        """, row => new DueRecord(row.GetInt32(0), row.GetString(1), row.GetString(2), row.GetDecimal(3), row.GetBoolean(4),
            row.IsDBNull(5) ? null : row.GetFieldValue<DateOnly>(5)),
        ("period", period), ("member", memberId), ("paid", isPaid));

    // Rapor: SUM ve COUNT veritabanında çalışır; API'ye yalnızca dört sayı gelir.
    public CollectionTotals GetCollectionTotals(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods) => Query(CollectionTotalsSql, ReadTotals,
        ("from", from), ("to", to), ("periods", pendingPeriods.ToArray())).Single();
    public IReadOnlyList<DailyCollection> GetDailyCollections(DateOnly from, DateOnly to) => Query(DailyCollectionsSql, ReadDaily, ("from", from), ("to", to));

    // [Armanio] Rapor ekranları: sorgular tek pakette gider; uzak veritabanında her ek gidiş ~0,35 sn tutar.
    public OccupancyData GetOccupancyData(DateOnly from, DateOnly to)
    {
        using var command = CreateCommand($"{SessionsBetweenSql};\n{BookingsBetweenSql};\n{RoomsSql};\n{LessonTypesSql}",
            [("from", from), ("to", to)]);
        using var reader = command.ExecuteReader();
        var sessions = ReadAll(reader, ReadSession);
        var bookings = ReadAll(reader, ReadBooking);
        var rooms = ReadAll(reader, ReadRoom);
        return new OccupancyData(sessions, bookings, rooms, ReadAll(reader, ReadLessonType));
    }
    public PayoutData GetPayoutData(DateOnly from, DateOnly to)
    {
        using var command = CreateCommand($"{SessionsBetweenSql};\n{TrainerFeesSql};\n{TrainersSql}", [("from", from), ("to", to)]);
        using var reader = command.ExecuteReader();
        var sessions = ReadAll(reader, ReadSession);
        var fees = ReadAll(reader, ReadFee);
        return new PayoutData(sessions, fees, ReadAll(reader, ReadTrainer));
    }
    public CollectionData GetCollectionData(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods)
    {
        using var command = CreateCommand($"{CollectionTotalsSql};\n{DailyCollectionsSql}",
            [("from", from), ("to", to), ("periods", pendingPeriods.ToArray())]);
        using var reader = command.ExecuteReader();
        var totals = ReadAll(reader, ReadTotals).Single();
        return new CollectionData(totals, ReadAll(reader, ReadDaily));
    }

    // Sıradaki sonuç kümesini okuyup okuyucuyu bir sonrakine geçirir.
    private static List<T> ReadAll<T>(NpgsqlDataReader reader, Func<NpgsqlDataReader, T> map)
    {
        var results = new List<T>();
        while (reader.Read()) results.Add(map(reader));
        reader.NextResult();
        return results;
    }

    private List<T> Query<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        using var reader = command.ExecuteReader();
        var results = new List<T>();
        while (reader.Read()) results.Add(map(reader));
        return results;
    }
    private int Scalar(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        return (int)command.ExecuteScalar()!;
    }
    private void Update(string sql, params (string Name, object? Value)[] parameters)
    {
        using var command = CreateCommand(sql, parameters);
        if (command.ExecuteNonQuery() == 0) throw new KeyNotFoundException("Kayıt bulunamadı.");
    }
    // Birden çok DELETE'i tek transaction'da çalıştırır; ana kayıt yoksa hepsi geri alınır.
    private void InTransaction((string Sql, bool MustAffect)[] steps, int id)
    {
        using var connection = dataSource.OpenConnection();
        using var transaction = connection.BeginTransaction();
        foreach (var (sql, mustAffect) in steps)
        {
            using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("id", id);
            if (command.ExecuteNonQuery() == 0 && mustAffect) throw new KeyNotFoundException("Kayıt bulunamadı.");
        }
        transaction.Commit();
    }
    private void InTransaction((string Sql, bool MustAffect) a, (string Sql, bool MustAffect) b, int id) => InTransaction([a, b], id);
    private NpgsqlCommand CreateCommand(string sql, (string Name, object? Value)[] parameters)
    {
        var command = dataSource.CreateCommand(sql);
        foreach (var parameter in parameters) command.Parameters.AddWithValue(parameter.Name, parameter.Value ?? DBNull.Value);
        return command;
    }
    private static TrainerFee ReadFee(NpgsqlDataReader row) => new(row.GetInt32(0), row.GetFieldValue<DateOnly>(1), row.GetDecimal(2));
    private static CollectionTotals ReadTotals(NpgsqlDataReader row) => new(row.GetDecimal(0), row.GetInt32(1), row.GetDecimal(2), row.GetInt32(3), row.GetDecimal(4));
    private static DailyCollection ReadDaily(NpgsqlDataReader row) => new(row.GetFieldValue<DateOnly>(0), row.GetDecimal(1));
    private static Room ReadRoom(NpgsqlDataReader row) => new(row.GetInt32(0), row.GetString(1), row.IsDBNull(2) ? null : row.GetInt32(2));
    private static LessonType ReadLessonType(NpgsqlDataReader row) => new(row.GetInt32(0), row.GetString(1));
    private static Trainer ReadTrainer(NpgsqlDataReader row) => new(row.GetInt32(0), row.GetString(1), row.GetDecimal(2));
    private static Member ReadMember(NpgsqlDataReader row) => new(row.GetInt32(0), row.GetString(1), row.GetDecimal(2),
        row.IsDBNull(3) ? null : row.GetString(3), row.IsDBNull(4) ? null : row.GetString(4));
    private static SessionBooking ReadBooking(NpgsqlDataReader row) => new(row.GetInt32(0), row.GetInt32(1), row.IsDBNull(2) ? null : row.GetBoolean(2));
    private static Session ReadSession(NpgsqlDataReader row) => new(row.GetInt32(0), row.GetFieldValue<DateOnly>(1),
        row.GetFieldValue<TimeOnly>(2), row.GetInt32(3), row.GetInt32(4), row.GetInt32(5));
}
