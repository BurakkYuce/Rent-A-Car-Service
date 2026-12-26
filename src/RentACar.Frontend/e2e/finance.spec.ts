import { expect, test, type Page } from '@playwright/test';

import { ACCOUNT_1, ACCOUNT_2, fixedRate, financeHubEndpoints } from './finance-fakes';
import { BEN, seriousViolations, collectErrors, logIn, problem, writeXsrf } from './common';
import { waitReady, measureOverflow, type VitrinSayfasi } from './showcase-pages';

/**
 * F8.2a finans ekranları (PARA): kasa hub, nakit işlem, bakiye düzeltme, cari virman, tek cari / çok cari toplu,
 * toplu gider, depozito, cari ekstre, otomatik tahsilat, dönem kapanışı, kurlar. Üç zorunlu senaryo (doğrulama
 * hatasında form korunur, oturum düşünce form kaybolmaz, `cakisma` formu silmez) + para (kayıp yanıt → aynı anahtar ve
 * gövdeyle tek işlem, çift tıklama tek istek, toplu işlemde kayıp yanıt sonrası tekrar tek kayıt, mükerrer metni) +
 * axe iki tema + 320/390/768/1440 taşma.
 */
const NETWORK_ERROR = [
  /Failed to load resource: the server responded with a status of 4\d\d/,
  /Failed to load resource: net::ERR_FAILED/,
];
const ME_REVERSE = { ...BEN, izinler: [...BEN.izinler, 'FinanceReverse'] };

const page_ = (
  name: string,
  path: string,
  title: string,
  ready?: (p: Page) => Promise<void>,
): VitrinSayfasi => ({
  ad: name,
  yol: path,
  baslik: title,
  ...(ready ? { hazir: ready } : {}),
});

const KASA = page_('kasa', '/app/kasa', 'Kasa / Banka', (p) =>
  expect(p.getByRole('cell', { name: '2026220905001' })).toBeVisible(),
);
const CASH_ACCOUNT = page_(
  'nakit-islem',
  `/app/finans/nakit-islem?cariId=${ACCOUNT_1}`,
  'Nakit İşlem (Tahsilat / Ödeme)',
  (p) => expect(p.getByRole('heading', { name: 'Ayşe Yılmaz' })).toBeVisible(),
);
const ADJUSTMENT = page_(
  'bakiye-duzeltme',
  `/app/finans/bakiye-duzeltme?cariId=${ACCOUNT_1}`,
  'Bakiye Düzeltme',
  (p) => expect(p.getByRole('heading', { name: 'Ayşe Yılmaz' })).toBeVisible(),
);
const ACCOUNT_TRANSFER = page_('cari-virman', '/app/cari-virman', 'Cari ↔ Cari Virman', (p) =>
  expect(p.getByRole('cell', { name: 'Bora Kaya' })).toBeVisible(),
);
const SINGLE_ACCOUNT = page_(
  'tek-cari-toplu',
  `/app/tek-cari-toplu?cariId=${ACCOUNT_1}`,
  'Tek Cari — Toplu Kapatma',
  (p) => expect(p.getByRole('cell', { name: 'HGS' })).toBeVisible(),
);
const BULK_COLLECTION = page_('toplu-tahsilat', '/app/toplu-tahsilat', 'Toplu Tahsilat');
const BULK_EXPENSE = page_('toplu-gider', '/app/toplu-gider', 'Toplu Gider');
const DEPOSIT = page_('depozito', '/app/depozito', 'Depozito (Emanet) İşlemleri', (p) =>
  expect(p.getByRole('link', { name: 'Ayşe Yılmaz' })).toBeVisible(),
);
const STATEMENT = page_(
  'cari-ekstre',
  `/app/cariler/${ACCOUNT_1}/ekstre`,
  'Ekstre — Ayşe Yılmaz',
  (p) => expect(p.getByRole('cell', { name: 'Kira faturası' })).toBeVisible(),
);
const AUTO = page_(
  'otomatik-tahsilat',
  '/app/otomatik-tahsilat',
  'Otomatik Tahsilat — Elle Çalıştır',
  (p) => expect(p.getByRole('cell', { name: '2026010901001', exact: true })).toBeVisible(),
);
const PERIOD = page_('donem-kapanis', '/app/donem-kapanis', 'Dönem Kapanışı', (p) =>
  expect(p.getByText('30.06.2026')).toBeVisible(),
);
const EXCHANGE_RATES = page_('kurlar', '/app/kurlar', 'Döviz Kurları (TCMB)', (p) =>
  expect(p.getByRole('cell', { name: 'Euro' })).toBeVisible(),
);
const PAGES = [
  KASA,
  CASH_ACCOUNT,
  ADJUSTMENT,
  ACCOUNT_TRANSFER,
  SINGLE_ACCOUNT,
  BULK_COLLECTION,
  BULK_EXPENSE,
  DEPOSIT,
  STATEMENT,
  AUTO,
  PERIOD,
  EXCHANGE_RATES,
];

test.beforeEach(async ({ page }) => {
  await logIn(page, ME_REVERSE);
});

// Sayfa başına ayrı test: tek testte 12 sayfa × 2 tema axe taraması CI'da 30 sn sınırını aşıyordu (~38 sn).
for (const s of PAGES) {
  test(`${s.ad}: içerik + axe iki tema, konsol hatası yok`, async ({ page }) => {
    const errors = collectErrors(page, NETWORK_ERROR);
    await financeHubEndpoints(page);
    await page.emulateMedia({ colorScheme: 'light' });
    await page.goto(s.yol);
    await waitReady(page, s);
    expect(await seriousViolations(page), `${s.ad} açık`).toEqual([]);
    await page.emulateMedia({ colorScheme: 'dark' });
    expect(await seriousViolations(page), `${s.ad} koyu`).toEqual([]);
    expect(errors).toEqual([]);
  });
}

test('kasa: özet kartlar sunucudan (negatif banka), virman kayıp yanıt → AYNI anahtar + gövde → sunucu aynı kimlik', async ({
  page,
}) => {
  const errors = collectErrors(page, NETWORK_ERROR);
  let n = 0;
  const written = await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/kasa/virman') return false;
      if (++n === 1)
        await r.abort('failed'); // sunucu YAZDI, yanıt kayboldu
      else await r.fulfill({ json: { id: 'vr-1' } }); // E06: aynı içerik → 200 aynı id
      return true;
    },
  });
  await page.goto(KASA.yol);
  await waitReady(page, KASA);
  await expect(page.getByText('-2.000,25 ₺')).toBeVisible();
  const form = page.getByRole('region', { name: 'Virman (Kasa ↔ Banka, hesaplar arası)' });
  await form.getByRole('textbox', { name: 'Tutar' }).fill('1.500,75');
  await form.getByRole('combobox', { name: 'Hedef hesap' }).selectOption({ label: 'Ziraat TL' });
  await form.getByRole('button', { name: 'Aktar' }).click();
  await expect(form.getByRole('alert')).toContainText('sonucu bilinmiyor');
  await expect(form.getByRole('textbox', { name: 'Tutar' })).toBeDisabled();
  // Donmuş işlem varken sekmeyi kapatmak sorulur (kopya kaybolmasın).
  await page
    .getByRole('navigation', { name: 'Açık sekmeler' })
    .getByRole('button', { name: /Kasa \/ Banka sekmesini kapat/ })
    .click();
  const leave = page.getByRole('alertdialog');
  await expect(leave).toContainText('Sonucu bilinmeyen bir para işlemi var');
  await leave.getByRole('button', { name: 'Sayfada kal' }).click();
  await form.getByRole('button', { name: 'Aynı işlemi tekrar gönder' }).click();
  await expect(page.getByText('Virman kaydedildi.')).toBeVisible();
  expect(written).toHaveLength(2);
  expect(written[1]?.anahtar).toBe(written[0]?.anahtar);
  expect(written[1]?.govde).toBe(written[0]?.govde);
  expect(JSON.parse(written[0]?.govde ?? '{}')).toEqual({
    kaynak: 'Kasa',
    hedef: 'Banka',
    tutar: '1500.75',
    kaynakHesapId: null,
    hedefHesapId: 'h2',
    doviz: 'TRY',
    makbuzNo: null,
    sube: null,
    aciklama: null,
  });
  expect(errors.filter((h) => !/Failed to load resource/.test(h))).toEqual([]);
});

test('nakit işlem: çift tıklamada tek tahsilat; sonraki işlem YENİ anahtar; tutar bakiye kadar önerilir', async ({
  page,
}) => {
  let paid = 0;
  const written = await financeHubEndpoints(page, {
    balance: () => (paid > 0 ? 0 : 1250.5),
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/tahsilat') return false;
      await new Promise((ok) => setTimeout(ok, 400));
      paid++;
      await r.fulfill({ json: { id: `t-${paid}` } });
      return true;
    },
  });
  await page.goto(CASH_ACCOUNT.yol);
  await waitReady(page, CASH_ACCOUNT);
  const form = page.getByRole('region', { name: 'Tahsilat', exact: true });
  const amount = form.getByRole('textbox', { name: 'Tutar' });
  await expect(amount).toHaveValue('1.250,50');
  await form.getByRole('button', { name: 'Tahsilat Yap' }).dblclick();
  await expect(page.getByText('Tahsilat kaydedildi.')).toBeVisible();
  expect(written).toHaveLength(1);
  expect(JSON.parse(written[0]?.govde ?? '{}')).toMatchObject({
    cariId: ACCOUNT_1,
    tutar: '1250.50',
    hesap: 'Kasa',
  });
  await expect(amount).toHaveValue('');
  await amount.fill('100');
  await form.getByRole('button', { name: 'Tahsilat Yap' }).click();
  await expect.poll(() => written.length).toBe(2);
  expect(written[1]?.anahtar).not.toBe(written[0]?.anahtar);
});

test('nakit işlem: döviz değişince eski kur temizlenir; TRY kur göndermez (#291 M2 dersi)', async ({
  page,
}) => {
  const written = await financeHubEndpoints(page);
  await page.goto(CASH_ACCOUNT.yol);
  await waitReady(page, CASH_ACCOUNT);
  const form = page.getByRole('region', { name: 'Ödeme (tediye)' });
  await form.getByRole('textbox', { name: 'Tutar' }).fill('50');
  await form.getByRole('combobox', { name: 'Döviz' }).selectOption('EUR');
  await form.getByRole('textbox', { name: 'Kur' }).fill('36,5');
  await form.getByRole('combobox', { name: 'Döviz' }).selectOption('USD');
  await expect(form.getByRole('textbox', { name: 'Kur' })).toHaveValue('');
  await form.getByRole('button', { name: 'Ödeme Yap' }).click();
  await expect(page.getByText('Ödeme kaydedildi.')).toBeVisible();
  const body = JSON.parse(written[0]?.govde ?? '{}') as Record<string, unknown>;
  expect(body).toMatchObject({ doviz: 'USD', tutar: '50.00' });
  expect('kur' in body).toBe(false);
});

test('toplu tahsilat: kayıp yanıt → tekrar AYNI satırlarla → 409 mükerrer (aynı içerik) → ikinci parti yazılmaz', async ({
  page,
}) => {
  const errors = collectErrors(page, NETWORK_ERROR);
  let n = 0;
  const written = await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/toplu-tahsilat') return false;
      if (++n === 1) await r.abort('failed');
      else
        await problem(
          r,
          409,
          'mukerrer',
          'Bu toplu tahsilat zaten kaydedildi (No TH-1, 2 satır).',
          {
            mevcut: { id: 't1', belgeNo: 'TH-1', tutar: 1500.5, doviz: 'TRY', ayniIcerik: true },
          },
        );
      return true;
    },
  });
  await page.goto(BULK_COLLECTION.yol);
  await waitReady(page, BULK_COLLECTION);
  const row1 = page.getByRole('group', { name: 'Satır 1' });
  await row1.getByRole('combobox', { name: 'Cari' }).fill('Ay');
  await page.getByRole('option', { name: 'Ayşe Yılmaz' }).click();
  await row1.getByRole('textbox', { name: 'Tutar' }).fill('1.000,50');
  await page.getByRole('button', { name: 'Satır Ekle' }).click();
  const row2 = page.getByRole('group', { name: 'Satır 2' });
  await row2.getByRole('combobox', { name: 'Cari' }).fill('Bo');
  await page.getByRole('option', { name: 'Bora Kaya' }).click();
  await row2.getByRole('textbox', { name: 'Tutar' }).fill('500');
  await page.getByRole('button', { name: 'Toplu Tahsilat Yap' }).click();
  await expect(page.getByRole('alert').filter({ hasText: 'sonucu bilinmiyor' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Satır Ekle' })).toBeDisabled();
  await page.getByRole('button', { name: 'Aynı işlemi tekrar gönder' }).click();
  await expect(page.getByText('İşlem zaten kaydedildi')).toBeVisible();
  await expect(
    page.getByText('Bu toplu tahsilat zaten kaydedildi (No TH-1, 2 satır).'),
  ).toBeVisible();
  // Mükerrer metni kullanıcıyı ikinci işleme yönlendirmez; form temizlenir, tekrar düğmesi kalkar.
  await expect(page.getByRole('button', { name: 'Aynı işlemi tekrar gönder' })).toHaveCount(0);
  await expect(page.getByRole('group', { name: 'Satır 2' })).toHaveCount(0);
  expect(written).toHaveLength(2);
  expect(written[1]?.anahtar).toBe(written[0]?.anahtar);
  expect(written[1]?.govde).toBe(written[0]?.govde);
  expect(JSON.parse(written[0]?.govde ?? '{}')).toEqual({
    satirlar: [
      { cariId: ACCOUNT_1, tutar: '1000.50', aciklama: null },
      { cariId: 'c0c0c0c0-0000-4000-8000-000000000002', tutar: '500.00', aciklama: null },
    ],
    hesap: 'Kasa',
    hesapId: null,
    kanal: 'Masaüstü',
  });
  expect(errors.filter((h) => !/Failed to load resource/.test(h))).toEqual([]);
});

test('bakiye düzeltme: dönem kilidi alan hatası → form KORUNUR, aynı anahtarla düzeltilip gönderilir; onaylı', async ({
  page,
}) => {
  const errors = collectErrors(page, NETWORK_ERROR);
  let n = 0;
  const written = await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/bakiye-duzeltme') return false;
      if (++n === 1)
        await problem(r, 400, 'dogrulama', 'Doğrulama hatası.', {
          errors: { tarih: ['Dönem 30.06.2026 tarihine kadar KAPALI; bu tarihe kayıt atılamaz.'] },
        });
      else await r.fulfill({ json: { id: 'bd-1' } });
      return true;
    },
  });
  await page.goto(ADJUSTMENT.yol);
  await waitReady(page, ADJUSTMENT);
  await page
    .getByRole('combobox', { name: 'Yön' })
    .selectOption({ label: 'Borçlandır (borcu artır)' });
  const amount = page.getByRole('textbox', { name: 'Tutar' });
  await amount.fill('10,555');
  await page.getByRole('button', { name: 'Düzeltmeyi Kaydet' }).click();
  await expect(page.getByText('En fazla 2 ondalık hane girilebilir.')).toBeVisible();
  expect(written).toHaveLength(0);
  await amount.fill('12,40');
  await page.getByRole('textbox', { name: 'Tarih' }).fill('15.06.2026');
  await page.getByRole('button', { name: 'Düzeltmeyi Kaydet' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Onayla' }).click();
  await expect(page.getByText('bu tarihe kayıt atılamaz')).toBeVisible();
  await expect(amount).toHaveValue('12,40');
  expect(JSON.parse(written[0]?.govde ?? '{}')).toMatchObject({
    cariId: ACCOUNT_1,
    yon: 'Borclandir',
    tutar: '12.40',
    tarih: '2026-06-14T21:00:00.000Z',
  });
  await page.getByRole('textbox', { name: 'Tarih' }).fill('');
  await page.getByRole('button', { name: 'Düzeltmeyi Kaydet' }).click();
  await page.getByRole('alertdialog').getByRole('button', { name: 'Onayla' }).click();
  await expect(page.getByText('Düzeltme kaydedildi.')).toBeVisible();
  expect(written[1]?.anahtar).toBe(written[0]?.anahtar); // ilk istek yazılmadı: aynı işlem
  expect(errors).toEqual([]);
});

test('cari virman: oturum düşünce form kaybolmaz — yerinde giriş, AYNI istek (aynı anahtar)', async ({
  page,
}) => {
  let n = 0;
  const written = await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/cari-virman') return false;
      if (++n === 1) await problem(r, 401, 'oturum_yok', 'Oturum açık değil.');
      else await r.fulfill({ json: { id: 'cv-2' } });
      return true;
    },
  });
  await page.route('**/api/ui/v1/oturum/xsrf', async (route) => {
    await writeXsrf(page, 'anonim-belirtec');
    return route.fulfill({ status: 204 });
  });
  await page.route('**/api/ui/v1/oturum/giris', async (route) => {
    await writeXsrf(page, 'yeni-belirtec');
    return route.fulfill({ json: ME_REVERSE });
  });
  await page.goto(ACCOUNT_TRANSFER.yol);
  await waitReady(page, ACCOUNT_TRANSFER);
  const form = page.getByRole('region', { name: 'Virman', exact: true });
  await form.getByRole('combobox', { name: 'Kaynak Cari (alacak)' }).fill('Ay');
  await page.getByRole('option', { name: 'Ayşe Yılmaz' }).click();
  await form.getByRole('combobox', { name: 'Hedef Cari (borç)' }).fill('Bo');
  await page.getByRole('option', { name: 'Bora Kaya' }).click();
  await form.getByRole('textbox', { name: 'Tutar' }).fill('300');
  await form.getByRole('button', { name: 'Virman Yap' }).click();
  const dialog = page.getByRole('dialog', { name: 'Oturumunuz sona erdi' });
  await expect(dialog).toBeVisible();
  await expect(page.getByRole('textbox', { name: 'Tutar', includeHidden: true })).toHaveValue(
    '300,00',
  );
  await dialog.getByLabel('Parola').fill('rastgele-e2e-parolasi');
  await dialog.getByRole('button', { name: 'Giriş yap ve devam et' }).click();
  await expect(page.getByText('Virman kaydedildi.')).toBeVisible();
  expect(written).toHaveLength(2);
  expect(written[1]?.govde).toBe(written[0]?.govde);
  expect(written[1]?.anahtar).toBe(written[0]?.anahtar);
  expect(JSON.parse(written[0]?.govde ?? '{}')).toMatchObject({
    kaynakCariId: ACCOUNT_1,
    hedefCariId: 'c0c0c0c0-0000-4000-8000-000000000002',
    tutar: '300.00',
  });
});

test('kurlar: sabit kur PUT cakisma formu silmez — güncel kayıt birleşir, sonraki PUT yeni sürümle', async ({
  page,
}) => {
  const errors = collectErrors(page, NETWORK_ERROR);
  let version = 'sk-1';
  let bitTar: string | null = null;
  let put = 0;
  const written = await financeHubEndpoints(page, {
    fixed: () => fixedRate({ surum: version, bitTar }),
    write: async (r) => {
      if (r.request().method() !== 'PUT') return false;
      if (++put === 1) {
        version = 'sk-2';
        bitTar = '2026-12-31'; // başka oturum bitiş tarihi girdi
        await problem(r, 409, 'cakisma', 'Kayıt siz düzenlerken değişti; güncel hâli yükleyin.');
      } else await r.fulfill({ status: 204 });
      return true;
    },
  });
  await page.goto(EXCHANGE_RATES.yol);
  await waitReady(page, EXCHANGE_RATES);
  await page.getByRole('button', { name: 'Düzenle' }).click();
  const exchangeRate = page.getByRole('textbox', { name: 'Sabit Kur (TL / 1 birim)' });
  // Düzenle formu doldurur; değer DOM'a sonraki değişiklik algılamasında yazılır. Beklemeden `fill` yarışır: seçim
  // boş kutuda yapılır, sonra gelen "36,500000" imleci sona taşır ve "37,25" sona eklenir (CI'da "36,50000037,25").
  await expect(exchangeRate).toHaveValue('36,500000');
  await exchangeRate.fill('37,25');
  await page.getByRole('button', { name: 'Kaydet' }).click();
  await expect(page.locator('rc-uyari-bandi')).toContainText('Kayıt siz düzenlerken değişti');
  await expect(exchangeRate).toHaveValue('37,250000'); // form SİLİNMEDİ
  await expect(page.getByRole('textbox', { name: 'Bitiş (ops.)' })).toHaveValue('31.12.2026');
  expect(JSON.parse(written[0]?.govde ?? '{}')).toEqual({
    kur: 37.25,
    basTar: null,
    bitTar: null,
    aktif: true,
    surum: 'sk-1',
  });
  await page.getByRole('button', { name: 'Kaydet' }).click();
  await expect(page.getByText('Sabit kur kaydedildi.')).toBeVisible();
  expect(JSON.parse(written[1]?.govde ?? '{}')).toEqual({
    kur: 37.25,
    basTar: null,
    bitTar: '2026-12-31',
    aktif: true,
    surum: 'sk-2',
  });
  expect(errors).toEqual([]);
});

test('dönem kapanışı: kilitle ve kilit kaldır ONAYLI; vazgeçilirse istek gitmez', async ({
  page,
}) => {
  const written = await financeHubEndpoints(page, {
    write: async (r) => {
      await r.fulfill({ status: 204 });
      return true;
    },
  });
  await page.goto(PERIOD.yol);
  await waitReady(page, PERIOD);
  await page.getByRole('textbox', { name: 'Kapanış Tarihi' }).fill('31.08.2026');
  await page.getByRole('button', { name: 'Dönemi Kapat (fiş + kilit)' }).click();
  const dialog = page.getByRole('alertdialog');
  await expect(dialog).toContainText('Kilidi kaldırmak kapanış fişini geri almaz');
  await dialog.getByRole('button', { name: 'Vazgeç' }).click();
  expect(written).toHaveLength(0);
  await page.getByRole('button', { name: 'Dönemi Kapat (fiş + kilit)' }).click();
  await page
    .getByRole('alertdialog')
    .getByRole('button', { name: 'Dönemi Kapat (fiş + kilit)' })
    .click();
  await expect(page.getByText('Dönem kapatıldı.')).toBeVisible();
  expect(JSON.parse(written[0]?.govde ?? '{}')).toEqual({ kapanisTarihi: '2026-08-31' });
  expect(written[0]?.anahtar).toBeUndefined(); // E36 yapısal: işlem anahtarı yok
});

test('dönem kapanışı: sunucunun alan hatası (ileri tarih) Kapanış Tarihi altında GÖRÜNÜR, değer korunur', async ({
  page,
}) => {
  const MESSAGE = 'Kapanış tarihi bugünden ileri olamaz.';
  await financeHubEndpoints(page, {
    write: async (r) => {
      await problem(r, 400, 'dogrulama', MESSAGE, { errors: { kapanisTarihi: [MESSAGE] } });
      return true;
    },
  });
  await page.goto(PERIOD.yol);
  await waitReady(page, PERIOD);
  const field = page.getByRole('textbox', { name: 'Kapanış Tarihi' });
  await field.fill('31.08.2026');
  await page.getByRole('button', { name: 'Dönemi Kapat (fiş + kilit)' }).click();
  await page
    .getByRole('alertdialog')
    .getByRole('button', { name: 'Dönemi Kapat (fiş + kilit)' })
    .click();
  await expect(page.getByText(MESSAGE)).toBeVisible();
  await expect(field).toHaveAttribute('aria-invalid', 'true');
  await expect(field).toHaveValue('31.08.2026');
});

// ---------------------------------------------------------------- r299 bağımsız inceleme düzeltmeleri

test('r299 HIGH-1: kayıp yanıt → tekrar → mevcut SUZ 409: "daha önce kaydedildi", "yazılmadı/değişti" denmez', async ({
  page,
}) => {
  let n = 0;
  const written = await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/tahsilat') return false;
      if (++n === 1)
        await r.abort('failed'); // sunucu YAZDI, yanıt kayboldu
      else
        await problem(r, 409, 'mukerrer', 'Bu işlem zaten kaydedilmiş (çift gönderim / mükerrer).');
      return true;
    },
  });
  await page.goto(CASH_ACCOUNT.yol);
  await waitReady(page, CASH_ACCOUNT);
  const form = page.getByRole('region', { name: 'Tahsilat', exact: true });
  await form.getByRole('button', { name: 'Tahsilat Yap' }).click();
  await form.getByRole('button', { name: 'Aynı işlemi tekrar gönder' }).click();
  await expect(page.getByText('İşlem daha önce kaydedildi')).toBeVisible();
  await expect(
    page.getByText(
      'Bu işlem daha önce kaydedildi; ikinci kez yazılmadı. Hareketleri kontrol edin.',
    ),
  ).toBeVisible();
  await expect(page.getByText('Kayıt değişmiş')).toHaveCount(0);
  await expect(page.getByText('işleminiz yazılmadı')).toHaveCount(0);
  expect(written).toHaveLength(2);
  expect(written[1]?.anahtar).toBe(written[0]?.anahtar);
});

test('r299 MEDIUM-2: TRY bakiye önerisi dövize geçince temizlenir; USD tutarı olarak GİTMEZ', async ({
  page,
}) => {
  const written = await financeHubEndpoints(page);
  await page.goto(CASH_ACCOUNT.yol);
  await waitReady(page, CASH_ACCOUNT);
  const form = page.getByRole('region', { name: 'Tahsilat', exact: true });
  const amount = form.getByRole('textbox', { name: 'Tutar' });
  await expect(amount).toHaveValue('1.250,50');
  await form.getByRole('combobox', { name: 'Döviz' }).selectOption('USD');
  await expect(amount).toHaveValue('');
  await form.getByRole('button', { name: 'Tahsilat Yap' }).click();
  expect(written).toHaveLength(0); // tutar boş: istemci doğrulaması
  await form.getByRole('combobox', { name: 'Döviz' }).selectOption('TRY');
  await expect(amount).toHaveValue('1.250,50');
});

test('r299 MEDIUM-1: istek uçarken form ve satır ekle/sil kilitli; satır hatası doğru satırda', async ({
  page,
}) => {
  await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/toplu-tahsilat') return false;
      await new Promise((ok) => setTimeout(ok, 1000));
      await problem(r, 400, 'dogrulama', 'Tutar çok büyük.', {
        errors: { 'satirlar[1].tutar': ['Satır 2 tutarı çok büyük.'] },
      });
      return true;
    },
  });
  await page.goto(BULK_COLLECTION.yol);
  await waitReady(page, BULK_COLLECTION);
  const row = (i: number) => page.getByRole('group', { name: `Satır ${i}` });
  await row(1).getByRole('combobox', { name: 'Cari' }).fill('Ay');
  await page.getByRole('option', { name: 'Ayşe Yılmaz' }).click();
  await row(1).getByRole('textbox', { name: 'Tutar' }).fill('100');
  await page.getByRole('button', { name: 'Satır Ekle' }).click();
  await row(2).getByRole('combobox', { name: 'Cari' }).fill('Bo');
  await page.getByRole('option', { name: 'Bora Kaya' }).click();
  await row(2).getByRole('textbox', { name: 'Tutar' }).fill('999999');
  await page.getByRole('button', { name: 'Toplu Tahsilat Yap' }).click();
  await expect(page.getByRole('button', { name: 'Satır Ekle' })).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Satır 1 sil' })).toBeDisabled();
  await expect(row(1).getByRole('textbox', { name: 'Tutar' })).toBeDisabled();
  await expect(row(2).getByText('Satır 2 tutarı çok büyük.')).toBeVisible();
  await expect(row(1).getByText('Satır 2 tutarı çok büyük.')).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Satır Ekle' })).toBeEnabled();
});

test('r299 LOW-1: dönem kapanışı ve ekstre ters kayıt çift tık → tek onay, tek POST', async ({
  page,
}) => {
  const written = await financeHubEndpoints(page, {
    write: async (r) => {
      await r.fulfill({ status: r.request().method() === 'POST' ? 204 : 200 });
      return true;
    },
  });
  await page.goto(PERIOD.yol);
  await waitReady(page, PERIOD);
  await page.getByRole('textbox', { name: 'Kapanış Tarihi' }).fill('31.08.2026');
  await page.getByRole('button', { name: 'Dönemi Kapat (fiş + kilit)' }).dblclick();
  await expect(page.getByRole('alertdialog')).toHaveCount(1);
  await page
    .getByRole('alertdialog')
    .getByRole('button', { name: 'Dönemi Kapat (fiş + kilit)' })
    .click();
  await expect(page.getByText('Dönem kapatıldı.')).toBeVisible();
  expect(written).toHaveLength(1);

  await page.goto(STATEMENT.yol);
  await waitReady(page, STATEMENT);
  await page.getByRole('button', { name: 'Ters Kayıt' }).first().dblclick();
  await expect(page.getByRole('alertdialog')).toHaveCount(1);
  await page.getByRole('alertdialog').getByRole('button', { name: 'Ters Kayıt' }).click();
  await expect(page.getByText('Ters kayıt alındı.')).toBeVisible();
  expect(written).toHaveLength(2);
});

test('r299 LOW-3: aynı sekmede ?cariId= değişince sayfa yeni cariye geçer', async ({ page }) => {
  await financeHubEndpoints(page);
  await page.goto(CASH_ACCOUNT.yol);
  await waitReady(page, CASH_ACCOUNT);
  await page.evaluate((url) => {
    history.pushState({}, '', url);
    dispatchEvent(new PopStateEvent('popstate', { state: {} }));
  }, `/app/finans/nakit-islem?cariId=${ACCOUNT_2}`);
  await expect(page.getByRole('heading', { name: 'Bora Kaya' })).toBeVisible();
  await expect(page.getByRole('combobox', { name: 'Cari', exact: true })).toHaveValue('Bora Kaya');
  await expect(
    page
      .getByRole('region', { name: 'Tahsilat', exact: true })
      .getByRole('textbox', { name: 'Tutar' }),
  ).toHaveValue(''); // alacaklı: öneri yok
});

// ---------------------------------------------------------------- tek para çekirdeği: #299 L-new-1

const goToCustomer = (page: Page, url: string) =>
  page.evaluate((u) => {
    history.pushState({}, '', u);
    dispatchEvent(new PopStateEvent('popstate', { state: {} }));
  }, url);

test('#299 L-new-1: kirli formda ?cariId= değişimi SORULUR; vazgeçilirse cari ve yazılan tutar kalır', async ({
  page,
}) => {
  await financeHubEndpoints(page);
  await page.goto(CASH_ACCOUNT.yol);
  await waitReady(page, CASH_ACCOUNT);
  const pay = page.getByRole('region', { name: 'Ödeme (tediye)' });
  await pay.getByRole('textbox', { name: 'Tutar' }).fill('75');
  await goToCustomer(page, `/app/finans/nakit-islem?cariId=${ACCOUNT_2}`);
  const dialog = page.getByRole('alertdialog');
  await expect(dialog).toContainText('Ayşe Yılmaz');
  await dialog.getByRole('button', { name: 'Vazgeç' }).click();
  await expect(page.getByRole('heading', { name: 'Ayşe Yılmaz' })).toBeVisible();
  await expect(pay.getByRole('textbox', { name: 'Tutar' })).toHaveValue('75,00');
});

test('#299 L-new-1: onaylanırsa form temizlenir ve yeni cariye geçilir (tutar TAŞINMAZ)', async ({
  page,
}) => {
  await financeHubEndpoints(page);
  await page.goto(CASH_ACCOUNT.yol);
  await waitReady(page, CASH_ACCOUNT);
  const pay = page.getByRole('region', { name: 'Ödeme (tediye)' });
  await pay.getByRole('textbox', { name: 'Tutar' }).fill('75');
  await goToCustomer(page, `/app/finans/nakit-islem?cariId=${ACCOUNT_2}`);
  await page
    .getByRole('alertdialog')
    .getByRole('button', { name: 'Değişiklikleri sil ve geç' })
    .click();
  await expect(page.getByRole('heading', { name: 'Bora Kaya' })).toBeVisible();
  await expect(pay.getByRole('textbox', { name: 'Tutar' })).toHaveValue('');
});

test('#299 L-new-1: bakiye düzeltme onayı HANGİ carinin düzeltileceğini söyler', async ({
  page,
}) => {
  const written = await financeHubEndpoints(page);
  await page.goto(ADJUSTMENT.yol);
  await waitReady(page, ADJUSTMENT);
  await page.getByRole('textbox', { name: 'Tutar' }).fill('12,40');
  await page.getByRole('button', { name: 'Düzeltmeyi Kaydet' }).click();
  const dialog = page.getByRole('alertdialog');
  await expect(dialog).toContainText('Ayşe Yılmaz carisinin bakiyesi düzeltilecek');
  await dialog.getByRole('button', { name: 'Vazgeç' }).click();
  expect(written).toHaveLength(0);
});

test('r316 L2: gönderim uçarken gelen ?cariId= değişimi KAYBOLMAZ — yanıt gelince yeni cariye geçilir', async ({
  page,
}) => {
  let release: () => void = () => undefined;
  const gate = new Promise<void>((res) => (release = res));
  await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/odeme') return false;
      await gate;
      await r.fulfill({ json: { id: 'o-1' } });
      return true;
    },
  });
  await page.goto(CASH_ACCOUNT.yol);
  await waitReady(page, CASH_ACCOUNT);
  const pay = page.getByRole('region', { name: 'Ödeme (tediye)' });
  await pay.getByRole('textbox', { name: 'Tutar' }).fill('50');
  await pay.getByRole('button', { name: 'Ödeme Yap' }).click();
  await expect(pay.getByRole('button', { name: /Gönderiliyor/ })).toBeVisible();
  await goToCustomer(page, `/app/finans/nakit-islem?cariId=${ACCOUNT_2}`);
  await expect(page.getByRole('heading', { name: 'Ayşe Yılmaz' })).toBeVisible();
  release();
  await expect(page.getByText('Ödeme kaydedildi.')).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Bora Kaya' })).toBeVisible();
});

// ---------------------------------------------------------------- r316 M1: oturum bağlamı

test('r316 M1: çıkış sırasında uçan virman yanıtı çıkıştan SONRA gelir → aynı sekmede başka kullanıcı eski kilitli formu GÖRMEZ', async ({
  page,
}) => {
  const keys: string[] = [];
  let release: () => void = () => undefined;
  const gate = new Promise<void>((res) => (release = res));
  await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/cari-virman') return false;
      keys.push(r.request().headers()['idempotency-key'] ?? '');
      if (keys.length === 1) {
        await gate;
        await problem(r, 503, 'sunucu', 'Geçici hata.').catch(() => undefined);
      } else await r.fulfill({ json: { id: 'cv-2' } });
      return true;
    },
  });
  await page.route('**/api/ui/v1/oturum/cikis', (route) => route.fulfill({ status: 204 }));
  await page.route('**/api/ui/v1/oturum/xsrf', async (route) => {
    await writeXsrf(page, 'anonim');
    return route.fulfill({ status: 204 });
  });
  await page.route('**/api/ui/v1/oturum/giris', async (route) => {
    await writeXsrf(page, 'yeni');
    return route.fulfill({
      json: {
        ...BEN,
        kullanici: { ...BEN.kullanici, id: 'baska-kullanici', kullaniciAdi: 'baska' },
      },
    });
  });
  await page.goto(ACCOUNT_TRANSFER.yol);
  await waitReady(page, ACCOUNT_TRANSFER);
  const form = page.getByRole('region', { name: 'Virman', exact: true });
  await form.getByRole('combobox', { name: 'Kaynak Cari (alacak)' }).fill('Ay');
  await page.getByRole('option', { name: 'Ayşe Yılmaz' }).click();
  await form.getByRole('combobox', { name: 'Hedef Cari (borç)' }).fill('Bo');
  await page.getByRole('option', { name: 'Bora Kaya' }).click();
  await form.getByRole('textbox', { name: 'Tutar' }).fill('300');
  await form.getByRole('button', { name: 'Virman Yap' }).click();
  await expect.poll(() => keys.length).toBe(1);
  await page.getByRole('button', { name: 'Çıkış yap' }).click();
  // Uçan para işlemi varken çıkış sorulur; kullanıcı yine de ayrılır.
  await page
    .getByRole('alertdialog', { name: 'Sayfadan ayrılınsın mı?' })
    .getByRole('button', { name: 'Sayfadan ayrıl' })
    .click();
  await expect(page.getByLabel('Parola')).toBeVisible();
  release(); // 503 çıkıştan SONRA gelir
  await page.waitForTimeout(300);
  await page.getByLabel('Firma kodu').fill('pilot');
  await page.getByLabel('Kullanıcı adı').fill('baska');
  await page.getByLabel('Parola').fill('rastgele-e2e-parolasi');
  await page.getByRole('button', { name: 'Giriş yap' }).click();
  await page.goto(ACCOUNT_TRANSFER.yol);
  await waitReady(page, ACCOUNT_TRANSFER);
  const f2 = page.getByRole('region', { name: 'Virman', exact: true });
  await expect(f2.getByRole('textbox', { name: 'Tutar' })).toHaveValue('');
  await expect(f2.getByRole('textbox', { name: 'Tutar' })).toBeEnabled();
  await expect(f2.getByRole('button', { name: 'Aynı işlemi tekrar gönder' })).toHaveCount(0);
  await expect(f2.getByRole('combobox', { name: 'Kaynak Cari (alacak)' })).toHaveValue('');
  expect(keys).toHaveLength(1);
});

// #320 B2: sekmeler arası kanal VARKEN bağlam hemen düşer; kanal YOKKEN (eski tarayıcı, engelli) ikinci savunma tekrar
// öncesi sunucu doğrulamasıdır — iki yolda da eski kullanıcının denemesi GÖNDERİLMEZ.
for (const noChannel of [false, true]) {
  test(`r316 M-new / #320 B2 (${noChannel ? 'kanal YOK' : 'kanal var'}): iki sekme — sekme 1 çıkış + BAŞKA kullanıcı → sekme 2 eski denemeyi TEKRAR GÖNDEREMEZ`, async ({
    context,
  }) => {
    if (noChannel)
      await context.addInitScript(() => {
        (window as unknown as Record<string, unknown>)['BroadcastChannel'] = undefined;
      });
    const other = {
      ...BEN,
      kullanici: { ...BEN.kullanici, id: 'baska-kullanici', kullaniciAdi: 'baska' },
    };
    /** Ortak çerezin sahibi: sunucunun `GET oturum/ben` yanıtı her iki sekmede de bu. */
    let cookieOwner: object | null = BEN;
    const p1 = await context.newPage();
    const p2 = await context.newPage();
    const sent: string[] = [];
    let n = 0;
    for (const [tab, p] of [
      ['1', p1],
      ['2', p2],
    ] as const) {
      await financeHubEndpoints(p, {
        write: async (r, path) => {
          if (path !== '/api/ui/v1/finans/cari-virman') return false;
          sent.push(tab);
          if (++n === 1) await r.abort('failed');
          else await r.fulfill({ json: { id: 'cv-x' } });
          return true;
        },
      });
      await p.route('**/api/ui/v1/oturum/ben', (route) =>
        cookieOwner
          ? route.fulfill({ json: cookieOwner })
          : problem(route, 401, 'oturum_yok', 'Oturum açık değil.'),
      );
      await p.route('**/api/ui/v1/oturum/cikis', (route) => {
        cookieOwner = null;
        return route.fulfill({ status: 204 });
      });
      await p.route('**/api/ui/v1/oturum/xsrf', async (route) => {
        await writeXsrf(p, 'anonim');
        return route.fulfill({ status: 204 });
      });
      await p.route('**/api/ui/v1/oturum/giris', async (route) => {
        await writeXsrf(p, 'yeni');
        cookieOwner = other;
        return route.fulfill({ json: other });
      });
    }
    await p1.goto(CASH_ACCOUNT.yol);
    await waitReady(p1, CASH_ACCOUNT);
    await p2.goto(ACCOUNT_TRANSFER.yol);
    await waitReady(p2, ACCOUNT_TRANSFER);
    const form = p2.getByRole('region', { name: 'Virman', exact: true });
    await form.getByRole('combobox', { name: 'Kaynak Cari (alacak)' }).fill('Ay');
    await p2.getByRole('option', { name: 'Ayşe Yılmaz' }).click();
    await form.getByRole('combobox', { name: 'Hedef Cari (borç)' }).fill('Bo');
    await p2.getByRole('option', { name: 'Bora Kaya' }).click();
    await form.getByRole('textbox', { name: 'Tutar' }).fill('300');
    await form.getByRole('button', { name: 'Virman Yap' }).click();
    await expect(form.getByRole('button', { name: 'Aynı işlemi tekrar gönder' })).toBeVisible();

    await p1.bringToFront();
    await p1.getByRole('button', { name: 'Çıkış yap' }).click();
    await expect(p1.getByLabel('Parola')).toBeVisible();
    await p1.getByLabel('Firma kodu').fill('pilot');
    await p1.getByLabel('Kullanıcı adı').fill('baska');
    await p1.getByLabel('Parola').fill('rastgele-e2e-parolasi');
    await p1.getByRole('button', { name: 'Giriş yap' }).click();
    await expect(p1.getByLabel('Parola')).toHaveCount(0);

    // Tab 2: with the channel the context drops across tabs; without it the retry button stays, but pressing it makes the
    // server check see another user. Either way the old user's attempt is not sent; the page reloads to Panel with a reason.
    await p2.bringToFront();
    const retry = form.getByRole('button', { name: 'Aynı işlemi tekrar gönder' });
    if (noChannel) await retry.click();
    await expect(retry).toHaveCount(0);
    await expect(p2.locator('rc-uyari-bandi')).toContainText('Oturum başka bir kullanıcıya geçti');
    await expect(p2).toHaveURL(/\/app\/panel$/);
    expect(sent).toEqual(['2']);
  });
}

// ------------------------------------------- 2026-09-25: tekrar öncesi 401 → yeniden giriş, aynı kimlikte aynı anahtar

/** Donmuş virman kurar (ilk yazım kayıp yanıt), sonra oturumu "düşürür": `GET oturum/ben` 401 döner. */
async function frozenTransferWithExpiredSession(page: Page, loginAs: object) {
  let expired = false;
  /** Sunucudaki oturum: girişten sonra `loginAs` (şube kapsamı farklı olabilir). */
  let current: object = ME_REVERSE;
  const written = await financeHubEndpoints(page, {
    write: async (r, path) => {
      if (path !== '/api/ui/v1/finans/cari-virman') return false;
      if (written.length === 1) await r.abort('failed');
      else await r.fulfill({ json: { id: 'cv-9' } });
      return true;
    },
  });
  await page.route('**/api/ui/v1/oturum/ben', (route) =>
    expired
      ? problem(route, 401, 'oturum_yok', 'Oturum açık değil.')
      : route.fulfill({ json: current }),
  );
  await page.route('**/api/ui/v1/oturum/xsrf', async (route) => {
    await writeXsrf(page, 'anonim');
    return route.fulfill({ status: 204 });
  });
  await page.route('**/api/ui/v1/oturum/giris', async (route) => {
    await writeXsrf(page, 'yeni');
    expired = false;
    current = loginAs;
    return route.fulfill({ json: loginAs });
  });
  await page.goto(ACCOUNT_TRANSFER.yol);
  await waitReady(page, ACCOUNT_TRANSFER);
  const form = page.getByRole('region', { name: 'Virman', exact: true });
  await form.getByRole('combobox', { name: 'Kaynak Cari (alacak)' }).fill('Ay');
  await page.getByRole('option', { name: 'Ayşe Yılmaz' }).click();
  await form.getByRole('combobox', { name: 'Hedef Cari (borç)' }).fill('Bo');
  await page.getByRole('option', { name: 'Bora Kaya' }).click();
  await form.getByRole('textbox', { name: 'Tutar' }).fill('300');
  await form.getByRole('button', { name: 'Virman Yap' }).click();
  const retry = form.getByRole('button', { name: 'Aynı işlemi tekrar gönder' });
  await expect(retry).toBeVisible();
  expired = true;
  return { form, retry, written };
}

test('tekrar öncesi oturum düşmüş (401): deneme bırakılmaz — yeniden giriş, AYNI kullanıcı → AYNI anahtar + gövdeyle tek işlem', async ({
  page,
}) => {
  const { retry, written } = await frozenTransferWithExpiredSession(page, ME_REVERSE);
  await retry.click();
  const dialog = page.getByRole('dialog', { name: 'Oturumunuz sona erdi' });
  await expect(dialog).toBeVisible();
  expect(written).toHaveLength(1); // doğrulanmadan gönderilmez
  await dialog.getByLabel('Parola').fill('rastgele-e2e-parolasi');
  await dialog.getByRole('button', { name: 'Giriş yap ve devam et' }).click();
  await expect(page.getByText('Virman kaydedildi.')).toBeVisible();
  expect(written).toHaveLength(2);
  expect(written[1]?.anahtar).toBe(written[0]?.anahtar);
  expect(written[1]?.govde).toBe(written[0]?.govde);
});

// #320 M1 (P1): yeniden girişte ŞUBE kapsamı değişti ama kimlik aynı. Eskiden tekrar gidiyor, hemen ardından bağlam
// effect'i denemeyi ve formu "GÖNDERİLMEDİ" diye temizliyor, yanıt yutuluyordu → kullanıcı tutarı yeniden girip ikinci
// virmanı yazıyordu. Beklenen: tek tekrar (aynı anahtar), başarı bildirimi, "gönderilmedi" notu YOK.
test('#320 M1: 401 → aynı kullanıcı ŞUBESİ değişmiş girer → tek tekrar aynı anahtarla, başarı; deneme düşmez', async ({
  page,
}) => {
  const branched = {
    ...ME_REVERSE,
    subeKapsami: { tumSubeler: false, subeId: 's-9', subeAd: 'Merkez' },
  };
  const { form, retry, written } = await frozenTransferWithExpiredSession(page, branched);
  await retry.click();
  const dialog = page.getByRole('dialog', { name: 'Oturumunuz sona erdi' });
  await expect(dialog).toBeVisible();
  await dialog.getByLabel('Parola').fill('rastgele-e2e-parolasi');
  await dialog.getByRole('button', { name: 'Giriş yap ve devam et' }).click();
  await expect(page.getByText('Virman kaydedildi.')).toBeVisible();
  await page.waitForTimeout(300);
  expect(written).toHaveLength(2);
  expect(written[1]?.anahtar).toBe(written[0]?.anahtar);
  expect(written[1]?.govde).toBe(written[0]?.govde);
  await expect(page.getByText(/GÖNDERİLMEDİ/)).toHaveCount(0);
  await expect(retry).toHaveCount(0);
  await expect(form.getByRole('textbox', { name: 'Tutar' })).toBeEnabled();
});

test('tekrar öncesi 401 + yeniden girişten vazgeçildi: gönderilmez, işlem ve anahtarı korunur', async ({
  page,
}) => {
  const { form, retry, written } = await frozenTransferWithExpiredSession(page, ME_REVERSE);
  await retry.click();
  const dialog = page.getByRole('dialog', { name: 'Oturumunuz sona erdi' });
  await expect(dialog).toBeVisible();
  await page.keyboard.press('Escape');
  await expect(dialog).toHaveCount(0);
  await expect(form.getByText(/Oturumunuz kapanmış; işlem tekrar gönderilmedi/)).toBeVisible();
  await expect(retry).toBeVisible();
  await expect(form.getByRole('textbox', { name: 'Tutar' })).toBeDisabled();
  expect(written).toHaveLength(1);
});

test('tekrar öncesi 401 + BAŞKA kullanıcıyla giriş: eski deneme GÖNDERİLMEZ', async ({ page }) => {
  const other = {
    ...ME_REVERSE,
    kullanici: { ...ME_REVERSE.kullanici, id: 'baska-kullanici', kullaniciAdi: 'baska' },
  };
  const { retry, written } = await frozenTransferWithExpiredSession(page, other);
  await retry.click();
  const dialog = page.getByRole('dialog', { name: 'Oturumunuz sona erdi' });
  await expect(dialog).toBeVisible();
  await dialog.getByLabel('Parola').fill('rastgele-e2e-parolasi');
  await dialog.getByRole('button', { name: 'Giriş yap ve devam et' }).click();
  await expect(dialog).toHaveCount(0);
  await page.waitForTimeout(300);
  expect(written).toHaveLength(1);
});

for (const s of PAGES) {
  test.describe(`${s.ad}: mobil taşma (dokunmatik öykünme)`, () => {
    test.use({ isMobile: true, hasTouch: true, deviceScaleFactor: 2 });
    test(`${s.yol}: 320/390/768 px gövde yatay taşması yok`, async ({ page }) => {
      await financeHubEndpoints(page);
      for (const width of [320, 390, 768]) {
        await page.setViewportSize({ width, height: 844 });
        await page.goto(s.yol);
        await waitReady(page, s);
        expect(await measureOverflow(page), `${width}px`).toEqual({ tasma: 0, suclular: [] });
      }
    });
  });
  test(`${s.yol}: 1440 px gövde yatay taşması yok`, async ({ page }) => {
    await financeHubEndpoints(page);
    await page.setViewportSize({ width: 1440, height: 900 });
    await page.goto(s.yol);
    await waitReady(page, s);
    expect(await measureOverflow(page)).toEqual({ tasma: 0, suclular: [] });
  });
}
