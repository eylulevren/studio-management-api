-- [Armanio] 1) Aynı salonda veya aynı eğitmende saatleri kesişen iki dersi veritabanı da reddeder.
--           2) Dolu dersler için bekleme listesi tablosu ekler.
-- 06_contacts_capacity.sql'den sonra bir kez çalıştırın (postgres rolüyle). Tekrar çalıştırılabilir; mevcut veriyi değiştirmez.
-- Programda zaten çakışan ders varsa komut hata verir ve hiçbir şey değişmez; o dersleri Ders Programı'ndan düzeltin.
BEGIN;
-- Tam sayı sütununu aralıkla aynı GiST indeksinde kullanabilmek için gerekir (PostgreSQL ile birlikte gelir).
CREATE EXTENSION IF NOT EXISTS btree_gist;
DO $$ BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'sessions_room_no_overlap') THEN
        ALTER TABLE studio.sessions ADD CONSTRAINT sessions_room_no_overlap EXCLUDE USING gist
            (room_id WITH =, tsrange(session_date + start_time, session_date + start_time + interval '1 hour') WITH &&);
    END IF;
    IF NOT EXISTS (SELECT 1 FROM pg_constraint WHERE conname = 'sessions_trainer_no_overlap') THEN
        ALTER TABLE studio.sessions ADD CONSTRAINT sessions_trainer_no_overlap EXCLUDE USING gist
            (trainer_id WITH =, tsrange(session_date + start_time, session_date + start_time + interval '1 hour') WITH &&);
    END IF;
END $$;

-- Sıra, listeye eklenme zamanına göredir. Oturum veya üye silinince satır kendiliğinden kalkar.
CREATE TABLE IF NOT EXISTS studio.session_waitlist (
    session_id integer NOT NULL REFERENCES studio.sessions(id) ON DELETE CASCADE,
    member_id integer NOT NULL REFERENCES studio.members(id) ON DELETE CASCADE,
    added_at timestamptz NOT NULL DEFAULT clock_timestamp(),
    PRIMARY KEY (session_id, member_id)
);
REVOKE ALL ON studio.session_waitlist FROM PUBLIC;
ALTER TABLE studio.session_waitlist ENABLE ROW LEVEL SECURITY;
ALTER TABLE studio.session_waitlist FORCE ROW LEVEL SECURITY;
GRANT SELECT, INSERT, DELETE ON studio.session_waitlist TO studio_backend;
DO $$
DECLARE api_role text;
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname = 'studio' AND tablename = 'session_waitlist' AND policyname = 'backend_access') THEN
        CREATE POLICY backend_access ON studio.session_waitlist FOR ALL TO studio_backend USING (true) WITH CHECK (true);
    END IF;
    FOREACH api_role IN ARRAY ARRAY['anon','authenticated','service_role'] LOOP
        IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = api_role) THEN
            EXECUTE format('REVOKE ALL ON studio.session_waitlist FROM %I', api_role);
        END IF;
    END LOOP;
END $$;
COMMIT;
