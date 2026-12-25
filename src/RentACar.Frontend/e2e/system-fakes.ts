import type { Page, Route } from '@playwright/test';

import { BEN, kaydet, type KayitliIstek } from './common';

/** F11.2b sistem/web ekranlarının sahte `/api/ui/v1` uçları (yanıt biçimleri OpenAPI DTO'larıyla birebir). */
export const ADMIN_BEN = {
  ...BEN,
  izinler: [...BEN.izinler, 'ManageUsers'],
  moduller: { webSitesi: true },
};

export interface Write extends KayitliIstek {
  readonly method: string;
  readonly path: string;
}

export function record(route: Route): Write {
  const req = route.request();
  return { ...kaydet(req), method: req.method(), path: new URL(req.url()).pathname };
}

export const settings = (extra: Record<string, unknown> = {}) => ({
  firmaUnvan: 'Örnek Otomotiv A.Ş.',
  firmaVergiDairesi: null,
  firmaVergiNo: null,
  firmaAdres: null,
  firmaTel: '0212 000 00 00',
  firmaEmail: 'info@ornek.test',
  firmaMobilTel: null,
  firmaMarka: 'Örnek',
  firmaIl: 'İstanbul',
  firmaIlce: 'Şişli',
  eFaturaKullanici: null,
  eFaturaSifreTanimli: false,
  eFaturaEntegrator: null,
  eFaturaGondericiEtiket: null,
  eFaturaPostaKutusuEtiket: null,
  eFaturaCanliOrtam: false,
  eFaturaSenaryo: null,
  eFaturaBagli: false,
  eFaturaDurumMesaji: 'e-Fatura gönderilmedi: entegratör bağlı değil (entegratör seçilmedi).',
  eFaturaEntegratorSecenekleri: [],
  smsBaslik: null,
  smsApiKeyTanimli: false,
  posMerchantId: null,
  posApiKeyTanimli: false,
  logoUrl: null,
  logoVar: false,
  varsayilanDoviz: 'TRY',
  varsayilanKdvOrani: 0.2,
  varsayilanGrupId: null,
  varsayilanFiyatTuru: null,
  varsayilanYakitSeviyesi: null,
  dropMesafeYokIseSifir: null,
  saatFarkiToleransDk: null,
  iadeIslemSaatSiniri: null,
  kurElleGirisKilitli: false,
  renkGecikenler: null,
  renkBugunDonecekler: null,
  renkBugunCikacaklar: null,
  renkOpsiyonlu: null,
  renkLimitBakiye: null,
  renkAlacakli: null,
  renkRezAtananPlaka: null,
  renkKiralanmayan: null,
  donemselFaturalamaJob: false,
  donemselOtomatikTahsilat: false,
  minKiraGun: null,
  maxKiraGun: null,
  rezOnayZorunlu: null,
  smtpHost: 'mail.ornek.test',
  smtpPort: 587,
  smtpKullanici: 'rez@ornek.test',
  smtpSifreTanimli: true,
  smtpSsl: true,
  smtpGonderenAdres: null,
  smtpGonderenAd: null,
  faturaSeriKodu: 'RNT',
  eFaturaSeriKodu: null,
  eArsivSeriKodu: null,
  whatsAppNumarasi: null,
  whatsAppGunlukOzet: false,
  webSitesiAcik: true,
  webSitesiAdresi: 'ornek.site.test',
  domainler: [
    {
      host: 'kirala.ornek.test',
      tur: 'Custom',
      durum: 'PendingVerification',
      dogrulamaKaydi: '_racar-verify.kirala.ornek.test',
      dogrulamaDegeri: 'racar-0123456789abcdef',
    },
  ],
  twilioTanimli: false,
  whatsAppGonderimleri: [],
  surum: 'v1',
  ...extra,
});

type Handler = (route: Route, w: Write) => Promise<void> | void;

/** `/ayarlar` GET + PUT (+ alt uçlar). `put` verilmezse PUT gövdeyi kaydeder ve güncel ayarı döner. */
export async function settingsEndpoints(
  page: Page,
  opts: { current?: () => unknown; put?: Handler; post?: Handler } = {},
): Promise<Write[]> {
  const writes: Write[] = [];
  await page.route('**/api/ui/v1/arac-gruplari?*', (r) =>
    r.fulfill({ json: { kayitlar: [], toplam: 0, sayfaNo: 1, boyut: 200 } }),
  );
  await page.route(
    (u) => u.pathname.startsWith('/api/ui/v1/ayarlar'),
    async (r) => {
      const req = r.request();
      if (req.method() === 'GET') return r.fulfill({ json: opts.current?.() ?? settings() });
      const w = record(r);
      writes.push(w);
      if (req.method() === 'PUT' && opts.put) return opts.put(r, w);
      if (req.method() === 'POST' && opts.post) return opts.post(r, w);
      return r.fulfill({ json: opts.current?.() ?? settings() });
    },
  );
  return writes;
}

export const USER_ADMIN = '6f1c2c8e-0000-4000-8000-0000000000a1';
export const USER_OP = '6f1c2c8e-0000-4000-8000-0000000000b2';

export const users = () => [
  {
    // Oturumdaki kullanıcının kendisi (BEN.kullanici): kendi satırında parola sıfırlama yok (M1).
    id: BEN.kullanici.id,
    kullaniciAdi: 'ayse',
    gorunenAd: 'Ayşe Yılmaz',
    rol: 'Yonetici',
    aktif: true,
    atanmisSube: null,
    istisnalar: [],
    etkinIzinler: ['ManageUsers'],
  },
  {
    id: USER_ADMIN,
    kullaniciAdi: 'patron',
    gorunenAd: 'Patron',
    rol: 'Admin',
    aktif: true,
    atanmisSube: null,
    istisnalar: [],
    etkinIzinler: ['ManageUsers'],
  },
  {
    id: USER_OP,
    kullaniciAdi: 'operator1',
    gorunenAd: 'Operatör Bir',
    rol: 'Operator',
    aktif: true,
    atanmisSube: 'Merkez',
    istisnalar: [
      { izin: 'FinanceWrite', ver: true, tanimlayan: 'patron', tarihUtc: '2026-09-01T09:00:00Z' },
    ],
    etkinIzinler: ['OperationsWrite', 'FinanceWrite'],
  },
];

export async function usersEndpoints(page: Page): Promise<Write[]> {
  const writes: Write[] = [];
  await page.route('**/api/ui/v1/subeler', (r) =>
    r.fulfill({
      json: [
        { id: 'b1', ad: 'Merkez', aktif: true },
        { id: 'b2', ad: 'Eski Şube', aktif: false },
      ],
    }),
  );
  await page.route(
    (u) => u.pathname.startsWith('/api/ui/v1/kullanicilar'),
    (r) => {
      if (r.request().method() === 'GET') return r.fulfill({ json: users() });
      writes.push(record(r));
      return r.request().method() === 'DELETE'
        ? r.fulfill({ status: 204 })
        : r.fulfill({ status: 200, json: users()[1] });
    },
  );
  return writes;
}

const siteSection = (kind: string, extra: Record<string, unknown> = {}) => ({
  kind,
  visible: true,
  title: null,
  text: null,
  defaultTitle: null,
  defaultText: null,
  maxText: 4000,
  allowsImage: false,
  imageVersion: null,
  ...extra,
});

export const siteDesign = (extra: Record<string, unknown> = {}) => ({
  siteVurguRengi: '#0b5d6b',
  siteTemasi: null,
  sitePaleti: null,
  sitePaletSecenekleri: [
    {
      tema: 'ufuk',
      paletler: [
        {
          anahtar: 'ege',
          ad: 'Ege',
          zemin: '#f4fafc',
          murekkep: '#10303c',
          ana: '#14718f',
          vurgu: '#f3ab24',
          geceZemin: '#0c1c26',
        },
      ],
    },
    {
      tema: 'tabela',
      paletler: [
        {
          anahtar: 'otoyol',
          ad: 'Otoyol',
          zemin: '#eaf3f8',
          murekkep: '#14212a',
          ana: '#00703c',
          vurgu: '#f7c600',
          geceZemin: '#0d1418',
        },
        {
          anahtar: 'havalimani',
          ad: 'Havalimanı',
          zemin: '#f4f2ee',
          murekkep: '#271c14',
          ana: '#6f4320',
          vurgu: '#e0a526',
          geceZemin: '#15110d',
        },
      ],
    },
    {
      tema: 'kadran',
      paletler: [
        {
          anahtar: 'sari',
          ad: 'Sarı',
          zemin: '#4a0f1c',
          murekkep: '#f8ebe7',
          ana: '#f2cfc6',
          vurgu: null,
          geceZemin: '#330a13',
        },
        {
          anahtar: 'kobalt',
          ad: 'Kobalt',
          zemin: '#0d3b47',
          murekkep: '#e9f4f6',
          ana: '#cfe9f0',
          vurgu: null,
          geceZemin: '#082831',
        },
      ],
    },
    {
      tema: 'otopark',
      paletler: [
        {
          anahtar: 'mavi',
          ad: 'Mavi',
          zemin: '#f0f2f4',
          murekkep: '#14181d',
          ana: '#1747d1',
          vurgu: '#ffd23f',
          geceZemin: '#101318',
        },
      ],
    },
  ],
  sections: [
    siteSection('Welcome', {
      maxText: 300,
      allowsImage: true,
      defaultTitle: 'İzmir araç kiralama',
    }),
    siteSection('Announcement'),
    siteSection('Fleet', { defaultTitle: 'Araçlarımız' }),
    siteSection('HowItWorks', { defaultTitle: 'Nasıl çalışır' }),
    siteSection('Terms', { defaultTitle: 'Kiralamadan önce' }),
    siteSection('About', { allowsImage: true, defaultTitle: 'Hakkımızda' }),
    siteSection('Reviews'),
    siteSection('Branches', { defaultTitle: 'Şubelerimiz' }),
    siteSection('Blog', { defaultTitle: 'Blog' }),
    siteSection('Faq', { defaultTitle: 'Sık sorulan sorular' }),
    siteSection('Contact'),
  ],
  webSitesiAdresi: 'ornek.site.test',
  surum: 'd1',
  ...extra,
});

/** `/site-design` GET, PUT and the image endpoints; without `put` a write is recorded and the current design returned. */
export async function siteDesignEndpoints(
  page: Page,
  opts: { current?: () => unknown; put?: Handler } = {},
): Promise<Write[]> {
  const writes: Write[] = [];
  await page.route(
    (u) => u.pathname.startsWith('/api/ui/v1/site-design'),
    async (r) => {
      const req = r.request();
      const image = new URL(req.url()).pathname.includes('/images/');
      if (req.method() === 'GET') {
        return image
          ? r.fulfill({ contentType: 'image/svg+xml', body: SITE_IMAGE })
          : r.fulfill({ json: opts.current?.() ?? siteDesign() });
      }
      const w = record(r);
      writes.push(w);
      if (image) {
        return req.method() === 'POST'
          ? r.fulfill({ json: { imageVersion: '101' } })
          : r.fulfill({ status: 204 });
      }
      return opts.put ? opts.put(r, w) : r.fulfill({ json: opts.current?.() ?? siteDesign() });
    },
  );
  return writes;
}

const SITE_IMAGE = '<svg xmlns="http://www.w3.org/2000/svg" width="4" height="3"/>';
