-- [Armanio] Yoklama: üye–oturum kaydına "geldi / gelmedi" bilgisi eklenir.
-- 03_armanio.sql'den sonra bir kez çalıştırın (postgres rolüyle). Tekrar çalıştırılabilir.
-- attended: NULL = yoklama alınmadı, true = geldi, false = gelmedi.
BEGIN;
ALTER TABLE studio.session_bookings ADD COLUMN IF NOT EXISTS attended boolean;
GRANT UPDATE (attended) ON studio.session_bookings TO studio_backend;
-- Doluluk raporu oturumları tarih aralığıyla birleştirir.
CREATE INDEX IF NOT EXISTS sessions_date_idx ON studio.sessions (session_date);
COMMIT;
