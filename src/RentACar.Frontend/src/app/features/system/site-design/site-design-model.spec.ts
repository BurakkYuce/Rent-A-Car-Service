import {
  SECTION_KINDS,
  SITE_THEMES,
  type SiteDesignDto,
  designBody,
  designFormValue,
  isHexColor,
  moveSection,
  paletteAfterThemeChange,
  palettesFor,
  siteThemeFormValue,
  themePreviewUrl,
} from './site-design-model';

const palette = (key: string) => ({
  anahtar: key,
  ad: key,
  zemin: '#ffffff',
  murekkep: '#000000',
  ana: '#0b5d6b',
  vurgu: null,
  geceZemin: '#111111',
});

const section = (kind: string, extra: object = {}) => ({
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

/** Hand-built response: three sections are enough, in an order the company chose. */
const DTO = {
  siteTemasi: null,
  sitePaleti: null,
  siteVurguRengi: null,
  sitePaletSecenekleri: [
    { tema: 'ufuk', paletler: [palette('ege')] },
    { tema: 'tabela', paletler: [palette('otoyol')] },
    { tema: 'salon', paletler: [palette('bordo'), palette('petrol')] },
  ],
  sections: [
    section('Welcome', { title: 'Kıyı Rent' }),
    section('Faq', { visible: false }),
    section('Fleet'),
  ],
  webSitesiAdresi: null,
  surum: 'v7',
} as SiteDesignDto;

describe('site design model', () => {
  it('shows the default theme when nothing is stored and the stored one otherwise', () => {
    expect(SITE_THEMES).toEqual(['ufuk', 'tabela', 'salon', 'otopark']);
    expect(designFormValue(DTO).siteTemasi).toBe('ufuk');
    expect(designFormValue({ ...DTO, siteTemasi: 'tabela' }).siteTemasi).toBe('tabela');
  });

  it('maps an old theme key to its new one and never invents a theme', () => {
    expect(siteThemeFormValue('')).toBe('ufuk');
    for (const old of ['anahtar', 'pazar', 'tarife']) expect(siteThemeFormValue(old)).toBe('ufuk');
    for (const old of ['kiyas', 'rota', ' Kontuar '])
      expect(siteThemeFormValue(old)).toBe('tabela');
    // Turkish lower-casing gives VITRIN a dotless i.
    for (const old of ['paket', 'VITRIN']) expect(siteThemeFormValue(old)).toBe('salon');
    expect(siteThemeFormValue('mavi')).toBe('mavi');
  });

  it('lists the palettes of the theme and drops a palette the new theme does not have', () => {
    expect(palettesFor(DTO, 'salon').map((p) => p.anahtar)).toEqual(['bordo', 'petrol']);
    expect(palettesFor(DTO, null).map((p) => p.anahtar)).toEqual(['ege']);
    expect(palettesFor(null, 'salon')).toEqual([]);

    const salon = palettesFor(DTO, 'salon');
    expect(paletteAfterThemeChange('petrol', salon)).toBe('petrol');
    expect(paletteAfterThemeChange('mavi', salon)).toBeNull();
    expect(paletteAfterThemeChange(null, salon)).toBeNull();
    expect(paletteAfterThemeChange('mavi', [])).toBe('mavi');
  });

  it('puts theme, palette and only a valid colour into the preview address', () => {
    expect(themePreviewUrl('kiyi.site.test', 'salon')).toBe('//kiyi.site.test/?tema=salon');
    expect(themePreviewUrl('kiyi.site.test', 'salon', 'petrol', '#C0392B')).toBe(
      '//kiyi.site.test/?tema=salon&palet=petrol&renk=%23C0392B',
    );
    expect(themePreviewUrl('kiyi.site.test', 'salon', null, 'kirmizi')).toBe(
      '//kiyi.site.test/?tema=salon',
    );
    expect(isHexColor('#0b5d6b')).toBe(true);
    for (const bad of ['0b5d6b', '#0b5d6', '#0b5d6bb', '#0b5d6g', null, 7]) {
      expect(isHexColor(bad)).toBe(false);
    }
  });

  it('sends the sections in the chosen order with the version that was read', () => {
    const value = designFormValue(DTO);
    expect(value.order).toEqual(['Welcome', 'Faq', 'Fleet']);
    const body = designBody({ ...value, order: ['Welcome', 'Fleet', 'Faq'] }, 'v7');
    expect(body).toEqual({
      siteTemasi: 'ufuk',
      sitePaleti: null,
      siteVurguRengi: null,
      sections: [
        { kind: 'Welcome', visible: true, title: 'Kıyı Rent', text: null },
        { kind: 'Fleet', visible: true, title: null, text: null },
        { kind: 'Faq', visible: false, title: null, text: null },
      ],
      surum: 'v7',
    });
  });

  it('moves a section one place and keeps the welcome area first', () => {
    expect(SECTION_KINDS[0]).toBe('Welcome');
    const order = ['Welcome', 'Fleet', 'Faq'] as const;
    expect(moveSection(order, 'Faq', -1)).toEqual(['Welcome', 'Faq', 'Fleet']);
    expect(moveSection(order, 'Fleet', 1)).toEqual(['Welcome', 'Faq', 'Fleet']);
    expect(moveSection(order, 'Fleet', -1)).toBe(order);
    expect(moveSection(order, 'Faq', 1)).toBe(order);
    expect(moveSection(order, 'Welcome', 1)).toBe(order);
  });
});
