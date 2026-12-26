import type { Schema } from '@core/api/ui-types';
import { trSearchKey } from '@core/text/tr-normalize';

export type SiteDesignDto = Schema<'SiteDesignDto'>;
export type SiteDesignRequest = Schema<'SiteDesignRequest'>;
export type SiteSectionDto = Schema<'SiteSectionDto'>;
export type SitePaletteOption = Schema<'SitePaletteOptionDto'>;

export const SITE_DESIGN_ROOT = '/api/ui/v1/site-design' as const;
/** `SiteDesignService.MaxImageBytes` (the server decides). */
export const MAX_IMAGE_BYTES = 8 * 1024 * 1024;
/** `SiteSectionCatalog.MaxTitle`. */
export const MAX_TITLE = 120;

/** `SiteSectionKind`: fixed list in default order; Welcome is always first and visible. */
export const SECTION_KINDS = [
  'Welcome',
  'Announcement',
  'Fleet',
  'HowItWorks',
  'Terms',
  'About',
  'Reviews',
  'Branches',
  'Blog',
  'Faq',
  'Contact',
] as const;
export type SectionKind = (typeof SECTION_KINDS)[number];

/** Screen (and section of it) where the data is entered; sections made of text only have none. */
export const SECTION_SOURCES: Readonly<
  Partial<Record<SectionKind, { readonly route: string; readonly fragment?: string }>>
> = {
  Fleet: { route: '/web-sitesi' },
  Terms: { route: '/ayarlar', fragment: 'ayar-site-bilgi' },
  Reviews: { route: '/ayarlar', fragment: 'ayar-site-bilgi' },
  Branches: { route: '/subeler' },
  Blog: { route: '/blog-yonetim' },
  Faq: { route: '/site-icerik' },
  Contact: { route: '/ayarlar', fragment: 'ayar-firma' },
};

/**
 * Website themes (`SiteThemeKeys.All`; the server stores only these). Empty = the default, which is the first one; the form
 * has no empty option, so a stored null is shown as the default theme.
 */
export const SITE_THEMES = ['ufuk', 'tabela', 'kadran', 'otopark'] as const;
export type SiteTheme = (typeof SITE_THEMES)[number];

/** Exactly `#rrggbb`, as on the server and the site; the site preview ignores anything else. */
const HEX_COLOR = /^#[0-9a-fA-F]{6}$/;

export function isHexColor(value: unknown): value is string {
  return typeof value === 'string' && HEX_COLOR.test(value);
}

/** Old key to new key (`SiteThemeKeys.LegacyAliases`; the server normalises the same way). */
const LEGACY_SITE_THEMES: Readonly<Partial<Record<string, SiteTheme>>> = {
  anahtar: 'ufuk',
  pazar: 'ufuk',
  tarife: 'ufuk',
  kiyas: 'tabela',
  rota: 'tabela',
  kontuar: 'tabela',
  paket: 'kadran',
  vitrin: 'kadran',
};

/** Stored theme to radio value: empty = default, old key = its new one. An unknown value is kept as it is. */
export function siteThemeFormValue(value: string | null | undefined): string {
  if (!value) return SITE_THEMES[0];
  // Keys are ASCII, but Turkish lower-casing turns "VITRIN" into a dotless i; the search key folds it back.
  const key = trSearchKey(value);
  if ((SITE_THEMES as readonly string[]).includes(key)) return key;
  return LEGACY_SITE_THEMES[key] ?? value;
}

/** Palettes of a theme (first = default). Empty theme = default theme; no catalogue yet = empty list. */
export function palettesFor(
  dto: SiteDesignDto | null,
  theme: string | null | undefined,
): readonly SitePaletteOption[] {
  const key = theme || SITE_THEMES[0];
  return dto?.sitePaletSecenekleri.find((t) => t.tema === key)?.paletler ?? [];
}

/**
 * Palette after a theme change: kept when the new theme has it, otherwise cleared (`null` = the theme's default), because
 * the server rejects a palette of another theme. Left alone while the catalogue is not loaded.
 */
export function paletteAfterThemeChange(
  current: string | null,
  palettes: readonly SitePaletteOption[],
): string | null {
  if (!current) return null;
  if (palettes.length === 0) return current;
  return palettes.some((p) => p.anahtar === current) ? current : null;
}

/**
 * Preview address on the company's own site: `?tema=`, `&palet=` when chosen, `&renk=` when valid and `&taslak=` for the
 * unsaved texts. Not stored and closed
 * to search engines. Protocol-relative, because the ERP and the site share the scheme and lint forbids absolute addresses.
 */
export function themePreviewUrl(
  host: string,
  theme: string,
  palette?: string | null,
  color?: unknown,
  draft?: string,
): string {
  let url = `//${host}/?tema=${encodeURIComponent(theme)}`;
  if (palette) url += `&palet=${encodeURIComponent(palette)}`;
  if (isHexColor(color)) url += `&renk=${encodeURIComponent(color)}`;
  if (draft) url += `&taslak=${encodeURIComponent(draft)}`;
  return url;
}

export interface SectionFormValue {
  readonly visible: boolean;
  readonly title: string | null;
  readonly text: string | null;
}

export interface SiteDesignFormValue {
  readonly siteTemasi: string | null;
  readonly sitePaleti: string | null;
  readonly siteVurguRengi: string | null;
  readonly order: readonly SectionKind[];
  readonly sections: Readonly<Record<SectionKind, SectionFormValue>>;
}

export function designFormValue(dto: SiteDesignDto): SiteDesignFormValue {
  return {
    siteTemasi: siteThemeFormValue(dto.siteTemasi),
    sitePaleti: dto.sitePaleti ?? null,
    siteVurguRengi: dto.siteVurguRengi ?? null,
    order: dto.sections.map((s) => s.kind as SectionKind),
    sections: Object.fromEntries(
      dto.sections.map((s) => [
        s.kind,
        { visible: s.visible, title: s.title ?? null, text: s.text ?? null },
      ]),
    ) as Record<SectionKind, SectionFormValue>,
  };
}

/** Form value to the full PUT body: every section once, in the chosen order. */
export function designBody(
  value: SiteDesignFormValue,
  version: string | null | undefined,
): SiteDesignRequest {
  return {
    siteTemasi: value.siteTemasi,
    sitePaleti: value.sitePaleti,
    siteVurguRengi: value.siteVurguRengi,
    sections: value.order.map((kind) => ({ kind, ...value.sections[kind] })),
    surum: version ?? null,
  };
}

/** Moves a section by one place. Welcome stays first; a move past either end returns the same list. */
export function moveSection(
  order: readonly SectionKind[],
  kind: SectionKind,
  step: -1 | 1,
): readonly SectionKind[] {
  const from = order.indexOf(kind);
  const to = from + step;
  if (from < 1 || to < 1 || to >= order.length) return order;
  const next = [...order];
  next.splice(from, 1);
  next.splice(to, 0, kind);
  return next;
}
