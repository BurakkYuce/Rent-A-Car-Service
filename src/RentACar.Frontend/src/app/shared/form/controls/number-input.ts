import {
  ChangeDetectionStrategy,
  Component,
  booleanAttribute,
  input,
  numberAttribute,
  signal,
} from '@angular/core';
import { invariantDecimal, formatDecimal, parseDecimal } from '@core/form/decimal';
import { ParsingControl, controlProviders } from './base-control';

/**
 * Sayı girdisi (adet, km, gün). Türkçe yazım (`1.234`, `12,5`); değer `number`. Para İÇİN DEĞİL —
 * tutar `rc-para-girdisi` ile. Fazla kesir hanesi yuvarlanmaz, reddedilir (`sayiGecersiz`).
 */
@Component({
  selector: 'rc-sayi-girdisi',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: controlProviders(() => NumberInput, { dogrulayici: true }),
  template: `
    <input
      class="rc-girdi rc-girdi--sayi"
      autocomplete="off"
      [attr.inputmode]="kesir() > 0 ? 'decimal' : 'numeric'"
      [id]="itemId()"
      [value]="metin()"
      [disabled]="pasif()"
      [attr.placeholder]="yerTutucu() || null"
      [attr.aria-label]="ariaEtiketi() ?? null"
      [attr.aria-invalid]="ariaInvalid()"
      [attr.aria-describedby]="ariaDescribedBy()"
      [attr.aria-required]="ariaRequired()"
      (input)="written($event)"
      (blur)="released()"
    />
  `,
})
export class NumberInput extends ParsingControl<number> {
  readonly kesir = input(0, { transform: numberAttribute });
  readonly negatif = input(false, { transform: booleanAttribute });
  readonly yerTutucu = input('');
  /** A year is not a quantity: `2008`, not `2.008`. */
  readonly gruplamasiz = input(false, { transform: booleanAttribute });

  protected readonly metin = signal('');

  protected override writtenExternally(value: number | null): void {
    this.metin.set(this.bicimle(value));
    this.setError(null);
  }

  protected written(evt: Event): void {
    const written = (evt.target as HTMLInputElement).value;
    this.metin.set(written);
    const option = { kesir: this.kesir(), fazlaHane: 'reddet' } as const;
    const resolution = parseDecimal(written, { ...option, negatif: this.negatif() });
    if (!resolution.gecerli && !this.negatif()) {
      // Kabul testi: "-1" anlaşılır bir sayıdır, yalnız negatif olamaz → "En az 0 olmalı." ("Geçerli bir sayı girin"
      // yanıltıcıydı). Değer yine YAZILMAZ (negatif izinsiz alana negatif gitmez).
      const asNegative = parseDecimal(written, { ...option, negatif: true });
      if (asNegative.gecerli && asNegative.deger !== null && Number(asNegative.deger) < 0) {
        this.setError({ sayiNegatif: true });
        this.notify(null);
        return;
      }
    }
    this.setError(resolution.gecerli ? null : { sayiGecersiz: true });
    this.notify(resolution.gecerli && resolution.deger !== null ? Number(resolution.deger) : null);
  }

  protected released(): void {
    if (this.parseError() === null) this.metin.set(this.bicimle(this.deger()));
    this.touch();
  }

  private bicimle(value: number | null): string {
    const canonical = invariantDecimal(value, { kesir: this.kesir() });
    // Tam sayıda gereksiz ",0" yok; kesirliyse hane sayısı kadar.
    const text = formatDecimal(canonical, this.kesir());
    return this.gruplamasiz() ? text.replaceAll('.', '') : text;
  }
}
