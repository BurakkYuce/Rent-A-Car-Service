import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { TranslocoPipe } from '@jsverse/transloco';
import { finalize } from 'rxjs';

import { PAGE_MONEY_ATTEMPTS, PendingMoneyAttempts } from '@core/form/money-attempts';
import { toApiError } from '@core/api/api-error';
import { ApiIstemcisi } from '@core/api/api-client';
import { type UnsavedChangesOwner, pageLeaveGuard } from '@core/form/unsaved-changes';
import { ConfirmService } from '@core/feedback/confirm-service';
import { ToastService } from '@core/feedback/toast-service';
import { translationFunction } from '@core/i18n/translation';
import { DUGME_IZINLERI } from '@core/session/button-permissions';
import { genelGosterilir } from '@core/session/session-interceptor';
import { SessionService } from '@core/session/session-service';
import { FetchPolicy } from '@core/data/fetch-policy';
import { listQueryUrlSync } from '@core/data/list-query-url';
import { CustomerLabels } from '@features/vehicle-finance/labels';
import { toNumber } from '@features/vehicles/vehicle-model';
import {
  MoneyPipe,
  NumberPipe,
  DatePipe,
  DateTimePipe,
  EnumLabelPipe,
} from '@shared/format/format-pipe';
import { Alan } from '@shared/form/field/field';
import { SearchSelection } from '@shared/form/search-selection/search-selection';
import {
  type SecimSecenegi,
  serverSelectionSource,
} from '@shared/form/search-selection/selection-source';
import { Icon } from '@shared/icon/icon';
import { TextInput } from '@shared/form/controls/text-input';
import type { SecenekOgesi } from '@shared/form/controls/option';
import { Selection } from '@shared/form/controls/selection';
import { DatePicker } from '@shared/form/date/date-picker';
import { Table } from '@shared/table/table';
import { TableCell } from '@shared/table/table-cell';
import type { DisaAktarma } from '@shared/table/export';

import { invoiceColumns } from '../document-columns';
import {
  CURRENCIES,
  INVOICE_LIST,
  type BatchInvoiceResult,
  type InvoiceRow,
  type RentalRow,
  VAT_LABELS,
  VAT_RATES,
  type VatRate,
} from '../document-model';
import { INVOICES, InvoiceStore, recordPath, summaryParameters } from '../document.store';
import { pruneSelection } from './batch-selection';
import {
  EDOCUMENT_REASON_MAX,
  type EDocument,
  eDocumentKindKey,
  eDocumentLabelKey,
  eDocumentTone,
} from './e-document';
import { invoiceRouteId } from './invoice-print';
import { ManualInvoiceForm } from './manual-invoice-form';
import { PageBand } from '../../../shell/page-band/page-band';
import { PlateChipComponent } from '@shared/plate/plate';

/**
 * Faturalar (`/app/faturalar`) — Blazor `InvoiceList.razor` paritesi: süzgeç, liste (+ dışa aktarma), satırda Detay /
 * PDF, detayda kalemler ve İADE (FinanceReverse; kaynak başına tek iade — sunucu yapısal), Manuel Fatura (ayrı bileşen,
 * `Idempotency-Key`) ve Toplu Faturala (faturasız kiralar). Tutarlar ve KDV SUNUCUDAN; istemci hesaplamaz.
 */
@Component({
  selector: 'rc-invoice-list',
  changeDetection: ChangeDetectionStrategy.OnPush,
  imports: [
    PlateChipComponent,
    PageBand,
    ReactiveFormsModule,
    RouterLink,
    TranslocoPipe,
    Alan,
    SearchSelection,
    Icon,
    ManualInvoiceForm,
    TextInput,
    MoneyPipe,
    NumberPipe,
    Selection,
    Table,
    TableCell,
    DatePipe,
    DateTimePipe,
    DatePicker,
    EnumLabelPipe,
  ],
  providers: [FetchPolicy, InvoiceStore, CustomerLabels, PAGE_MONEY_ATTEMPTS],
  templateUrl: './invoice-list.html',
  styleUrl: '../finance-documents.scss',
})
export class InvoiceList implements UnsavedChangesOwner {
  protected readonly store = inject(InvoiceStore);
  private readonly api = inject(ApiIstemcisi);
  private readonly session = inject(SessionService);
  private readonly confirm = inject(ConfirmService);
  private readonly toast = inject(ToastService);
  private readonly labels = inject(CustomerLabels);
  private readonly destroyRef = inject(DestroyRef);
  private readonly t = translationFunction();

  protected readonly query = listQueryUrlSync(INVOICE_LIST);
  protected readonly columns = invoiceColumns(this.t);
  protected readonly rowId = (r: InvoiceRow) => r.id;
  protected readonly num = toNumber;
  protected readonly customers = serverSelectionSource('musteri');
  protected readonly canWrite = computed(() => this.session.izinVar('FinanceWrite'));
  /** Manuel fatura kiracı genelidir: şubeye bağlı kullanıcı kesemez (sunucu 403; r300 L3). */
  protected readonly canManual = computed(
    () => this.canWrite() && this.session.ben()?.subeKapsami.tumSubeler === true,
  );
  private readonly pending = inject(PendingMoneyAttempts);
  protected readonly canRefund = computed(() => this.session.izinVar('FinanceReverse'));
  protected readonly busy = signal(false);
  protected readonly selectedId = signal<string | null>(null);

  // ---- e-belge (durum rozeti + kuyruğa al / iptal; gönderimin kendisi sunucudaki iş)
  protected readonly eDocTone = eDocumentTone;
  protected readonly eDocLabel = eDocumentLabelKey;
  protected readonly eDocKind = eDocumentKindKey;
  protected readonly eDocCancelOpen = signal(false);
  protected readonly eDocReason = new FormControl<string | null>(null, [
    Validators.required,
    Validators.maxLength(EDOCUMENT_REASON_MAX),
  ]);
  protected readonly reasonMax = EDOCUMENT_REASON_MAX;

  protected readonly cancelOptions: readonly SecenekOgesi<'true' | 'false'>[] = [
    { deger: 'false', etiket: this.t('finansBelge.fatura.iptalHaric') },
    { deger: 'true', etiket: this.t('finansBelge.fatura.yalnizIptal') },
  ];
  protected readonly currencyOptions: readonly SecenekOgesi<string>[] = CURRENCIES.map((c) => ({
    deger: c,
    etiket: c,
  }));
  protected readonly vatOptions: readonly SecenekOgesi<VatRate>[] = VAT_RATES.map((v) => ({
    deger: v,
    etiket: VAT_LABELS[v],
  }));

  protected readonly filterForm = new FormGroup({
    q: new FormControl<string | null>(null, Validators.maxLength(128)),
    cari: new FormControl<SecimSecenegi | null>(null),
    iptal: new FormControl<'true' | 'false' | null>(null),
    doviz: new FormControl<string | null>(null),
    ofis: new FormControl<string | null>(null, Validators.maxLength(128)),
    bas: new FormControl<string | null>(null),
    bit: new FormControl<string | null>(null),
  });

  protected readonly canOpenPdf = computed(() =>
    this.session.hasPermissions(DUGME_IZINLERI.faturaPdf.izinler),
  );

  protected readonly export = computed<DisaAktarma | null>(() =>
    this.session.hasPermissions(DUGME_IZINLERI.kiraDisaAktar.izinler)
      ? {
          yol: '/listeler/export/faturalar',
          bicimler: ['excel', 'csv', 'pdf'],
        }
      : null,
  );

  // ---- toplu faturalama (yapısal: her kira tekil kesim yolundan; ikinci gönderim yeni belge üretmez)
  protected readonly batchOpen = signal(false);
  protected readonly batchSelection = signal<ReadonlySet<string>>(new Set());
  protected readonly batchVat = new FormControl<VatRate | null>(null);
  protected readonly batchResult = signal<BatchInvoiceResult | null>(null);
  protected readonly candidates = computed<readonly RentalRow[]>(() =>
    (this.store.unbilled.veri()?.kayitlar ?? []).filter(
      // Faturanın kestiği tutar GenelToplam (fatura servisi de "tutar yok" kararını onunla verir).
      (r) => r.durum !== 'Iptal' && (toNumber(r.genelToplam) ?? 0) > 0,
    ),
  );

  private manualDirty = false;

  constructor() {
    const policy = inject(FetchPolicy);
    policy.connect({
      parametre: this.query.apiParametreleri,
      yukle: (p) => {
        this.store.list.yukle(p);
        this.store.summary.yukle(summaryParameters(p));
      },
      sifirla: () => {
        this.store.list.reset();
        this.store.summary.reset();
      },
      sekmeyeDonunce: 'yenile',
    });
    // Yeniden yüklenen aday listesinde görünmeyen kira seçimde kalmaz (#300 L5): yalnız HAZIR veriyle budanır
    // (yükleme ya da hata anında seçim korunur).
    effect(() => {
      if (this.store.unbilled.durum().tur !== 'hazir') return;
      const visible = this.candidates().map((r) => r.id);
      untracked(() => {
        const current = this.batchSelection();
        const next = pruneSelection(current, visible);
        if (next !== current) this.batchSelection.set(next);
      });
    });
    effect(() => {
      const f = this.query.sorgu().filtreler;
      const account = this.labels.label(f.cariId);
      untracked(() =>
        this.filterForm.reset({
          q: f.q ?? null,
          cari: account,
          iptal: f.iptal ?? null,
          doviz: f.doviz ?? null,
          ofis: f.ofis ?? null,
          bas: f.bas ?? null,
          bit: f.bit ?? null,
        }),
      );
    });
    pageLeaveGuard(() => this.hasUnsavedChanges());
    // `/faturalar/:id`: aynı ekran, detay kimlikle açık (geçersiz kimlik → istek yok, yalnız liste).
    const routeId = invoiceRouteId(inject(ActivatedRoute).snapshot.paramMap.get('id'));
    if (routeId) {
      this.selectedId.set(routeId);
      this.store.detail.yukle(routeId);
    }
  }

  hasUnsavedChanges(): boolean {
    return this.manualDirty || this.batchSelection().size > 0 || this.pending.count() > 0;
  }

  protected manualDirtyChanged(dirty: boolean): void {
    this.manualDirty = dirty;
  }

  protected filter(): void {
    const v = this.filterForm.getRawValue();
    this.labels.remember(v.cari);
    void this.query.degistir({
      sayfa: 1,
      filtreler: {
        q: v.q?.trim() || undefined,
        cariId: v.cari?.id ?? undefined,
        iptal: v.iptal ?? undefined,
        doviz: v.doviz ?? undefined,
        ofis: v.ofis?.trim() || undefined,
        bas: v.bas ?? undefined,
        bit: v.bit ?? undefined,
      },
    });
  }

  protected clear(): void {
    void this.query.sifirla();
  }

  protected pdfPath(id: string): string {
    return `/faturalar/${encodeURIComponent(id)}/pdf`;
  }

  // ------------------------------------------------------------------ detay + iade

  protected open(row: InvoiceRow): void {
    this.selectedId.set(row.id);
    this.store.detail.yukle(row.id);
    this.resetEDocCancel();
  }

  protected closeDetail(): void {
    this.selectedId.set(null);
    this.store.detail.reset();
    this.resetEDocCancel();
  }

  /**
   * e-Belgeyi gönderim kuyruğuna alır (Taslak/Hata → Gönderilecek). Gönderilen e-belge yasal belgedir → onay sorulur.
   * Entegratör bağlı değilse sunucu 400 ile sebebini söyler (düğme zaten gizli).
   */
  protected async queueEDocument(): Promise<void> {
    const d = this.store.detail.veri();
    if (!d || this.busy() || !this.canWrite()) return;
    const yes = await this.confirm.ask({
      baslik: this.t('finansBelge.eBelge.gonderBaslik'),
      mesaj: this.t('finansBelge.eBelge.gonderMesaj', { no: d.no }),
      onayEtiketi: this.t('finansBelge.eBelge.gonder'),
    });
    if (!yes || this.busy()) return;
    this.busy.set(true);
    this.api
      .post<EDocument>(recordPath(INVOICES, d.id, '/e-belge/gonder'), null)
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.toast.basari(this.t('finansBelge.eBelge.kuyrugaAlindi', { no: d.no }));
          this.store.detail.yukle(d.id);
          this.reloadList();
        },
        error: (raw: unknown) => this.failed(raw, () => this.store.detail.yukle(d.id)),
      });
  }

  protected openEDocCancel(): void {
    this.eDocReason.reset(null);
    this.eDocCancelOpen.set(true);
  }

  protected resetEDocCancel(): void {
    this.eDocCancelOpen.set(false);
    this.eDocReason.reset(null);
  }

  /** e-Belge iptali (FinanceReverse, gerekçe zorunlu): gönderilmemiş belge yerel, gönderilmiş e-Arşiv entegratörde. */
  protected async cancelEDocument(): Promise<void> {
    const d = this.store.detail.veri();
    const reason = this.eDocReason.value?.trim() ?? '';
    this.eDocReason.markAsTouched();
    if (!d || this.busy() || !this.canRefund() || reason === '' || this.eDocReason.invalid) return;
    const yes = await this.confirm.ask({
      baslik: this.t('finansBelge.eBelge.iptalBaslik'),
      mesaj: this.t('finansBelge.eBelge.iptalMesaj', { no: d.no }),
      onayEtiketi: this.t('finansBelge.eBelge.iptal'),
      tehlikeli: true,
    });
    if (!yes || this.busy()) return;
    this.busy.set(true);
    this.api
      .post<EDocument>(recordPath(INVOICES, d.id, '/e-belge/iptal'), { gerekce: reason })
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: () => {
          this.toast.basari(this.t('finansBelge.eBelge.iptalEdildi', { no: d.no }));
          this.resetEDocCancel();
          this.store.detail.yukle(d.id);
          this.reloadList();
        },
        error: (raw: unknown) => this.failed(raw, () => this.store.detail.yukle(d.id)),
      });
  }

  protected async refund(): Promise<void> {
    const d = this.store.detail.veri();
    if (!d || this.busy() || !this.canRefund()) return;
    const yes = await this.confirm.ask({
      baslik: this.t('finansBelge.fatura.iadeBaslik'),
      mesaj: this.t('finansBelge.fatura.iadeMesaj', { no: d.no }),
      onayEtiketi: this.t('finansBelge.fatura.iade'),
      tehlikeli: true,
    });
    if (!yes || this.busy()) return;
    this.busy.set(true);
    this.api
      .post<{ id: string; no: string }>(recordPath(INVOICES, d.id, '/iade'), null)
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (r) => {
          this.toast.basari(this.t('finansBelge.fatura.iadeKesildi', { no: r.no }));
          this.store.detail.yukle(d.id);
          this.reloadList();
        },
        error: (raw: unknown) => this.failed(raw, () => this.store.detail.yukle(d.id)),
      });
  }

  // ------------------------------------------------------------------ manuel fatura sonrası

  protected manualSaved(): void {
    this.reloadList();
  }

  /** Liste ve döviz toplamı birlikte yenilenir (toplam listeden ayrı düşmesin). */
  protected reloadList(): void {
    this.store.list.yenile();
    this.store.summary.yenile();
  }

  // ------------------------------------------------------------------ toplu

  protected toggleBatch(): void {
    const open = !this.batchOpen();
    this.batchOpen.set(open);
    if (open) this.store.unbilled.yukle();
  }

  protected toggleRental(id: string, checked: boolean): void {
    const next = new Set(this.batchSelection());
    if (checked) next.add(id);
    else next.delete(id);
    this.batchSelection.set(next);
  }

  protected async batch(): Promise<void> {
    const ids = [
      ...pruneSelection(
        this.batchSelection(),
        this.candidates().map((r) => r.id),
      ),
    ];
    if (ids.length === 0 || this.busy() || !this.canWrite()) return;
    const yes = await this.confirm.ask({
      baslik: this.t('finansBelge.fatura.topluBaslik'),
      mesaj: this.t('finansBelge.fatura.topluOnay', { adet: ids.length }),
      onayEtiketi: this.t('finansBelge.fatura.topluKes'),
      tehlikeli: true,
    });
    if (!yes || this.busy()) return;
    this.busy.set(true);
    this.batchResult.set(null);
    this.api
      .post<BatchInvoiceResult>(`${INVOICES}/toplu`, {
        kiraIds: ids,
        kdvOrani: this.batchVat.value,
      })
      .pipe(
        finalize(() => this.busy.set(false)),
        takeUntilDestroyed(this.destroyRef),
      )
      .subscribe({
        next: (r) => {
          this.batchResult.set(r);
          this.toast.basari(this.t('finansBelge.fatura.topluKesildi', { adet: r.kesilen.length }));
          this.batchSelection.set(new Set());
          this.store.unbilled.yenile();
          this.reloadList();
        },
        error: (raw: unknown) => this.failed(raw, () => this.store.unbilled.yenile()),
      });
  }

  private failed(raw: unknown, reload: () => void): void {
    const error = toApiError(raw);
    if (!genelGosterilir(error)) this.toast.hata(error.detay);
    reload();
    this.reloadList();
  }
}
