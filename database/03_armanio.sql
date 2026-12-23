-- [Armanio] Başlangıç şemasını Armanio Dans Akademisi özelliklerine yükseltir.
-- Mevcut (01_schema.sql + 02_seed.sql kurulmuş) Supabase projesinde SQL Editor'da, postgres rolüyle BİR KEZ çalıştırın.
-- Tekrar çalıştırmak güvenlidir: var olan sütun, tablo, politika ve kayıtlar yeniden oluşturulmaz.
--  1) membership_dues.paid_at: ödeme günü (haftalık/aylık tahsilat raporu için)
--  2) session_bookings: üye–oturum katılım kaydı (Ders Kayıtları)
--  3) studio_backend rolüne ekleme / düzenleme / silme yetkileri
--  4) Başlangıçtaki "Salon 1", "Ece", "Reformer"… örnekleri dans kursu verisiyle değiştirir
BEGIN;

-- 1) Ödeme günü. Ödenmemiş aidatta boş olmalıdır.
ALTER TABLE studio.membership_dues ADD COLUMN IF NOT EXISTS paid_at date;
UPDATE studio.membership_dues SET paid_at = to_date(period || '-01', 'YYYY-MM-DD')
    WHERE is_paid AND paid_at IS NULL;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'membership_dues_paid_at_check') THEN
        ALTER TABLE studio.membership_dues ADD CONSTRAINT membership_dues_paid_at_check
            CHECK ((is_paid AND paid_at IS NOT NULL) OR (NOT is_paid AND paid_at IS NULL));
    END IF;
END $$;
-- Rapor sorgusu ödeme gününe göre aralık arar; indeks tüm tabloyu taramayı önler.
CREATE INDEX IF NOT EXISTS membership_dues_paid_at_idx ON studio.membership_dues (paid_at) WHERE is_paid;
CREATE INDEX IF NOT EXISTS membership_dues_period_idx ON studio.membership_dues (period) WHERE NOT is_paid;

-- 2) Üye–oturum katılım kaydı. Üye veya oturum silinmeden önce API bu satırları kaldırır.
CREATE TABLE IF NOT EXISTS studio.session_bookings (
    session_id integer NOT NULL REFERENCES studio.sessions(id),
    member_id integer NOT NULL REFERENCES studio.members(id),
    PRIMARY KEY (session_id, member_id)
);
CREATE INDEX IF NOT EXISTS session_bookings_member_idx ON studio.session_bookings (member_id);
REVOKE ALL ON studio.session_bookings FROM PUBLIC;
ALTER TABLE studio.session_bookings ENABLE ROW LEVEL SECURITY;
ALTER TABLE studio.session_bookings FORCE ROW LEVEL SECURITY;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname = 'studio' AND tablename = 'session_bookings' AND policyname = 'backend_access') THEN
        CREATE POLICY backend_access ON studio.session_bookings FOR ALL TO studio_backend USING (true) WITH CHECK (true);
    END IF;
END $$;

-- 3) Backend rolünün yetkileri: yalnızca repository'nin yaptığı işlemler.
GRANT INSERT, DELETE ON studio.rooms, studio.trainers, studio.lesson_types TO studio_backend;
GRANT UPDATE (name) ON studio.rooms, studio.lesson_types TO studio_backend;
GRANT UPDATE (name, hourly_fee) ON studio.trainers TO studio_backend;
GRANT DELETE ON studio.sessions, studio.members, studio.membership_dues TO studio_backend;
GRANT SELECT, INSERT, DELETE ON studio.session_bookings TO studio_backend;
GRANT USAGE, SELECT ON SEQUENCE studio.rooms_id_seq, studio.trainers_id_seq, studio.lesson_types_id_seq TO studio_backend;
DO $$
DECLARE api_role text;
BEGIN
    -- Supabase Data API rolleri yeni tabloya da erişemez; React veriyi yalnızca .NET API üzerinden alır.
    FOREACH api_role IN ARRAY ARRAY['anon','authenticated','service_role'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = api_role) THEN
            EXECUTE format('REVOKE ALL ON studio.session_bookings FROM %I', api_role);
        END IF;
    END LOOP;
END $$;

-- 4) Örnek veriyi dans kursuna çevirir. Yalnızca başlangıçtaki adlar değiştirilir; sizin eklediğiniz kayıtlara dokunulmaz.
UPDATE studio.rooms r SET name = v.new_name FROM (VALUES
    (1, 'Salon 1', 'Sala Aurora'), (2, 'Salon 2', 'Sala Lirica'), (3, 'Salon 3', 'Sala Ritmo')
) AS v(id, old_name, new_name) WHERE r.id = v.id AND r.name = v.old_name;
INSERT INTO studio.rooms (id, name) VALUES (4, 'Sala Notturna') ON CONFLICT DO NOTHING;

UPDATE studio.trainers t SET name = v.new_name, hourly_fee = v.fee FROM (VALUES
    (1, 'Ece', 'Selin Aras', 750), (2, 'Deniz', 'Kerem Demir', 700), (3, 'Ada', 'Defne Uslu', 800), (4, 'Can', 'Bora Kaya', 650)
) AS v(id, old_name, new_name, fee) WHERE t.id = v.id AND t.name = v.old_name;
INSERT INTO studio.trainers (id, name, hourly_fee) VALUES (5, 'Ayla Tunç', 720) ON CONFLICT DO NOTHING;

UPDATE studio.lesson_types l SET name = v.new_name FROM (VALUES
    (1, 'Reformer', 'Klasik Bale'), (2, 'Mat Pilates', 'Modern Dans'), (3, 'Yoga', 'Salsa')
) AS v(id, old_name, new_name) WHERE l.id = v.id AND l.name = v.old_name;
INSERT INTO studio.lesson_types (id, name) VALUES
    (4, 'Arjantin Tangosu'), (5, 'Hip Hop'), (6, 'Latin Dansları') ON CONFLICT DO NOTHING;

-- "Deniz Kara" bilerek iki kez: aynı adlı iki üyeden yalnızca seçilenin silindiği gösterilir.
UPDATE studio.members m SET name = v.new_name FROM (VALUES
    (1, 'Zeynep Aydın'), (2, 'Mert Yılmaz'), (3, 'Elif Şahin'), (4, 'Can Öztürk'), (5, 'Ece Koç'), (6, 'Arda Çelik'),
    (7, 'Deniz Kara'), (8, 'Deniz Kara'), (9, 'İpek Arslan'), (10, 'Kaan Polat'), (11, 'Nehir Doğan'), (12, 'Ozan Er')
) AS v(id, new_name) WHERE m.id = v.id AND m.name = 'Örnek Üye ' || lpad(v.id::text, 2, '0');

-- Bu haftaya örnek dans oturumları (101-109). Tekrar çalıştırınca yeniden eklenmez.
INSERT INTO studio.sessions (id, session_date, start_time, lesson_type_id, room_id, trainer_id)
SELECT v.id, (CURRENT_TIMESTAMP AT TIME ZONE 'Europe/Istanbul')::date + v.day_offset, v.start_time::time, v.lesson, v.room, v.trainer
FROM (VALUES
    (101, 0, '09:00', 1, 1, 1), (102, 0, '11:00', 2, 2, 2), (103, 0, '14:30', 3, 3, 4), (104, 0, '19:30', 5, 3, 3),
    (105, -1, '18:00', 6, 1, 4), (106, 1, '10:00', 1, 1, 1), (107, 1, '18:30', 3, 3, 4), (108, 2, '19:00', 2, 2, 2),
    (109, 3, '20:00', 4, 4, 5)
) AS v(id, day_offset, start_time, lesson, room, trainer)
WHERE EXISTS (SELECT 1 FROM studio.lesson_types WHERE id = v.lesson)
  AND EXISTS (SELECT 1 FROM studio.rooms WHERE id = v.room)
  AND EXISTS (SELECT 1 FROM studio.trainers WHERE id = v.trainer)
ON CONFLICT DO NOTHING;

-- 104 numaralı Hip Hop dersine katılan 5 numaralı üye bu ders türüne de kayıtlı olmalıdır.
INSERT INTO studio.enrollments (member_id, lesson_type_id)
SELECT m.id, l.id FROM studio.members m, studio.lesson_types l WHERE m.id = 5 AND l.id = 5
ON CONFLICT DO NOTHING;

INSERT INTO studio.session_bookings (session_id, member_id)
SELECT v.session_id, v.member_id FROM (VALUES (101, 1), (101, 7), (102, 2), (102, 8), (103, 3), (103, 9), (104, 5), (106, 1)) AS v(session_id, member_id)
WHERE EXISTS (SELECT 1 FROM studio.sessions WHERE id = v.session_id) AND EXISTS (SELECT 1 FROM studio.members WHERE id = v.member_id)
ON CONFLICT DO NOTHING;

SELECT setval('studio.rooms_id_seq', greatest((SELECT max(id) FROM studio.rooms), (SELECT last_value FROM studio.rooms_id_seq)));
SELECT setval('studio.trainers_id_seq', greatest((SELECT max(id) FROM studio.trainers), (SELECT last_value FROM studio.trainers_id_seq)));
SELECT setval('studio.lesson_types_id_seq', greatest((SELECT max(id) FROM studio.lesson_types), (SELECT last_value FROM studio.lesson_types_id_seq)));
SELECT setval('studio.sessions_id_seq', greatest((SELECT max(id) FROM studio.sessions), (SELECT last_value FROM studio.sessions_id_seq)));
COMMIT;
