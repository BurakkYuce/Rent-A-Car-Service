import { ChangeDetectionStrategy, Component, input } from '@angular/core';

import { uniqueId } from '@shared/form/field/field-context';
import { BaseControl, controlProviders } from '@shared/form/controls/base-control';

import type { SiteTheme } from './site-design-model';

export interface SiteThemeOption {
  readonly key: SiteTheme;
  readonly name: string;
  readonly description: string;
}

/**
 * Website design as radio cards with a picture of the real site (`public/site-themes/<key>.webp`, phone width, default
 * palette). Native radios, so the arrow keys work. Used inside `rc-alan grup`.
 */
@Component({
  selector: 'rc-site-theme-picker',
  changeDetection: ChangeDetectionStrategy.OnPush,
  providers: controlProviders(() => SiteThemePicker),
  styles: `
    .themes {
      display: grid;
      grid-template-columns: repeat(auto-fill, minmax(min(100%, 13rem), 1fr));
      gap: var(--rc-bosluk-3);
    }

    .theme {
      display: flex;
      flex-direction: column;
      gap: var(--rc-bosluk-2);
      padding: var(--rc-bosluk-2);
      border: 1px solid var(--rc-kenar);
      border-radius: var(--rc-yaricap-md);
      background-color: var(--rc-yuzey);
      cursor: pointer;

      &:has(input:checked) {
        border-color: var(--rc-vurgu);
        background-color: var(--rc-yuzey-vurgu);
      }

      &:has(input:focus-visible) {
        outline: var(--rc-odak-kalinlik) solid var(--rc-odak);
        outline-offset: var(--rc-odak-bosluk);
      }

      &:has(input:disabled) {
        color: var(--rc-metin-pasif);
        cursor: not-allowed;
      }

      > img {
        width: 100%;
        height: auto;
        aspect-ratio: 4 / 5;
        object-fit: cover;
        object-position: top;
        border-radius: var(--rc-yaricap-sm);
        background-color: var(--rc-kenar);
      }
    }

    .name {
      display: flex;
      gap: var(--rc-bosluk-2);
      align-items: center;
      font-weight: 600;

      > input {
        margin: 0;
        accent-color: var(--rc-vurgu);
      }
    }

    .description {
      color: var(--rc-metin-ikincil);
      font-size: var(--rc-yazi-xs);
    }
  `,
  template: `
    <div
      class="themes"
      role="radiogroup"
      [attr.aria-labelledby]="alan?.etiketKimligi ?? null"
      [attr.aria-label]="ariaEtiketi() ?? null"
      [attr.aria-invalid]="ariaInvalid()"
      [attr.aria-describedby]="ariaDescribedBy()"
      [attr.aria-required]="ariaRequired()"
    >
      @for (o of options(); track o.key) {
        <label class="theme" [attr.data-theme-key]="o.key">
          <img
            [src]="'site-themes/' + o.key + '.webp'"
            alt=""
            width="480"
            height="600"
            loading="lazy"
          />
          <span class="name">
            <input
              type="radio"
              [name]="name"
              [attr.id]="$first ? itemId() : null"
              [attr.aria-labelledby]="name + o.key"
              [attr.aria-describedby]="name + o.key + '-text'"
              [checked]="deger() === o.key"
              [disabled]="pasif()"
              (change)="notify(o.key)"
              (blur)="touch()"
            />
            <span [id]="name + o.key">{{ o.name }}</span>
          </span>
          <span class="description" [id]="name + o.key + '-text'">{{ o.description }}</span>
        </label>
      }
    </div>
  `,
})
export class SiteThemePicker extends BaseControl<string> {
  readonly options = input.required<readonly SiteThemeOption[]>();
  protected readonly name = uniqueId('site-theme');
}
