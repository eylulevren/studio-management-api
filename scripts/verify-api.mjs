// [Armanio] API'nin kurallarını baştan sona sınar. Çalıştırma: dotnet build && node scripts/verify-api.mjs
// Kendi geçici API'sini bellek modunda (port 5071) açar ve bitince kapatır; Supabase'e bağlanmaz, gerçek veriye dokunmaz.
import { spawn } from 'node:child_process';
import { fileURLToPath } from 'node:url';

const root = fileURLToPath(new URL('..', import.meta.url));
const base = 'http://localhost:5071/api/';
const { PORT, RENDER, DOTNET_RUNNING_IN_CONTAINER, ...inherited } = process.env;
const api = spawn('dotnet', ['bin/Debug/net10.0/StudioManagement.dll'], {
  cwd: root, stdio: ['ignore', 'ignore', 'inherit'],
  env: { ...inherited, ASPNETCORE_ENVIRONMENT: 'Development', ASPNETCORE_URLS: 'http://localhost:5071', Storage__Provider: 'Memory', Demo__Public: 'false' },
});
let checks = 0; const failures = [];

async function send(method, path, body) {
  const response = await fetch(base + path, {
    method, headers: { 'Content-Type': 'application/json' }, body: body === undefined ? undefined : JSON.stringify(body),
  });
  const text = await response.text();
  let data = null; try { data = JSON.parse(text); } catch { /* 204 veya boş gövde */ }
  return { status: response.status, data };
}
async function expect(name, status, method, path, body) {
  const result = await send(method, path, body);
  equal(`${name} (${method} ${path})`, result.status, status);
  return result.data;
}
function equal(name, actual, expected) {
  checks++;
  if (JSON.stringify(actual) !== JSON.stringify(expected)) failures.push(`${name}: beklenen ${JSON.stringify(expected)}, gelen ${JSON.stringify(actual)}`);
}
// [Armanio] İsteğe bağlı giriş: şifre tanımlı ikinci bir geçici API açılır (port 5072).
async function authentication() {
  const url = 'http://localhost:5072';
  const secured = spawn('dotnet', ['bin/Debug/net10.0/StudioManagement.dll'], {
    cwd: root, stdio: ['ignore', 'ignore', 'inherit'],
    env: { ...inherited, ASPNETCORE_ENVIRONMENT: 'Development', ASPNETCORE_URLS: url, Storage__Provider: 'Memory', Demo__Public: 'false', Auth__Password: 'deneme-sifresi' },
  });
  const status = async (path, options) => (await fetch(url + path, options)).status;
  const login = (password) => fetch(`${url}/api/auth/login`, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: JSON.stringify({ password }) });
  try {
    for (let i = 0; i < 100 && !(await fetch(`${url}/swagger/v1/swagger.json`).catch(() => null)); i++) await new Promise((r) => setTimeout(r, 200));
    equal('anahtarsız istek reddedilir', await status('/api/rooms/getRooms'), 401);
    equal('uydurma anahtar reddedilir', await status('/api/rooms/getRooms', { headers: { Authorization: 'Bearer 99999999999.AB' } }), 401);
    equal('yanlış şifre', (await login('yanlis')).status, 401);
    const { token } = await (await login('deneme-sifresi')).json();
    equal('geçerli anahtar kabul edilir', await status('/api/rooms/getRooms', { headers: { Authorization: `Bearer ${token}` } }), 200);
    const document = await (await fetch(`${url}/swagger/v1/swagger.json`)).json();
    equal('Swagger anahtar alanı', document.components?.securitySchemes?.bearer?.scheme, 'bearer');
    for (let i = 0; i < 5; i++) await login('yanlis');
    equal('art arda yanlış denemede kilit', (await login('deneme-sifresi')).status, 429);
  } finally { secured.kill(); }
}
const today = new Intl.DateTimeFormat('en-CA', { timeZone: 'Europe/Istanbul' }).format(new Date());
const day = (n) => { const d = new Date(`${today}T12:00:00Z`); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
const period = today.slice(0, 7);
const session = (date, time, lessonTypeId = 1, roomId = 1, trainerId = 1) => ({ date, time, lessonTypeId, roomId, trainerId });

// [Armanio] İletişim bilgileri ve salon kontenjanı.
async function contactsAndCapacity() {
  const who = await expect('iletişimli üye', 201, 'POST', 'members/createMember', { name: 'İletişim Üye', phone: ' 0532 000 00 00 ', email: 'a@ornek.com' });
  equal('telefon kırpılır', who.phone, '0532 000 00 00');
  for (const phone of ['123', '532 000 00 00', 'abcdefghij', '0'.repeat(20), '0532 000 00 00 99'])
    await expect('geçersiz telefon', 400, 'PUT', `members/updateMember/${who.id}`, { name: who.name, phone });
  await expect('geçersiz e-posta', 400, 'PUT', `members/updateMember/${who.id}`, { name: who.name, email: 'yanlis' });
  equal('gönderilmeyen alan korunur', (await send('PUT', `members/updateMember/${who.id}`, { name: who.name })).data.email, 'a@ornek.com');
  equal('boş metin siler', (await send('PUT', `members/updateMember/${who.id}`, { name: who.name, email: '' })).data.email, null);

  const small = await expect('kontenjanlı salon', 201, 'POST', 'rooms/createRoom', { name: 'Küçük Salon', capacity: 1 });
  await expect('geçersiz kontenjan', 400, 'PUT', `rooms/updateRoom/${small.id}`, { name: small.name, capacity: -1 });
  const lesson = await expect('küçük salonda ders', 201, 'POST', 'sessions/createSession', session(day(400), '10.00', 1, small.id, 2));
  const big = await expect('büyük salonda ders', 201, 'POST', 'sessions/createSession', session(day(401), '10.00', 1, 1, 2));
  const second = await expect('ikinci üye', 201, 'POST', 'members/createMember', { name: 'İkinci Üye' });
  for (const id of [who.id, second.id]) {
    await expect('ders türü', 200, 'PUT', `members/updateMemberLessons/${id}`, { lessonTypeIds: [1] });
    await expect('büyük derse katılım', 201, 'POST', `members/createMemberSession/${id}`, { sessionId: big.id });
  }
  await expect('ilk kişi', 201, 'POST', `members/createMemberSession/${who.id}`, { sessionId: lesson.id });
  await expect('dolu ders', 409, 'POST', `members/createMemberSession/${second.id}`, { sessionId: lesson.id });
  await expect('küçük salona taşıma', 409, 'PUT', `sessions/updateSession/${big.id}`, session(day(402), '10.00', 1, small.id, 2));
  await expect('kontenjanı kaldırma', 200, 'PUT', `rooms/updateRoom/${small.id}`, { name: small.name, capacity: 0 });
  await expect('sınırsız ders', 201, 'POST', `members/createMemberSession/${second.id}`, { sessionId: lesson.id });
  await expect('kayıtlıdan az kontenjan', 409, 'PUT', `rooms/updateRoom/${small.id}`, { name: small.name, capacity: 1 });
}

// [Armanio] Bekleme listesi: dolu derse sıraya yazılır, yer açılınca sıradaki üye derse alınır.
async function waitingList() {
  const room = await expect('tek kişilik salon', 201, 'POST', 'rooms/createRoom', { name: 'Bekleme Salonu', capacity: 1 });
  const trainer = await expect('yeni eğitmen', 201, 'POST', 'trainers/createTrainer', { name: 'Bekleme Eğitmeni', hourlyFee: 100 });
  const lesson = await expect('bekleme dersi', 201, 'POST', 'sessions/createSession', session(day(500), '10.00', 1, room.id, trainer.id));
  const ids = [];
  for (const name of ['Sıra Bir', 'Sıra İki', 'Sıra Üç', 'Sıra Dört']) {
    const { id } = await expect('sıradaki üye', 201, 'POST', 'members/createMember', { name });
    await expect('ders türü', 200, 'PUT', `members/updateMemberLessons/${id}`, { lessonTypeIds: [1] });
    ids.push(id);
  }
  const [a, b, c, d] = ids;
  const list = async () => (await send('GET', `waitlist/getWaitlist/${lesson.id}`)).data;
  const inLesson = async () => (await send('GET', `insights/getAttendance/${lesson.id}`)).data.members.map((m) => m.memberId);
  equal('liste açık', (await list()).enabled, true);
  await expect('yer varken sıraya yazılmaz', 409, 'POST', `waitlist/createEntry/${lesson.id}`, { memberId: a });
  await expect('derse katılım', 201, 'POST', `members/createMemberSession/${a}`, { sessionId: lesson.id });
  for (const id of [b, c, d]) await expect('sıraya yazılır', 201, 'POST', `waitlist/createEntry/${lesson.id}`, { memberId: id });
  await expect('ikinci kez yazılmaz', 409, 'POST', `waitlist/createEntry/${lesson.id}`, { memberId: b });
  await expect('kayıtlı üye yazılmaz', 409, 'POST', `waitlist/createEntry/${lesson.id}`, { memberId: a });
  await expect('olmayan oturum', 404, 'GET', 'waitlist/getWaitlist/99999');
  equal('sıra korunur', (await list()).members.map((m) => m.memberId), [b, c, d]);
  await expect('dersten çıkarma', 204, 'DELETE', `members/deleteMemberSession/${a}/${lesson.id}`);
  equal('ilk sıradaki derse alınır', await inLesson(), [b]);
  await expect('üye silme', 204, 'DELETE', `members/deleteMember/${b}`);
  equal('silinince sıradaki alınır', await inLesson(), [c]);
  await expect('kontenjan artışı', 200, 'PUT', `rooms/updateRoom/${room.id}`, { name: room.name, capacity: 2 });
  equal('yer açılınca alınır', (await inLesson()).sort((x, y) => x - y), [c, d]);
  equal('liste boşalır', (await list()).members.length, 0);
  await expect('listede olmayan', 404, 'DELETE', `waitlist/deleteEntry/${lesson.id}/${d}`);
}

async function run() {
  equal('özet', (await send('GET', 'dashboard/getDashboardSummary')).data, { rooms: 4, members: 12, trainers: 5 });

  for (const [path, name, extra] of [['rooms', 'Room', {}], ['lesson-types', 'LessonType', {}], ['trainers', 'Trainer', { hourlyFee: 100.5 }]]) {
    const item = await expect('ekleme', 201, 'POST', `${path}/create${name}`, { name: ' Işık Test ', ...extra });
    equal('ad kırpılır', item.name, 'Işık Test');
    await expect('aynı ad, büyük harf', 400, 'POST', `${path}/create${name}`, { name: 'IŞIK TEST', ...extra });
    for (const bad of ['', '   ', 'a', '\u200b\u200b', '--', 'x'.repeat(101), null])
      await expect('geçersiz ad', 400, 'POST', `${path}/create${name}`, { name: bad, ...extra });
    await expect('düzenleme', 200, 'PUT', `${path}/update${name}/${item.id}`, { name: 'Yeni Ad', ...extra });
    await expect('silme', 204, 'DELETE', `${path}/delete${name}/${item.id}`);
    await expect('olmayan kayıt', 404, 'DELETE', `${path}/delete${name}/${item.id}`);
    await expect('oturumu olan silinmez', 409, 'DELETE', `${path}/delete${name}/1`);
  }

  const first = await expect('oturum', 201, 'POST', 'sessions/createSession', session(day(300), '10.00'));
  await expect('salon çakışması', 409, 'POST', 'sessions/createSession', session(day(300), '10.59', 1, 1, 2));
  await expect('eğitmen çakışması', 409, 'POST', 'sessions/createSession', session(day(300), '09.01', 1, 2, 1));
  const second = await expect('1 saat sonrası', 201, 'POST', 'sessions/createSession', session(day(300), '11.00', 1, 1, 2));
  await expect('gece dersi', 201, 'POST', 'sessions/createSession', session(day(301), '23.30'));
  await expect('gece yarısı çakışması', 409, 'POST', 'sessions/createSession', session(day(302), '00.15'));
  for (const time of ['25.00', '9.00', '10:00', '', null]) await expect('geçersiz saat', 400, 'POST', 'sessions/createSession', session(day(305), time));
  for (const date of ['1999-12-31', '2101-01-01', '2026-02-30', null]) await expect('geçersiz tarih', 400, 'POST', 'sessions/createSession', session(date, '10.00'));

  const { id } = await expect('üye', 201, 'POST', 'members/createMember', { name: 'Test Üye' });
  await expect('kayıtsız tür', 400, 'POST', `members/createMemberSession/${id}`, { sessionId: first.id });
  await expect('ders türleri', 200, 'PUT', `members/updateMemberLessons/${id}`, { lessonTypeIds: [1, 3] });
  await expect('katılım', 201, 'POST', `members/createMemberSession/${id}`, { sessionId: first.id });
  await expect('ikinci katılım', 409, 'POST', `members/createMemberSession/${id}`, { sessionId: first.id });
  await expect('yaklaşan dersi olan tür', 409, 'PUT', `members/updateMemberLessons/${id}`, { lessonTypeIds: [3] });
  await expect('ders türü değişimi', 409, 'PUT', `sessions/updateSession/${first.id}`, session(day(300), '10.00', 2));
  await expect('komşu derse katılım', 201, 'POST', `members/createMemberSession/${id}`, { sessionId: second.id });
  await expect('üyeyi çakıştıran taşıma', 409, 'PUT', `sessions/updateSession/${second.id}`, session(day(300), '10.30', 1, 4, 4));
  await expect('erken yoklama', 400, 'PUT', `insights/updateAttendance/${first.id}/${id}`, { attended: true });
  await expect('gelmedi', 200, 'PUT', `insights/updateAttendance/${first.id}/${id}`, { attended: false });

  await expect('geçmiş ders', 201, 'POST', 'sessions/createSession', session('2025-03-03', '10.00'));
  await expect('ücret değişimi', 200, 'PUT', 'trainers/updateTrainerFee/1', { hourlyFee: 900 });
  equal('geçmiş hakediş değişmez', (await send('GET', 'insights/getTrainerPayouts?period=2025-03')).data.total, 750);

  const report = async () => (await send('GET', 'reports/getCollectionReport?type=monthly')).data;
  await expect('tutarsız aidat', 400, 'POST', 'dues/createDue', { memberId: id, period, isPaid: false });
  await expect('aidat', 201, 'POST', 'dues/createDue', { memberId: id, period, amount: 1234.56, isPaid: false });
  await expect('aynı dönem', 409, 'POST', 'dues/createDue', { memberId: id, period, amount: 1, isPaid: false });
  const before = await report();
  await expect('ödeme', 200, 'PUT', `dues/updateDue/${id}/${period}`, { amount: 1234.56, isPaid: true });
  const after = await report();
  equal('tahsilat artar', +(after.collected - before.collected).toFixed(2), 1234.56);
  equal('bekleyen azalır', +(before.pending - after.pending).toFixed(2), 1234.56);
  await expect('gelecek ödeme günü', 400, 'PUT', `dues/updateDue/${id}/${period}`, { amount: 1, isPaid: true, paidAt: day(1) });
  await expect('geçersiz dönem', 400, 'GET', 'dues/getDues?period=2026-13');

  await expect('uzak dönem', 400, 'POST', 'dues/createDue', { memberId: id, period: '9999-12', amount: 1, isPaid: false });
  equal('eksik aidatlar açılır', (await send('POST', 'dues/createMissingDues', { period: '2025-01' })).data.createdCount, 12);
  equal('ikinci kez açılmaz', (await send('POST', 'dues/createMissingDues', { period: '2025-01' })).data.createdCount, 0);
  const paying = await expect('aidatlı üye', 201, 'POST', 'members/createMember', { name: 'Aidatlı Üye', monthlyFee: 950.5 });
  equal('aylık aidat kaydolur', paying.monthlyFee, 950.5);
  equal('ad değişince aidat korunur', (await send('PUT', `members/updateMember/${paying.id}`, { name: 'Yeni Adı' })).data.monthlyFee, 950.5);
  await expect('geçersiz aidat', 400, 'POST', 'members/createMember', { name: 'Hatalı Üye', monthlyFee: -1 });
  const roll = await expect('yoklama adayları', 200, 'GET', 'insights/getAttendance/' + second.id);
  equal('kayıtlı üye aday değildir', roll.candidates.some((c) => c.id === id), false);
  equal('türe kayıtlı üye adaydır', roll.candidates.some((c) => c.id === 1), true);

  await expect('üye silme', 204, 'DELETE', `members/deleteMember/${id}`);
  equal('silinen üyenin ödemesi raporda kalır', (await report()).collected, after.collected);
  await expect('Deniz Kara #7', 204, 'DELETE', 'members/deleteMember/7');
  equal('aynı adlı #8 kalır', (await send('GET', 'members/getMembers')).data.filter((m) => m.name === 'Deniz Kara').map((m) => m.id), [8]);

  // Hafta kopyalama: uzak gelecekte boş bir kaynak ve hedef hafta kullanılır.
  const monday = (n) => { const d = new Date(`${day(n)}T12:00:00Z`); d.setUTCDate(d.getUTCDate() - ((d.getUTCDay() + 6) % 7)); return d.toISOString().slice(0, 10); };
  const plus = (date, n) => { const d = new Date(`${date}T12:00:00Z`); d.setUTCDate(d.getUTCDate() + n); return d.toISOString().slice(0, 10); };
  const [source, target] = [monday(400), monday(421)];
  const lesson = await expect('kaynak ders', 201, 'POST', 'sessions/createSession', session(source, '10.00'));
  await expect('kaynak ders 2', 201, 'POST', 'sessions/createSession', session(plus(source, 2), '18.00', 2, 2, 2));
  await expect('kaynak katılım', 201, 'POST', 'members/createMemberSession/1', { sessionId: lesson.id });
  await expect('hedefte salon dolu', 201, 'POST', 'sessions/createSession', session(plus(target, 2), '18.30', 1, 2, 3));
  const copy = await expect('kopyalama', 200, 'POST', 'sessions/copyWeek', { from: source, to: target, includeMembers: true });
  equal('kopya sayıları', [copy.createdCount, copy.memberCount, copy.skippedMemberCount], [1, 1, 0]);
  equal('atlanan ders', copy.skipped.map((s) => s.reason), ['Salon dolu']);
  const copied = (await send('GET', `sessions/getSessions?date=${target}`)).data;
  const list = (await send('GET', `insights/getAttendance/${copied[0].id}`)).data.members;
  equal('katılımcı yoklamasız kopyalanır', list.map((m) => [m.memberId, m.attended]), [[1, null]]);
  const again = await expect('ikinci kopyalama', 200, 'POST', 'sessions/copyWeek', { from: source, to: target, includeMembers: true });
  equal('ikinci kez eklenmez', [again.createdCount, again.skipped.map((s) => s.reason)], [0, ['Zaten programda', 'Salon dolu']]);
  const bare = await expect('katılımcısız', 200, 'POST', 'sessions/copyWeek', { from: source, to: monday(442) });
  equal('üye eklenmez', [bare.createdCount, bare.memberCount], [2, 0]);
  const past = await expect('geçmişe kopyalama', 200, 'POST', 'sessions/copyWeek', { from: source, to: monday(-70) });
  equal('geçmiş atlanır', past.createdCount, 0);
  await expect('aynı hafta', 400, 'POST', 'sessions/copyWeek', { from: source, to: plus(source, 3) });
  await expect('boş kaynak', 400, 'POST', 'sessions/copyWeek', { from: monday(700), to: target });
  await expect('eksik gövde', 400, 'POST', 'sessions/copyWeek', { from: source });
  await expect('salonu boş sonuç', 404, 'GET', 'sessions/getSessions?roomId=999');

  const race = await Promise.all(Array.from({ length: 12 }, () => send('POST', 'rooms/createRoom', { name: 'Eşzamanlı' })));
  equal('eşzamanlı istekte tek kayıt', race.filter((r) => r.status === 201).length, 1);
  await contactsAndCapacity();
  await waitingList();
}

try {
  for (let i = 0; ; i++) {
    if (api.exitCode !== null) throw new Error('API açılamadı. Önce "dotnet build" çalıştırın ve 5071 portunun boş olduğunu kontrol edin.');
    try { await fetch(`${base}dashboard/getDashboardSummary`); break; } catch { if (i > 60) throw new Error('API 15 saniyede açılmadı.'); }
    await new Promise((resolve) => setTimeout(resolve, 250));
  }
  await run();
  await authentication();
  failures.forEach((failure) => console.error(`HATA  ${failure}`));
  console.log(failures.length ? `${checks} kontrolden ${failures.length} tanesi başarısız.` : `BAŞARILI: ${checks} kontrolün tamamı geçti.`);
  process.exitCode = failures.length ? 1 : 0;
} catch (error) { console.error(error.message); process.exitCode = 1; }
finally { api.kill(); }
