import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  ElementRef,
  computed,
  inject,
  input,
  output,
  signal,
  viewChild,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { TranslocoPipe } from '@jsverse/transloco';
import type { Observable } from 'rxjs';

import { toApiError } from '@core/api/api-error';
import { ApiIstemcisi } from '@core/api/api-client';
import type { Schema } from '@core/api/ui-types';
import { ConfirmService } from '@core/feedback/confirm-service';
import { ToastService } from '@core/feedback/toast-service';
import { translationFunction } from '@core/i18n/translation';

import { MAX_IMAGE_BYTES, SITE_DESIGN_ROOT, type SectionKind } from './site-design-model';

/**
 * Image of one section. Stored as soon as it is chosen, outside the design form, and leaves the design version alone.
 * There is no separate upload button: saving the design with a chosen but not uploaded file would lose it silently.
 */
@Component({
  selector: 'rc-site-section-image',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [TranslocoPipe],
  styleUrl: '../system.scss',
  template: `
    <div class="kutu">
      @if (version()) {
        <img
          class="gorsel kucuk-foto"
          [src]="src()"
          [alt]="'sistem.siteDesign.image.current' | transloco: { ad: name() }"
        />
      } @else {
        <p class="bos">{{ 'sistem.siteDesign.image.none' | transloco }}</p>
      }
      <div class="eylemler">
        <div class="dosya">
          <label [for]="fieldId()">{{
            'sistem.siteDesign.image.file' | transloco: { ad: name() }
          }}</label>
          <input
            #file
            type="file"
            accept="image/png,image/jpeg,image/webp"
            [id]="fieldId()"
            [disabled]="busy()"
            (change)="upload()"
            [attr.aria-invalid]="error() ? 'true' : null"
            [attr.aria-describedby]="error() ? fieldId() + '-error' : null"
          />
        </div>
        @if (version()) {
          <button
            type="button"
            class="rc-dugme rc-dugme--hayalet"
            [disabled]="busy()"
            (click)="remove()"
          >
            {{ 'sistem.siteDesign.image.remove' | transloco }}
          </button>
        }
      </div>
      @if (error(); as message) {
        <span [id]="fieldId() + '-error'" class="hata" role="alert">{{ message }}</span>
      }
      <p class="not">{{ 'sistem.siteDesign.image.immediate' | transloco }}</p>
    </div>
  `,
})
export class SiteSectionImage {
  readonly kind = input.required<SectionKind>();
  readonly name = input.required<string>();
  /** Stamp of the stored image; null = no image. */
  readonly version = input.required<string | null>();
  readonly changed = output<string | null>();

  private readonly api = inject(ApiIstemcisi);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly destroyRef = inject(DestroyRef);
  private readonly t = translationFunction();
  private readonly file = viewChild.required<ElementRef<HTMLInputElement>>('file');

  protected readonly busy = signal(false);
  protected readonly error = signal<string | null>(null);
  protected readonly fieldId = computed(() => `site-image-${this.kind()}`);
  private readonly url = computed(() => `${SITE_DESIGN_ROOT}/images/${this.kind()}` as const);
  protected readonly src = computed(() => `${this.url()}?v=${this.version()}`);

  protected upload(): void {
    const field = this.file().nativeElement;
    const file = field.files?.[0];
    if (!file) return;
    field.value = ''; // the same file can be chosen again after an error
    if (file.size > MAX_IMAGE_BYTES) {
      this.error.set(this.t('sistem.siteDesign.image.tooLarge'));
      return;
    }
    const body = new FormData();
    body.append('dosya', file, file.name);
    this.run(this.api.post<Schema<'SiteSectionImageDto'>>(this.url(), body), (r) => {
      this.changed.emit(r.imageVersion ?? null);
      this.toast.basari(this.t('sistem.siteDesign.image.uploaded'));
    });
  }

  protected async remove(): Promise<void> {
    const yes = await this.confirm.ask({
      baslik: this.t('sistem.siteDesign.image.removeTitle'),
      mesaj: this.t('sistem.siteDesign.image.removeMessage'),
      onayEtiketi: this.t('sistem.siteDesign.image.remove'),
      tehlikeli: true,
    });
    if (!yes) return;
    this.run(this.api.delete(this.url()), () => {
      this.changed.emit(null);
      this.toast.basari(this.t('sistem.siteDesign.image.removed'));
    });
  }

  private run<T>(action: Observable<T>, done: (result: T) => void): void {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set(null);
    action.pipe(takeUntilDestroyed(this.destroyRef)).subscribe({
      next: (result) => {
        this.busy.set(false);
        done(result);
      },
      error: (e: unknown) => {
        this.busy.set(false);
        const failure = toApiError(e);
        this.error.set(failure.alanlar?.['dosya']?.[0] ?? failure.detay);
      },
    });
  }
}
