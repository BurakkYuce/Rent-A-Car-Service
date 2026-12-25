import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { Router } from '@angular/router';
import { TranslocoService } from '@jsverse/transloco';
import { firstValueFrom, of, throwError } from 'rxjs';

import { ApiIstemcisi } from '@core/api/api-client';
import { ConfirmService } from '@core/feedback/confirm-service';
import { ToastService } from '@core/feedback/toast-service';
import { provideTranslation } from '@core/i18n/translation';
import { SessionService } from '@core/session/session-service';

import { ReservationActions } from './reservation-actions';

const REASON = 'Risk limiti aşıldı (bakiye 150,00 > limit 100,00) — Yönetici onayı gerekir.';

/** The fake server refuses the conversion until `riskOnay: true` is sent. */
async function setup(rol: string, answers: boolean[]) {
  const bodies: unknown[] = [];
  const toast = { basari: vi.fn(), bilgi: vi.fn(), uyari: vi.fn(), hata: vi.fn() };
  const router = { navigate: vi.fn(async () => true) };
  const ask = vi.fn<(options: { mesaj: string }) => Promise<boolean>>(
    async () => answers.shift() ?? false,
  );
  const post = (_path: string, body: { riskOnay?: boolean } | null) => {
    bodies.push(body);
    if (body?.riskOnay) return of({ kiraId: 'k1', sozlesmeNo: 'S-1' });
    const error = { status: 400, kod: 'dogrulama', detail: REASON, errors: { riskOnay: [REASON] } };
    return throwError(() => new HttpErrorResponse({ status: 400, error }));
  };
  TestBed.configureTestingModule({
    providers: [
      ...provideTranslation(),
      ReservationActions,
      { provide: ApiIstemcisi, useValue: { post } },
      { provide: ConfirmService, useValue: { ask } },
      { provide: ToastService, useValue: toast },
      { provide: Router, useValue: router },
      { provide: SessionService, useValue: { ben: () => ({ rol }) } },
    ],
  });
  await firstValueFrom(TestBed.inject(TranslocoService).load('tr'));
  await TestBed.inject(ReservationActions).kirayaCevir({ id: 'r1', no: 'R-1' }, () => undefined);
  await new Promise((done) => setTimeout(done));
  return { bodies, toast, router, ask };
}

describe('Converting a reservation over the risk limit', () => {
  it('resends with riskOnay and opens the rental when a manager approves', async () => {
    const { bodies, toast, router, ask } = await setup('Yonetici', [true, true]);
    expect(bodies).toEqual([null, { riskOnay: true }]);
    expect(ask.mock.lastCall?.[0].mesaj).toContain(REASON);
    expect(router.navigate).toHaveBeenCalledWith(['/kiralar', 'k1']);
    expect(toast.hata).not.toHaveBeenCalled();
  });

  it('does not resend when the manager declines', async () => {
    const { bodies, router } = await setup('Admin', [true, false]);
    expect(bodies).toEqual([null]);
    expect(router.navigate).not.toHaveBeenCalled();
  });

  it('shows the server reason to an operator without asking', async () => {
    const { bodies, toast, ask } = await setup('Operator', [true, true]);
    expect(bodies).toEqual([null]);
    expect(ask).toHaveBeenCalledTimes(1);
    expect(toast.hata).toHaveBeenCalledWith(REASON);
  });
});
