-- [Armanio] Geçmiş raporların sonradan değişmemesi için iki tablo ekler.
-- 04_attendance.sql'den sonra bir kez çalıştırın (postgres rolüyle). Tekrar çalıştırılabilir.
--  1) trainer_fees: eğitmen ücretinin hangi günden itibaren geçerli olduğu (hakediş raporu)
--  2) archived_payments: silinen üyelerin ödenmiş aidatları, üye bilgisi olmadan (tahsilat raporu)
BEGIN;
CREATE TABLE IF NOT EXISTS studio.trainer_fees (
    trainer_id integer NOT NULL REFERENCES studio.trainers(id),
    effective_from date NOT NULL,
    hourly_fee numeric NOT NULL CHECK (hourly_fee BETWEEN 0 AND 1000000 AND hourly_fee = round(hourly_fee, 2)),
    PRIMARY KEY (trainer_id, effective_from)
);
-- Eski ücretler bilinmediği için şimdiki ücret geçmiş dersler için de başlangıç kabul edilir.
INSERT INTO studio.trainer_fees (trainer_id, effective_from, hourly_fee)
SELECT t.id, DATE '2000-01-01', t.hourly_fee FROM studio.trainers t
WHERE NOT EXISTS (SELECT 1 FROM studio.trainer_fees f WHERE f.trainer_id = t.id);

CREATE TABLE IF NOT EXISTS studio.archived_payments (
    id integer GENERATED ALWAYS AS IDENTITY PRIMARY KEY,
    period text NOT NULL,
    amount numeric NOT NULL,
    paid_at date NOT NULL
);
CREATE INDEX IF NOT EXISTS archived_payments_paid_at_idx ON studio.archived_payments (paid_at);

GRANT SELECT, INSERT, UPDATE, DELETE ON studio.trainer_fees TO studio_backend;
GRANT SELECT, INSERT ON studio.archived_payments TO studio_backend;

DO $$
DECLARE table_name text; api_role text;
BEGIN
    FOREACH table_name IN ARRAY ARRAY['trainer_fees','archived_payments'] LOOP
        EXECUTE format('REVOKE ALL ON studio.%I FROM PUBLIC', table_name);
        EXECUTE format('ALTER TABLE studio.%I ENABLE ROW LEVEL SECURITY', table_name);
        EXECUTE format('ALTER TABLE studio.%I FORCE ROW LEVEL SECURITY', table_name);
        IF NOT EXISTS (SELECT 1 FROM pg_policies WHERE schemaname = 'studio' AND tablename = table_name AND policyname = 'backend_access') THEN
            EXECUTE format('CREATE POLICY backend_access ON studio.%I FOR ALL TO studio_backend USING (true) WITH CHECK (true)', table_name);
        END IF;
        -- Supabase Data API rolleri yeni tablolara erişemez.
        FOREACH api_role IN ARRAY ARRAY['anon','authenticated','service_role'] LOOP
            IF EXISTS (SELECT 1 FROM pg_roles WHERE rolname = api_role) THEN
                EXECUTE format('REVOKE ALL ON studio.%I FROM %I', table_name, api_role);
            END IF;
        END LOOP;
    END LOOP;
END $$;
COMMIT;
