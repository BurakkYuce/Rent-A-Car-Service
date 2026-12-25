import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import type { Type } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom, of } from 'rxjs';

import { provideApiClient } from '@core/api/api-client';
import { provideTranslation } from '@core/i18n/translation';
import { provideTurkishLocale } from '@core/locale/tr-locale';
import { sessionInterceptor } from '@core/session/session-interceptor';
import { SessionService } from '@core/session/session-service';
import type { Permission } from '@core/session/session-types';
import { CustomerList } from '@features/customers/customer-list/customer-list';
import { LegalFileList } from '@features/crm/legal-files/legal-file-list';
import { CashHub } from '@features/finance/cash/cash-hub';
import { CustomerStatementPage } from '@features/finance/statement/customer-statement';
import { ExpenseList } from '@features/finance-documents/expenses/expense-list';
import { InvoiceList } from '@features/finance-documents/invoices/invoice-list';
import { PenaltyList } from '@features/finance-documents/penalties/penalty-list';
import { VehicleSaleList } from '@features/finance-documents/vehicle-sales/vehicle-sale-list';
import { FleetList } from '@features/fleet-rentals/fleet-list';
import { RentalList } from '@features/rentals/rental-list/rental-list';
import { ReservationList } from '@features/reservations/reservation-list/reservation-list';
import { DueBoardPage } from '@features/service-insurance/due-board/due-board';
import { AllocationList } from '@features/vehicle-finance/allocations/allocation-list';
import { LoanList } from '@features/vehicle-finance/loans/loan-list';
import { OrderList } from '@features/vehicle-finance/orders/order-list';
import { VehicleList } from '@features/vehicles/vehicle-list/vehicle-list';

/**
 * Export guard: `GET /listeler/export/{liste}` requires ViewReports (`ListExportEndpoints`), but all these screens also
 * open WITHOUT it (route permissions: `*-route-permissions.spec.ts`), so a visible link would end in a 403. Screens that
 * already require ViewReports (invoice lines, detailed vehicle list, reports) are not listed.
 */
const SCREENS: readonly (readonly [string, Type<unknown>])[] = [
  ['cariler', CustomerList],
  ['hukuk', LegalFileList],
  ['nakit-islemler', CashHub],
  ['cari-ekstre', CustomerStatementPage],
  ['giderler', ExpenseList],
  ['faturalar', InvoiceList],
  ['cezalar', PenaltyList],
  ['arac-satislari', VehicleSaleList],
  ['filo-kiralama', FleetList],
  ['kiralar', RentalList],
  ['rezervasyonlar', ReservationList],
  ['vade', DueBoardPage],
  ['baflar', AllocationList],
  ['arac-kredileri', LoanList],
  ['arac-siparisleri', OrderList],
  ['araclar', VehicleList],
];

describe('List export links are visible only with ViewReports', () => {
  async function exportLinks(screen: Type<unknown>, permissions: Permission[]): Promise<string[]> {
    TestBed.configureTestingModule({
      providers: [
        provideTurkishLocale(),
        ...provideTranslation(),
        provideRouter([]),
        provideApiClient(sessionInterceptor),
        provideHttpClientTesting(),
        {
          provide: ActivatedRoute,
          useValue: {
            snapshot: {
              paramMap: convertToParamMap({ id: 'c-1' }),
              queryParamMap: convertToParamMap({}),
            },
            paramMap: of(convertToParamMap({ id: 'c-1' })),
            queryParamMap: of(convertToParamMap({})),
          },
        },
      ],
    });
    await firstValueFrom(TestBed.inject(TranslocoService).load('tr'));
    const http = TestBed.inject(HttpTestingController);
    const loading = TestBed.inject(SessionService).yukle();
    http.expectOne('/api/ui/v1/oturum/ben').flush({
      kullanici: { id: 'u-1', kullaniciAdi: 'ayse', adSoyad: 'Ayşe Yılmaz' },
      kiraci: { id: 't-1', kod: 'pilot', ad: 'Pilot Firma' },
      rol: 'Operator',
      izinler: permissions,
      subeKapsami: { tumSubeler: true, subeId: null, subeAd: null },
      moduller: { webSitesi: false },
      renkler: {},
      pilot: true,
    });
    await loading;

    const fixture = TestBed.createComponent(screen);
    fixture.detectChanges();
    // The statement header (and its links) renders only once data arrives; other screens do not depend on data.
    for (const r of http.match((q) => q.url === '/api/ui/v1/finans/cariler/c-1/ekstre'))
      r.flush({ cariAd: 'Ayşe Yılmaz', bakiye: 0, dovizler: [], kaynaklar: [], satirlar: [] });
    fixture.detectChanges();
    const root = fixture.nativeElement as HTMLElement;
    return [...root.querySelectorAll('a[href*="/listeler/export/"]')].map(
      (a) => a.getAttribute('href') ?? '',
    );
  }

  it.each(SCREENS)('%s: without ViewReports there is no link', async (_, screen) => {
    expect(await exportLinks(screen, ['OperationsWrite', 'FinanceWrite'])).toEqual([]);
  });

  it.each(SCREENS)(
    '%s: with ViewReports there are Excel, CSV and PDF links',
    async (list, screen) => {
      const links = await exportLinks(screen, ['OperationsWrite', 'FinanceWrite', 'ViewReports']);
      expect(links).toHaveLength(3);
      for (const href of links)
        expect(href).toMatch(new RegExp(`^/listeler/export/${list}(\\?|$)`));
    },
  );
});
