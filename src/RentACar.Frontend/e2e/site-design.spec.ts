import { expect, test, type Page } from '@playwright/test';

import { collectErrors, logIn, problem, seriousViolations } from './common';
import {
  ADMIN_BEN,
  settingsEndpoints,
  siteDesign,
  siteDesignEndpoints,
  type Write,
} from './system-fakes';

/** The e2e tsconfig has no Node types; Playwright runs in Node and wants a Buffer. */
declare const Buffer: { from(data: string, encoding: 'base64'): never };

/** Website design screen: look, home page sections (text, order, visibility), images and the 409 rule. */
const NETWORK_ERROR = [/Failed to load resource: the server responded with a status of 4\d\d/];

interface SentSection {
  readonly kind: string;
  readonly visible: boolean;
  readonly title: string | null;
  readonly text: string | null;
}

const body = (w: Write | undefined) => JSON.parse(w?.govde ?? '{}') as Record<string, unknown>;
const sentSections = (w: Write | undefined) => body(w)['sections'] as readonly SentSection[];
const card = (page: Page, kind: string) => page.locator(`[data-section="${kind}"]`);
const save = (page: Page) => page.getByRole('button', { name: 'Tasarımı kaydet' }).click();

test.beforeEach(async ({ page }) => {
  await logIn(page, ADMIN_BEN);
});

async function open(page: Page) {
  await page.goto('/app/site-design');
  await expect(page.getByRole('heading', { level: 1, name: 'Site Tasarımı' })).toBeVisible();
  await expect(card(page, 'Welcome')).toBeVisible();
}

test('site design: palette follows the theme; previews carry theme, palette and colour; look is saved', async ({
  page,
}) => {
  const errors = collectErrors(page);
  const writes = await siteDesignEndpoints(page);
  await open(page);
  const themes = page.getByRole('radiogroup', { name: 'Tema' });
  const sets = page.getByRole('radiogroup', { name: 'Renk seti' });
  await expect(themes.getByRole('radio', { name: 'Ufuk' })).toBeChecked();
  await expect(sets.getByRole('radio', { name: /^Ege/ })).toBeChecked();
  await expect(page.getByRole('textbox', { name: 'Kendi ana rengim' })).toHaveValue('#0b5d6b');

  const perTheme = page.getByRole('link', { name: 'Kadran temasını önizle' });
  await expect(perTheme).toHaveAttribute('href', '//ornek.site.test/?tema=kadran&renk=%230b5d6b');
  await expect(perTheme).toHaveAttribute('target', '_blank');
  await expect(perTheme).toHaveAttribute('rel', 'noopener noreferrer');

  await themes.getByRole('radio', { name: 'Tabela' }).check();
  await expect(sets.getByRole('radio')).toHaveCount(2);
  await sets.getByRole('radio', { name: /^Havalimanı/ }).check();
  await themes.getByRole('radio', { name: 'Kadran' }).check();
  await expect(sets.getByRole('radio', { name: /^Sarı/ })).toBeChecked();
  await sets.getByRole('radio', { name: /^Kobalt/ }).check();
  await page.getByRole('button', { name: 'Temizle' }).click();

  await save(page);
  await expect.poll(() => writes.length).toBe(1);
  expect(body(writes[0])).toMatchObject({
    siteTemasi: 'kadran',
    sitePaleti: 'kobalt',
    siteVurguRengi: null,
    surum: 'd1',
  });
  expect(errors).toEqual([]);
});

test('site design: texts, order and visibility go into one save; welcome area stays fixed; axe in both themes', async ({
  page,
}) => {
  const errors = collectErrors(page);
  const writes = await siteDesignEndpoints(page);
  await open(page);
  const welcome = card(page, 'Welcome');
  const title = welcome.getByRole('textbox', { name: 'Başlık' });
  await expect(title).toHaveAttribute('placeholder', 'İzmir araç kiralama');
  await expect(welcome.getByRole('checkbox')).toHaveCount(0);
  await expect(welcome.getByRole('button', { name: /taşı$/ })).toHaveCount(0);
  await title.fill('Kıyı Rent');

  await expect(page.getByRole('button', { name: 'Duyuru bölümünü yukarı taşı' })).toBeDisabled();
  const up = page.getByRole('button', { name: 'Araçlar bölümünü yukarı taşı' });
  await up.click();
  // At the top the pressed button is disabled: the focus moves to its neighbour instead of getting lost.
  await expect(up).toBeDisabled();
  await expect(page.getByRole('button', { name: 'Araçlar bölümünü aşağı taşı' })).toBeFocused();
  await expect(page.getByText('Araçlar bölümü 2. sırada.')).toBeAttached();

  await page.getByRole('checkbox', { name: 'Google yorumları: Sitede göster' }).uncheck();
  await expect(card(page, 'About').getByRole('textbox', { name: 'Metin' })).toBeHidden();
  await card(page, 'About').getByText('Başlık ve metin').click();
  await card(page, 'About').getByRole('textbox', { name: 'Metin' }).fill('2009 yılından beri.');

  expect(await seriousViolations(page)).toEqual([]);
  await page.emulateMedia({ colorScheme: 'dark' });
  expect(await seriousViolations(page)).toEqual([]);

  await save(page);
  await expect.poll(() => writes.length).toBe(1);
  const sent = sentSections(writes[0]);
  expect(sent.map((s) => s.kind)).toEqual([
    'Welcome',
    'Fleet',
    'Announcement',
    'HowItWorks',
    'Terms',
    'About',
    'Reviews',
    'Branches',
    'Blog',
    'Faq',
    'Contact',
  ]);
  expect(sent[0]).toEqual({ kind: 'Welcome', visible: true, title: 'Kıyı Rent', text: null });
  expect(sent[5]?.text).toBe('2009 yılından beri.');
  expect(sent.filter((s) => !s.visible).map((s) => s.kind)).toEqual(['Reviews']);
  expect(errors).toEqual([]);
});

test('site design: a rejected section text opens its closed card and keeps the form', async ({
  page,
}) => {
  collectErrors(page, NETWORK_ERROR);
  const message = 'Metin en fazla 4000 karakter olabilir.';
  await siteDesignEndpoints(page, {
    put: (r) =>
      problem(r, 400, 'dogrulama', 'Doğrulama hatası.', {
        errors: { 'sections.Faq.text': [message] },
      }),
  });
  await open(page);
  await card(page, 'Welcome').getByRole('textbox', { name: 'Başlık' }).fill('Kıyı Rent');
  await save(page);
  await expect(card(page, 'Faq').getByText(message)).toBeVisible();
  await expect(card(page, 'Faq').getByRole('textbox', { name: 'Metin' })).toBeFocused();
  await expect(card(page, 'Welcome').getByRole('textbox', { name: 'Başlık' })).toHaveValue(
    'Kıyı Rent',
  );
});

test('site design: a conflict keeps the typed text, takes over the rest and saves with the new version', async ({
  page,
}) => {
  collectErrors(page, [...NETWORK_ERROR, /409/]);
  const base = siteDesign();
  let current: ReturnType<typeof siteDesign> = base;
  let n = 0;
  const writes = await siteDesignEndpoints(page, {
    current: () => current,
    put: (r) => {
      if (++n === 1) {
        current = siteDesign({
          surum: 'd2',
          siteTemasi: 'tabela',
          sections: base.sections.map((s) =>
            s.kind === 'Welcome'
              ? { ...s, title: 'Başka oturumun başlığı', text: 'Yeni alt başlık' }
              : s,
          ),
        });
        return problem(r, 409, 'cakisma', 'Kayıt siz düzenlerken değişti.');
      }
      return r.fulfill({ json: current });
    },
  });
  await open(page);
  const welcome = card(page, 'Welcome');
  await welcome.getByRole('textbox', { name: 'Başlık' }).fill('Benim başlığım');
  await save(page);
  await expect(welcome.getByText('Bu alan siz düzenlerken değişti')).toBeVisible();
  await expect(welcome.getByRole('textbox', { name: 'Başlık' })).toHaveValue('Benim başlığım');
  await expect(welcome.getByRole('textbox', { name: 'Metin' })).toHaveValue('Yeni alt başlık');
  await expect(
    page.getByRole('radiogroup', { name: 'Tema' }).getByRole('radio', { name: 'Tabela' }),
  ).toBeChecked();

  await save(page);
  await expect.poll(() => writes.length).toBe(2);
  expect(body(writes[1])).toMatchObject({ siteTemasi: 'tabela', surum: 'd2' });
  expect(sentSections(writes[1])[0]).toEqual({
    kind: 'Welcome',
    visible: true,
    title: 'Benim başlığım',
    text: 'Yeni alt başlık',
  });
});

test('site design: an image is stored as soon as it is chosen, removed only after confirmation, and does not touch the form', async ({
  page,
}) => {
  const errors = collectErrors(page);
  const writes = await siteDesignEndpoints(page);
  await open(page);
  const welcome = card(page, 'Welcome');
  await welcome.getByRole('textbox', { name: 'Başlık' }).fill('Kıyı Rent');
  const field = welcome.getByLabel(/^İlk ekran görseli/);
  await field.setInputFiles({
    name: 'buyuk.png',
    mimeType: 'image/png',
    buffer: Buffer.from('A'.repeat(12 * 1024 * 1024), 'base64'), // 9 MB
  });
  await expect(welcome.getByText('Görsel en fazla 8 MB olabilir.')).toBeVisible();
  expect(writes).toHaveLength(0);

  await field.setInputFiles({
    name: 'kapak.png',
    mimeType: 'image/png',
    buffer: Buffer.from(btoa('png'), 'base64'),
  });
  await expect(welcome.getByRole('img')).toHaveAttribute(
    'src',
    '/api/ui/v1/site-design/images/Welcome?v=101',
  );
  expect(writes[0]).toMatchObject({
    method: 'POST',
    path: '/api/ui/v1/site-design/images/Welcome',
  });

  await welcome.getByRole('button', { name: 'Görseli kaldır' }).click();
  const dialog = page.getByRole('alertdialog');
  await dialog.getByRole('button', { name: 'Vazgeç' }).click();
  expect(writes).toHaveLength(1);
  await welcome.getByRole('button', { name: 'Görseli kaldır' }).click();
  await dialog.getByRole('button', { name: 'Görseli kaldır' }).click();
  await expect(welcome.getByText('Görsel yüklü değil.')).toBeVisible();
  expect(writes[1]?.method).toBe('DELETE');
  await expect(welcome.getByRole('textbox', { name: 'Başlık' })).toHaveValue('Kıyı Rent');
  expect(errors).toEqual([]);
});

test('site design: a company without the website module sees the reason and no request goes out', async ({
  page,
}) => {
  await logIn(page, { ...ADMIN_BEN, moduller: { webSitesi: false } });
  let calls = 0;
  await page.route('**/api/ui/v1/site-design**', (r) => {
    calls++;
    return r.fulfill({ status: 404 });
  });
  await page.goto('/app/site-design');
  await expect(page.getByText('Web sitesi modülü bu firmada açık değil.')).toBeVisible();
  expect(calls).toBe(0);
});

test('site design: every design has a picture; logo and terms links open the right part of the settings', async ({
  page,
}) => {
  const errors = collectErrors(page);
  await siteDesignEndpoints(page);
  await settingsEndpoints(page);
  await open(page);
  for (const key of ['ufuk', 'tabela', 'kadran', 'otopark']) {
    const picture = page.locator(`[data-theme-key="${key}"] img`);
    await picture.scrollIntoViewIfNeeded();
    await expect
      .poll(() => picture.evaluate((i) => (i as HTMLImageElement).naturalWidth))
      .toBeGreaterThan(0);
  }
  await page.getByRole('link', { name: 'Site logosunu değiştir' }).click();
  await expect(page.getByRole('heading', { name: /^Firma logosu/ })).toBeFocused();
  await expect(page.getByRole('heading', { name: /^Firma logosu/ })).toBeInViewport();
  await expect(page.getByRole('textbox', { name: 'Kuruluş yılı' })).toHaveValue(/^(\d{4})?$/);

  await page.goto('/app/site-design');
  await page.getByRole('link', { name: 'Kiralama koşulları: İçeriği düzenle' }).click();
  await expect(page.getByRole('heading', { name: 'Web sitesi bilgileri' })).toBeFocused();
  expect(errors).toEqual([]);
});

test('site design: the preview shows unsaved texts in a new tab and saves nothing; a refusal closes the tab', async ({
  page,
}) => {
  collectErrors(page, NETWORK_ERROR);
  const writes = await siteDesignEndpoints(page);
  let refuse = false;
  let sent = '';
  await page.route('**/api/ui/v1/site-design/draft', (r) => {
    if (refuse)
      return problem(r, 400, 'dogrulama', 'Doğrulama hatası.', {
        errors: { 'sections.Welcome.title': ['Başlık en çok 120 karakter olabilir.'] },
      });
    sent = r.request().postData() ?? '';
    return r.fulfill({ json: { draft: '7d0e5c5e-6f0e-4a55-9d3c-1f1d1f1d1f1d' } });
  });
  await page
    .context()
    .route('http://ornek.site.test/**', (r) =>
      r.fulfill({ body: 'site', contentType: 'text/html' }),
    );
  await open(page);
  await card(page, 'Welcome').getByRole('textbox', { name: 'Başlık' }).fill('Kıyı Rent');
  const preview = page.getByRole('button', { name: 'Kaydetmeden önizle' });
  const [tab] = await Promise.all([page.waitForEvent('popup'), preview.click()]);
  await tab.waitForURL(
    'http://ornek.site.test/?tema=ufuk&renk=%230b5d6b&taslak=7d0e5c5e-6f0e-4a55-9d3c-1f1d1f1d1f1d',
  );
  expect(await tab.evaluate(() => window.opener)).toBeNull();
  expect(sent).toContain('Kıyı Rent');
  expect(writes).toHaveLength(0);

  refuse = true;
  const [closed] = await Promise.all([page.waitForEvent('popup'), preview.click()]);
  await expect(page.getByText('Başlık en çok 120 karakter olabilir.')).toBeVisible();
  await expect.poll(() => closed.isClosed()).toBe(true);
  await expect(card(page, 'Welcome').getByRole('textbox', { name: 'Başlık' })).toHaveValue(
    'Kıyı Rent',
  );
});
