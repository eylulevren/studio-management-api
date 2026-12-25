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

    public async Task CheckConnectionAsync()
    {
        await using var command = dataSource.CreateCommand("""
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
        await command.ExecuteNonQueryAsync();
        HasWaitlist = await ScalarAsync("SELECT (to_regclass('studio.session_waitlist') IS NOT NULL)::int") == 1;
    }

    // Salon
    public async Task<IReadOnlyList<Room>> GetRoomsAsync() => await QueryAsync(RoomsSql, ReadRoom);
    public Task<Room> AddRoomAsync(string name, int? capacity) => SingleAsync("INSERT INTO studio.rooms (name, capacity) VALUES (@name, @capacity) RETURNING id, name, capacity",
        ReadRoom, ("name", name), ("capacity", capacity));
    public Task UpdateRoomAsync(Room room) => UpdateAsync("UPDATE studio.rooms SET name = @name, capacity = @capacity WHERE id = @id",
        ("name", room.Name), ("capacity", room.Capacity), ("id", room.Id));
    public Task DeleteRoomAsync(int id) => UpdateAsync("DELETE FROM studio.rooms WHERE id = @id", ("id", id));

    // Eğitmen
    public async Task<IReadOnlyList<Trainer>> GetTrainersAsync() => await QueryAsync(TrainersSql, ReadTrainer);
    public Task<Trainer?> GetTrainerAsync(int id) => FirstOrDefaultAsync("SELECT id, name, hourly_fee FROM studio.trainers WHERE id = @id",
        ReadTrainer, ("id", id));
    // Ücret geçmişi (database/05_history.sql): eğitmen ve geçmiş satırı aynı transaction'da yazılır.
    public async Task<IReadOnlyList<TrainerFee>> GetTrainerFeesAsync() => await QueryAsync(
        TrainerFeesSql,
        ReadFee);
    public async Task<Trainer> AddTrainerAsync(string name, decimal hourlyFee, DateOnly feeFrom)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var insert = new NpgsqlCommand("INSERT INTO studio.trainers (name, hourly_fee) VALUES (@name, @fee) RETURNING id", connection, transaction);
        insert.Parameters.AddWithValue("name", name);
        insert.Parameters.AddWithValue("fee", hourlyFee);
        var trainer = new Trainer((int)(await insert.ExecuteScalarAsync())!, name, hourlyFee);
        await SaveTrainerFeeAsync(connection, transaction, trainer, feeFrom);
        await transaction.CommitAsync();
        return trainer;
    }
    public async Task UpdateTrainerAsync(Trainer trainer, DateOnly feeFrom)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var update = new NpgsqlCommand("UPDATE studio.trainers SET name = @name, hourly_fee = @fee WHERE id = @id", connection, transaction);
        update.Parameters.AddWithValue("name", trainer.Name);
        update.Parameters.AddWithValue("fee", trainer.HourlyFee);
        update.Parameters.AddWithValue("id", trainer.Id);
        if (await update.ExecuteNonQueryAsync() == 0) throw new KeyNotFoundException("Kayıt bulunamadı.");
        await SaveTrainerFeeAsync(connection, transaction, trainer, feeFrom);
        await transaction.CommitAsync();
    }
    // Aynı gün ikinci değişiklik yeni satır açmaz, o günün ücretini düzeltir.
    private static async Task SaveTrainerFeeAsync(NpgsqlConnection connection, NpgsqlTransaction transaction, Trainer trainer, DateOnly feeFrom)
    {
        await using var command = new NpgsqlCommand("""
            INSERT INTO studio.trainer_fees (trainer_id, effective_from, hourly_fee) VALUES (@id, @from, @fee)
            ON CONFLICT (trainer_id, effective_from) DO UPDATE SET hourly_fee = EXCLUDED.hourly_fee
            """, connection, transaction);
        command.Parameters.AddWithValue("id", trainer.Id);
        command.Parameters.AddWithValue("from", feeFrom);
        command.Parameters.AddWithValue("fee", trainer.HourlyFee);
        await command.ExecuteNonQueryAsync();
    }
    public Task DeleteTrainerAsync(int id) => InTransactionAsync([("DELETE FROM studio.trainer_fees WHERE trainer_id = @id", false),
        ("DELETE FROM studio.trainers WHERE id = @id", true)], id);

    // Ders türü
    public async Task<IReadOnlyList<LessonType>> GetLessonTypesAsync() => await QueryAsync(LessonTypesSql, ReadLessonType);
    public Task<LessonType> AddLessonTypeAsync(string name) => SingleAsync("INSERT INTO studio.lesson_types (name) VALUES (@name) RETURNING id, name",
        ReadLessonType, ("name", name));
    public Task UpdateLessonTypeAsync(LessonType lessonType) => UpdateAsync("UPDATE studio.lesson_types SET name = @name WHERE id = @id",
        ("name", lessonType.Name), ("id", lessonType.Id));
    public Task DeleteLessonTypeAsync(int id) => UpdateAsync("DELETE FROM studio.lesson_types WHERE id = @id", ("id", id));
    public Task<int> CountEnrollmentsForLessonTypeAsync(int lessonTypeId) => ScalarAsync(
        "SELECT count(*)::int FROM studio.enrollments WHERE lesson_type_id = @id", ("id", lessonTypeId));

    public async Task<Catalog> GetCatalogAsync()
    {
        await using var command = dataSource.CreateCommand("""
            SELECT id, name, capacity FROM studio.rooms ORDER BY id;
            SELECT id, name, hourly_fee FROM studio.trainers ORDER BY id;
            SELECT id, name FROM studio.lesson_types ORDER BY id
            """);
        await using var reader = await command.ExecuteReaderAsync();
        var rooms = new List<Room>();
        while (await reader.ReadAsync()) rooms.Add(ReadRoom(reader));
        await reader.NextResultAsync();
        var trainers = new List<Trainer>();
        while (await reader.ReadAsync()) trainers.Add(ReadTrainer(reader));
        await reader.NextResultAsync();
        var lessons = new List<LessonType>();
        while (await reader.ReadAsync()) lessons.Add(ReadLessonType(reader));
        return new Catalog(rooms, trainers, lessons);
    }

    public Task<SummaryCounts> GetSummaryCountsAsync() => SingleAsync("""
        SELECT (SELECT count(*)::int FROM studio.rooms), (SELECT count(*)::int FROM studio.members),
               (SELECT count(*)::int FROM studio.trainers)
        """, row => new SummaryCounts(row.GetInt32(0), row.GetInt32(1), row.GetInt32(2)));

    // Ders programı
    public async Task<IReadOnlyList<SessionDetail>> GetSessionDetailsAsync(DateOnly? from = null, DateOnly? to = null, int? roomId = null, int? id = null)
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
        return await QueryAsync(sql + " ORDER BY s.session_date, s.start_time, s.id",
            row => new SessionDetail(ReadSession(row), row.GetString(6), row.GetString(7), row.GetString(8)), parameters.ToArray());
    }

    // Oturumlar ve katılımları tek pakette (tek gidiş) ve tek transaction'da yazılır.
    public async Task AddSessionsWithBookingsAsync(IReadOnlyList<NewSession> items)
    {
        if (items.Count == 0) return;
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        await using var batch = new NpgsqlBatch(connection, transaction);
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
        await batch.ExecuteNonQueryAsync();
        await transaction.CommitAsync();
    }

    public async Task<IReadOnlyList<Session>> GetSessionsAsync(DateOnly? date = null, int? roomId = null)
    {
        var sql = "SELECT id, session_date, start_time, lesson_type_id, room_id, trainer_id FROM studio.sessions WHERE true";
        var parameters = new List<(string, object?)>();
        if (date.HasValue) { sql += " AND session_date = @date"; parameters.Add(("date", date.Value)); }
        if (roomId.HasValue) { sql += " AND room_id = @room"; parameters.Add(("room", roomId.Value)); }
        return await QueryAsync(sql + " ORDER BY session_date, start_time, id", ReadSession, parameters.ToArray());
    }
    public async Task<IReadOnlyList<Session>> GetSessionsBetweenAsync(DateOnly from, DateOnly to) => await QueryAsync(SessionsBetweenSql, ReadSession, ("from", from), ("to", to));
    public async Task<IReadOnlyList<Session>> GetSessionsForMemberAsync(int memberId) => await QueryAsync("""
        SELECT s.id, s.session_date, s.start_time, s.lesson_type_id, s.room_id, s.trainer_id
        FROM studio.sessions s JOIN studio.session_bookings b ON b.session_id = s.id
        WHERE b.member_id = @id ORDER BY s.session_date, s.start_time, s.id
        """, ReadSession, ("id", memberId));
    public Task<Session?> GetSessionAsync(int id) => FirstOrDefaultAsync("""
        SELECT id, session_date, start_time, lesson_type_id, room_id, trainer_id
        FROM studio.sessions WHERE id = @id
        """, ReadSession, ("id", id));
    public Task<Session> AddSessionAsync(Session session) => SingleAsync("""
        INSERT INTO studio.sessions (session_date, start_time, lesson_type_id, room_id, trainer_id)
        VALUES (@date, @time, @lesson, @room, @trainer)
        RETURNING id, session_date, start_time, lesson_type_id, room_id, trainer_id
        """, ReadSession, ("date", session.Date), ("time", session.Time), ("lesson", session.LessonTypeId),
        ("room", session.RoomId), ("trainer", session.TrainerId));
    public Task UpdateSessionAsync(Session session) => UpdateAsync("""
        UPDATE studio.sessions SET session_date = @date, start_time = @time,
        lesson_type_id = @lesson, room_id = @room, trainer_id = @trainer WHERE id = @id
        """, ("date", session.Date), ("time", session.Time), ("lesson", session.LessonTypeId),
        ("room", session.RoomId), ("trainer", session.TrainerId), ("id", session.Id));
    // Oturum ve o oturumun katılım kayıtları tek transaction'da silinir; üyeler etkilenmez.
    public Task DeleteSessionAsync(int id) => InTransactionAsync([("DELETE FROM studio.session_bookings WHERE session_id = @id", false),
        ("DELETE FROM studio.sessions WHERE id = @id", true)], id);
    public Task<int> CountSessionsAsync(int? roomId = null, int? trainerId = null, int? lessonTypeId = null) => ScalarAsync("""
        SELECT count(*)::int FROM studio.sessions
        WHERE (@room::int IS NULL OR room_id = @room) AND (@trainer::int IS NULL OR trainer_id = @trainer)
          AND (@lesson::int IS NULL OR lesson_type_id = @lesson)
        """, ("room", roomId), ("trainer", trainerId), ("lesson", lessonTypeId));

    // Üye ve aylık aidat tutarı
    public async Task<IReadOnlyList<Member>> GetMembersAsync() => await QueryAsync("SELECT id, name, monthly_fee, phone, email FROM studio.members ORDER BY id", ReadMember);
    public Task<Member?> GetMemberAsync(int id) => FirstOrDefaultAsync("SELECT id, name, monthly_fee, phone, email FROM studio.members WHERE id = @id",
        ReadMember, ("id", id));
    public Task<Member> AddMemberAsync(string name, decimal monthlyFee, string? phone, string? email) => SingleAsync("""
        INSERT INTO studio.members (name, monthly_fee, phone, email) VALUES (@name, @fee, @phone, @email)
        RETURNING id, name, monthly_fee, phone, email
        """, ReadMember, ("name", name), ("fee", monthlyFee), ("phone", phone), ("email", email));
    public Task UpdateMemberAsync(Member member) => UpdateAsync("UPDATE studio.members SET name = @name, monthly_fee = @fee, phone = @phone, email = @email WHERE id = @id",
        ("name", member.Name), ("fee", member.MonthlyFee), ("phone", member.Phone), ("email", member.Email), ("id", member.Id));
    public Task UpdateMonthlyFeeAsync(int id, decimal amount) => UpdateAsync("UPDATE studio.members SET monthly_fee = @amount WHERE id = @id",
        ("amount", amount), ("id", id));
    // WHERE id = @id: aynı adı taşıyan diğer üyeye dokunulmaz. Bağlı kayıtlar önce silinir.
    // Ödenmiş aidatlar üye bilgisi olmadan arşive kopyalanır; geçmiş tahsilat raporu azalmaz.
    public Task DeleteMemberAsync(int id) => InTransactionAsync([
        ("INSERT INTO studio.archived_payments (period, amount, paid_at) SELECT period, amount, paid_at FROM studio.membership_dues WHERE member_id = @id AND is_paid", false),
        ("DELETE FROM studio.session_bookings WHERE member_id = @id", false),
        ("DELETE FROM studio.enrollments WHERE member_id = @id", false),
        ("DELETE FROM studio.membership_dues WHERE member_id = @id", false),
        ("DELETE FROM studio.members WHERE id = @id", true)], id);

    // Üye ders türü kayıtları
    public async Task<IReadOnlyList<Enrollment>> GetEnrollmentsAsync(int memberId) => await QueryAsync("""
        SELECT member_id, lesson_type_id FROM studio.enrollments WHERE member_id = @id ORDER BY lesson_type_id
        """, row => new Enrollment(row.GetInt32(0), row.GetInt32(1)), ("id", memberId));

    public async Task<IReadOnlyList<int>> GetEnrolledMemberIdsAsync(int lessonTypeId) => await QueryAsync(
        "SELECT member_id FROM studio.enrollments WHERE lesson_type_id = @id", row => row.GetInt32(0), ("id", lessonTypeId));

    public async Task ReplaceEnrollmentsAsync(int memberId, IReadOnlyList<int> lessonTypeIds)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        // Aynı üyenin iki eşzamanlı değişikliği birbirinin derslerini karıştırmaz.
        await using var memberLock = new NpgsqlCommand("SELECT id FROM studio.members WHERE id = @id FOR UPDATE", connection, transaction);
        memberLock.Parameters.AddWithValue("id", memberId);
        if (await memberLock.ExecuteScalarAsync() is null) throw new KeyNotFoundException("Üye bulunamadı.");
        await using var delete = new NpgsqlCommand("DELETE FROM studio.enrollments WHERE member_id = @id", connection, transaction);
        delete.Parameters.AddWithValue("id", memberId);
        await delete.ExecuteNonQueryAsync();
        foreach (var lessonId in lessonTypeIds)
        {
            await using var insert = new NpgsqlCommand("INSERT INTO studio.enrollments (member_id, lesson_type_id) VALUES (@member, @lesson)", connection, transaction);
            insert.Parameters.AddWithValue("member", memberId);
            insert.Parameters.AddWithValue("lesson", lessonId);
            await insert.ExecuteNonQueryAsync();
        }
        await transaction.CommitAsync();
    }

    // Üye–oturum katılım kayıtları
    public async Task<IReadOnlyList<SessionBooking>> GetBookingsForMemberAsync(int memberId) => await QueryAsync(
        "SELECT session_id, member_id, attended FROM studio.session_bookings WHERE member_id = @id",
        ReadBooking, ("id", memberId));
    public async Task<IReadOnlyList<SessionBooking>> GetBookingsForSessionAsync(int sessionId) => await QueryAsync(
        "SELECT session_id, member_id, attended FROM studio.session_bookings WHERE session_id = @id ORDER BY member_id",
        ReadBooking, ("id", sessionId));
    public Task AddBookingAsync(SessionBooking booking) => UpdateAsync(
        "INSERT INTO studio.session_bookings (session_id, member_id) VALUES (@session, @member)",
        ("session", booking.SessionId), ("member", booking.MemberId));
    // Yalnızca bu üye–oturum satırı silinir; üye ve oturum kayıtları korunur.
    public Task DeleteBookingAsync(int sessionId, int memberId) => UpdateAsync(
        "DELETE FROM studio.session_bookings WHERE session_id = @session AND member_id = @member",
        ("session", sessionId), ("member", memberId));

    public Task SetAttendanceAsync(int sessionId, int memberId, bool? attended) => UpdateAsync(
        "UPDATE studio.session_bookings SET attended = @attended WHERE session_id = @session AND member_id = @member",
        ("attended", attended), ("session", sessionId), ("member", memberId));
    // Tarih aralığındaki oturumların katılım kayıtları tek sorguda okunur.
    public async Task<IReadOnlyList<SessionBooking>> GetBookingsBetweenAsync(DateOnly from, DateOnly to) => await QueryAsync(BookingsBetweenSql, ReadBooking, ("from", from), ("to", to));

    // Aylık ödeme kayıtları
    public Task<MembershipDue?> GetDueAsync(int memberId, string period) => FirstOrDefaultAsync("""
        SELECT member_id, period, amount, is_paid, paid_at FROM studio.membership_dues
        WHERE member_id = @id AND period = @period
        """, row => new MembershipDue(row.GetInt32(0), row.GetString(1), row.GetDecimal(2), row.GetBoolean(3),
            row.IsDBNull(4) ? null : row.GetFieldValue<DateOnly>(4)),
        ("id", memberId), ("period", period));
    public Task SaveDueAsync(MembershipDue due) => UpdateAsync("""
        INSERT INTO studio.membership_dues (member_id, period, amount, is_paid, paid_at)
        VALUES (@id, @period, @amount, @paid, @paidAt)
        ON CONFLICT (member_id, period) DO UPDATE
        SET amount = EXCLUDED.amount, is_paid = EXCLUDED.is_paid, paid_at = EXCLUDED.paid_at
        """, ("id", due.MemberId), ("period", due.Period), ("amount", due.Amount), ("paid", due.IsPaid), ("paidAt", due.PaidAt));
    // Eksik aidatlar tek sorguda eklenir; var olan kayıtlar değişmez.
    public async Task<int> AddMissingDuesAsync(string period)
    {
        await using var command = CreateCommand("""
            INSERT INTO studio.membership_dues (member_id, period, amount, is_paid)
            SELECT id, @period, monthly_fee, false FROM studio.members WHERE monthly_fee > 0
            ON CONFLICT (member_id, period) DO NOTHING
            """, [("period", period)]);
        return await command.ExecuteNonQueryAsync();
    }
    public Task DeleteDueAsync(int memberId, string period) => UpdateAsync(
        "DELETE FROM studio.membership_dues WHERE member_id = @id AND period = @period",
        ("id", memberId), ("period", period));
    public async Task<IReadOnlyList<DueRecord>> GetDuesAsync(string? period, int? memberId, bool? isPaid) => await QueryAsync("""
        SELECT d.member_id, m.name, d.period, d.amount, d.is_paid, d.paid_at
        FROM studio.membership_dues d JOIN studio.members m ON m.id = d.member_id
        WHERE (@period::text IS NULL OR d.period = @period) AND (@member::int IS NULL OR d.member_id = @member)
          AND (@paid::boolean IS NULL OR d.is_paid = @paid)
        ORDER BY d.period DESC, m.name, d.member_id
        """, row => new DueRecord(row.GetInt32(0), row.GetString(1), row.GetString(2), row.GetDecimal(3), row.GetBoolean(4),
            row.IsDBNull(5) ? null : row.GetFieldValue<DateOnly>(5)),
        ("period", period), ("member", memberId), ("paid", isPaid));

    // Rapor: SUM ve COUNT veritabanında çalışır; API'ye yalnızca dört sayı gelir.
    public Task<CollectionTotals> GetCollectionTotalsAsync(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods) => SingleAsync(CollectionTotalsSql, ReadTotals,
        ("from", from), ("to", to), ("periods", pendingPeriods.ToArray()));
    public async Task<IReadOnlyList<DailyCollection>> GetDailyCollectionsAsync(DateOnly from, DateOnly to) => await QueryAsync(DailyCollectionsSql, ReadDaily, ("from", from), ("to", to));

    // [Armanio] Rapor ekranları: sorgular tek pakette gider; uzak veritabanında her ek gidiş ~0,35 sn tutar.
    public async Task<OccupancyData> GetOccupancyDataAsync(DateOnly from, DateOnly to)
    {
        await using var command = CreateCommand($"{SessionsBetweenSql};\n{BookingsBetweenSql};\n{RoomsSql};\n{LessonTypesSql}",
            [("from", from), ("to", to)]);
        await using var reader = await command.ExecuteReaderAsync();
        var sessions = await ReadAllAsync(reader, ReadSession);
        var bookings = await ReadAllAsync(reader, ReadBooking);
        var rooms = await ReadAllAsync(reader, ReadRoom);
        return new OccupancyData(sessions, bookings, rooms, await ReadAllAsync(reader, ReadLessonType));
    }
    public async Task<PayoutData> GetPayoutDataAsync(DateOnly from, DateOnly to)
    {
        await using var command = CreateCommand($"{SessionsBetweenSql};\n{TrainerFeesSql};\n{TrainersSql}", [("from", from), ("to", to)]);
        await using var reader = await command.ExecuteReaderAsync();
        var sessions = await ReadAllAsync(reader, ReadSession);
        var fees = await ReadAllAsync(reader, ReadFee);
        return new PayoutData(sessions, fees, await ReadAllAsync(reader, ReadTrainer));
    }
    public async Task<CollectionData> GetCollectionDataAsync(DateOnly from, DateOnly to, IReadOnlyList<string> pendingPeriods)
    {
        await using var command = CreateCommand($"{CollectionTotalsSql};\n{DailyCollectionsSql}",
            [("from", from), ("to", to), ("periods", pendingPeriods.ToArray())]);
        await using var reader = await command.ExecuteReaderAsync();
        var totals = (await ReadAllAsync(reader, ReadTotals)).Single();
        return new CollectionData(totals, await ReadAllAsync(reader, ReadDaily));
    }

    // [Armanio] Bekleme listesi. 07 SQL'i çalıştırılmadıysa API yine açılır, yalnızca liste kapalı kalır.
    public bool HasWaitlist { get; private set; }
    public async Task<IReadOnlyList<int>> GetWaitlistAsync(int sessionId) => HasWaitlist
        ? await QueryAsync("SELECT member_id FROM studio.session_waitlist WHERE session_id = @id ORDER BY added_at, member_id",
            row => row.GetInt32(0), ("id", sessionId))
        : [];
    public Task AddToWaitlistAsync(int sessionId, int memberId) => ExecuteAsync(
        "INSERT INTO studio.session_waitlist (session_id, member_id) VALUES (@session, @member)",
        ("session", sessionId), ("member", memberId));
    public Task RemoveFromWaitlistAsync(int sessionId, int memberId) => HasWaitlist
        ? ExecuteAsync("DELETE FROM studio.session_waitlist WHERE session_id = @session AND member_id = @member",
            ("session", sessionId), ("member", memberId))
        : Task.CompletedTask;

    // Sıradaki sonuç kümesini okuyup okuyucuyu bir sonrakine geçirir.
    private static async Task<List<T>> ReadAllAsync<T>(NpgsqlDataReader reader, Func<NpgsqlDataReader, T> map)
    {
        var results = new List<T>();
        while (await reader.ReadAsync()) results.Add(map(reader));
        await reader.NextResultAsync();
        return results;
    }

    private async Task<List<T>> QueryAsync<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        await using var reader = await command.ExecuteReaderAsync();
        var results = new List<T>();
        while (await reader.ReadAsync()) results.Add(map(reader));
        return results;
    }
    private async Task<T?> FirstOrDefaultAsync<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object? Value)[] parameters)
        where T : class => (await QueryAsync(sql, map, parameters)).SingleOrDefault();
    private async Task<T> SingleAsync<T>(string sql, Func<NpgsqlDataReader, T> map, params (string Name, object? Value)[] parameters)
        => (await QueryAsync(sql, map, parameters)).Single();
    private async Task<int> ScalarAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        return (int)(await command.ExecuteScalarAsync())!;
    }
    private async Task ExecuteAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        await command.ExecuteNonQueryAsync();
    }
    private async Task UpdateAsync(string sql, params (string Name, object? Value)[] parameters)
    {
        await using var command = CreateCommand(sql, parameters);
        if (await command.ExecuteNonQueryAsync() == 0) throw new KeyNotFoundException("Kayıt bulunamadı.");
    }
    // Birden çok DELETE'i tek transaction'da çalıştırır; ana kayıt yoksa hepsi geri alınır.
    private async Task InTransactionAsync((string Sql, bool MustAffect)[] steps, int id)
    {
        await using var connection = await dataSource.OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync();
        foreach (var (sql, mustAffect) in steps)
        {
            await using var command = new NpgsqlCommand(sql, connection, transaction);
            command.Parameters.AddWithValue("id", id);
            if (await command.ExecuteNonQueryAsync() == 0 && mustAffect) throw new KeyNotFoundException("Kayıt bulunamadı.");
        }
        await transaction.CommitAsync();
    }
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
