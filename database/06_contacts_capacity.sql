-- [Armanio] Üyeye telefon / e-posta, salona kontenjan ekler.
-- 05_history.sql'den sonra bir kez çalıştırın (postgres rolüyle). Tekrar çalıştırılabilir; mevcut veriyi değiştirmez.
BEGIN;
ALTER TABLE studio.members ADD COLUMN IF NOT EXISTS phone text CHECK (char_length(phone) <= 25);
ALTER TABLE studio.members ADD COLUMN IF NOT EXISTS email text CHECK (char_length(email) <= 254);
-- Boş (NULL) kontenjan sınırsız demektir.
ALTER TABLE studio.rooms ADD COLUMN IF NOT EXISTS capacity integer CHECK (capacity BETWEEN 1 AND 1000);

GRANT UPDATE (phone, email) ON studio.members TO studio_backend;
GRANT UPDATE (capacity) ON studio.rooms TO studio_backend;
COMMIT;
