import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  Injector,
  afterNextRender,
  computed,
  inject,
  signal,
} from '@angular/core';
import { takeUntilDestroyed, toSignal } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule } from '@angular/forms';
import { RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';

import { toApiError } from '@core/api/api-error';
import { ApiIstemcisi } from '@core/api/api-client';
import type { Schema } from '@core/api/ui-types';
import { SERVER_ERROR } from '@core/form/server-errors';
import { pageLeaveGuard } from '@core/form/unsaved-changes';
import { ToastService } from '@core/feedback/toast-service';
import { translationFunction } from '@core/i18n/translation';
import { SessionService } from '@core/session/session-service';
import { Alan } from '@shared/form/field/field';
import { formSubmission } from '@shared/form/form-submission';
import { FormErrors } from '@shared/form/form-errors';
import { Checkbox } from '@shared/form/controls/checkbox';
import { TextArea } from '@shared/form/controls/text-area';
import { TextInput } from '@shared/form/controls/text-input';
import { Icon } from '@shared/icon/icon';

import { PageBand } from '../../../shell/page-band/page-band';
import { mergeServerValues } from '../shared/version-merge';
import { SiteColorInput } from './site-color-input';
import {
  MAX_TITLE,
  SECTION_KINDS,
  SECTION_SOURCES,
  SITE_DESIGN_ROOT,
  SITE_THEMES,
  type SectionKind,
  type SiteDesignDto,
  type SiteDesignFormValue,
  type SiteSectionDto,
  type SiteTheme,
  designBody,
  designFormValue,
  moveSection,
  paletteAfterThemeChange,
  palettesFor,
  themePreviewUrl,
} from './site-design-model';
import { SitePalettePicker } from './site-palette-picker';
import { SiteSectionImage } from './site-section-image';
import { type SiteThemeOption, SiteThemePicker } from './site-theme-picker';

const sectionForm = () =>
  new FormGroup({
    visible: new FormControl(true, { nonNullable: true }),
    title: new FormControl<string | null>(null),
    text: new FormControl<string | null>(null),
  });

/**
 * Design of the company's website (ManageUsers + website module): theme, palette, main colour and the home page sections
 * with their order, visibility and texts. One full-replacement PUT (`surum`); a 409 never clears the form, the fresh record
 * is merged into it. The preview opens the real site in a new tab with the chosen look.
 */
@Component({
  selector: 'rc-site-design-page',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    PageBand,
    ReactiveFormsModule,
    RouterLink,
    TranslocoPipe,
    Alan,
    FormErrors,
    Checkbox,
    TextArea,
    TextInput,
    Icon,
    SiteColorInput,
    SitePalettePicker,
    SiteSectionImage,
    SiteThemePicker,
  ],
  styleUrls: ['../system.scss', './site-design-page.scss'],
  templateUrl: './site-design-page.html',
})
export class SiteDesignPage {
  private readonly api = inject(ApiIstemcisi);
  private readonly toast = inject(ToastService);
  private readonly session = inject(SessionService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly injector = inject(Injector);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);
  private readonly t = translationFunction();

  protected readonly module = computed(() => this.session.ben()?.moduller.webSitesi === true);

  protected readonly form = new FormGroup({
    siteTemasi: new FormControl<string | null>(null),
    sitePaleti: new FormControl<string | null>(null),
    siteVurguRengi: new FormControl<string | null>(null),
    order: new FormControl<readonly SectionKind[]>(SECTION_KINDS, { nonNullable: true }),
    sections: new FormGroup(
      Object.fromEntries(SECTION_KINDS.map((k) => [k, sectionForm()])) as Record<
        SectionKind,
        ReturnType<typeof sectionForm>
      >,
    ),
  });
  private readonly formValue = toSignal(this.form.valueChanges, {
    initialValue: this.form.getRawValue(),
  });
  protected readonly submit = formSubmission();

  /** Last record read from the server: merge base, version, defaults and image stamps. */
  protected readonly dto = signal<SiteDesignDto | null>(null);
  protected readonly loadError = signal<string | null>(null);
  protected readonly moveMessage = signal('');
  protected readonly previewing = signal(false);
  private readonly expanded = signal<ReadonlySet<SectionKind>>(new Set(['Welcome']));

  protected readonly maxTitle = MAX_TITLE;
  protected readonly sources = SECTION_SOURCES;
  protected readonly themeKeys = SITE_THEMES;
  protected readonly themeOptions: readonly SiteThemeOption[] = SITE_THEMES.map((key) => ({
    key,
    name: this.themeName(key),
    description: this.t(`sistem.siteDesign.theme.${key}.description`),
  }));

  protected readonly order = computed(() => this.formValue().order ?? SECTION_KINDS);
  private readonly theme = computed(() => this.formValue().siteTemasi || SITE_THEMES[0]);
  /** Palettes of the chosen theme (first = default). */
  protected readonly palettes = computed(() => palettesFor(this.dto(), this.theme()));
  /** What the colour picker shows while the company has no colour of its own. */
  protected readonly paletteColor = computed(() => {
    const list = this.palettes();
    const key = this.formValue().sitePaleti;
    return (list.find((p) => p.anahtar === key) ?? list[0])?.ana ?? null;
  });
  private readonly sectionByKind = computed(
    () => new Map<string, SiteSectionDto>(this.dto()?.sections.map((s) => [s.kind, s])),
  );

  constructor() {
    pageLeaveGuard(() => this.hasUnsavedChanges());
    const { siteTemasi, sitePaleti } = this.form.controls;
    siteTemasi.valueChanges.pipe(takeUntilDestroyed(this.destroyRef)).subscribe((theme) => {
      const next = paletteAfterThemeChange(sitePaleti.value, palettesFor(this.dto(), theme));
      if (next !== sitePaleti.value) sitePaleti.setValue(next);
    });
    if (this.module()) this.load();
  }

  hasUnsavedChanges(): boolean {
    return this.form.dirty;
  }

  protected themeName(key: SiteTheme): string {
    return this.t(`sistem.siteDesign.theme.${key}.name`);
  }

  protected sectionName(kind: SectionKind): string {
    return this.t(`sistem.siteDesign.section.${kind}.name`);
  }

  protected section(kind: SectionKind): SiteSectionDto | undefined {
    return this.sectionByKind().get(kind);
  }

  /** Error of the list itself (order changed in another session, or a rejected list): it has no field of its own. */
  protected listError(): string | null {
    const { order, sections } = this.form.controls;
    const messages = (order.errors ?? sections.errors)?.[SERVER_ERROR] as string[] | undefined;
    return messages?.[0] ?? null;
  }

  protected isExpanded(kind: SectionKind): boolean {
    return this.expanded().has(kind);
  }

  protected toggled(kind: SectionKind, event: Event): void {
    this.expand([kind], (event.target as HTMLDetailsElement).open);
  }

  /** The chosen look without saving; a palette belongs to its theme, so the per-theme links leave it out. */
  protected previewUrl(host: string, key: SiteTheme): string {
    return themePreviewUrl(host, key, null, this.formValue().siteVurguRengi);
  }

  /** Opens the site with the form as it stands: the texts wait on the server as a draft, the live site does not change. */
  protected previewUnsaved(host: string): void {
    // The tab opens inside the click; opened after the answer, the browser would block it.
    const tab = window.open('about:blank', '_blank');
    if (!tab) {
      this.toast.hata(this.t('sistem.siteDesign.preview.blocked'));
      return;
    }
    tab.opener = null;
    const value = this.form.getRawValue() as SiteDesignFormValue;
    this.previewing.set(true);
    this.api
      .post<Schema<'SiteDesignDraftDto'>>(`${SITE_DESIGN_ROOT}/draft`, designBody(value, null))
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: ({ draft }) => {
          this.previewing.set(false);
          tab.location.href = themePreviewUrl(
            host,
            this.theme(),
            value.sitePaleti,
            value.siteVurguRengi,
            draft,
          );
        },
        error: (e: unknown) => {
          this.previewing.set(false);
          tab.close();
          const failure = toApiError(e);
          this.toast.hata(Object.values(failure.alanlar ?? {})[0]?.[0] ?? failure.detay);
        },
      });
  }

  protected move(kind: SectionKind, step: -1 | 1, event: Event): void {
    const control = this.form.controls.order;
    const next = moveSection(control.value, kind, step);
    if (next === control.value) return;
    control.setValue(next);
    control.markAsDirty();
    this.moveMessage.set(
      this.t('sistem.siteDesign.moved', {
        ad: this.sectionName(kind),
        sira: next.indexOf(kind) + 1,
      }),
    );
    // Moving the row in the DOM drops the focus; at either end the pressed button is disabled, so its neighbour gets it.
    const button = event.currentTarget as HTMLButtonElement;
    afterNextRender(
      () => {
        const row = button.closest('li');
        (button.disabled ? row?.querySelector<HTMLElement>('.move:enabled') : button)?.focus();
      },
      { injector: this.injector },
    );
  }

  protected save(): void {
    const body = designBody(this.form.getRawValue() as SiteDesignFormValue, this.dto()?.surum);
    this.submit.gonder(
      this.form,
      (key) => this.api.put<SiteDesignDto>(SITE_DESIGN_ROOT, body, { islemAnahtari: key }),
      {
        gecersiz: () => this.showFirstInvalid(),
        basarili: (dto) => {
          // Typed while the request was running: keep it and only take over the untouched fields and the version.
          if (this.form.pristine) this.apply(dto);
          else this.merge(dto);
          this.toast.basari(this.t('sistem.siteDesign.saved'));
        },
        hata: (h) => {
          if (h.kod === 'cakisma') this.mergeLatest();
        },
      },
    );
  }

  protected imageChanged(kind: SectionKind, imageVersion: string | null): void {
    this.dto.update(
      (d) =>
        d && {
          ...d,
          sections: d.sections.map((s) => (s.kind === kind ? { ...s, imageVersion } : s)),
        },
    );
  }

  protected load(): void {
    this.loadError.set(null);
    this.api
      .get<SiteDesignDto>(SITE_DESIGN_ROOT)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({
        next: (dto) => this.apply(dto),
        error: (e: unknown) => this.loadError.set(toApiError(e).detay),
      });
  }

  private apply(dto: SiteDesignDto): void {
    this.dto.set(dto);
    this.form.reset(designFormValue(dto));
  }

  private mergeLatest(): void {
    this.api
      .get<SiteDesignDto>(SITE_DESIGN_ROOT)
      .pipe(takeUntilDestroyed(this.destroyRef))
      .subscribe({ next: (fresh) => this.merge(fresh), error: () => undefined });
  }

  private merge(dto: SiteDesignDto): void {
    const base = this.dto();
    const message = this.t('form.tanim.cakismaAlan');
    const { sections: freshSections, ...fresh } = designFormValue(dto);
    const known = base && designFormValue(base);
    mergeServerValues(this.form, known && { ...known }, fresh, message);
    for (const kind of SECTION_KINDS) {
      mergeServerValues(
        this.form.controls.sections.controls[kind],
        known && { ...known.sections[kind] },
        { ...freshSections[kind] },
        message,
      );
    }
    this.dto.set(dto);
    this.form.updateValueAndValidity({ onlySelf: true });
  }

  private expand(kinds: readonly SectionKind[], open: boolean): void {
    this.expanded.update((old) => {
      const next = new Set(old);
      for (const kind of kinds) {
        if (open) next.add(kind);
        else next.delete(kind);
      }
      return next;
    });
  }

  private showFirstInvalid(): void {
    const sections = this.form.controls.sections.controls;
    this.expand(
      SECTION_KINDS.filter((k) => sections[k].invalid),
      true,
    );
    afterNextRender(
      () => this.host.nativeElement.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus(),
      { injector: this.injector },
    );
  }
}
