import { HttpErrorResponse } from '@angular/common/http';
import { TestBed } from '@angular/core/testing';
import { CollectionScheduleView, SepaBankSchedule } from './sepa-bank-schedule';
import { SessionService } from './session.service';
import { openFormModal } from './shared/form-modal/form-modal.testing';

const empty: CollectionScheduleView = {
  accountId: 'account-1',
  accountName: 'Compte principal',
  version: 0,
  terms: null,
  check: null,
};

const simulated: CollectionScheduleView = {
  ...empty,
  version: 1,
  terms: {
    leadBusinessDays: 2,
    safetyBusinessDays: 1,
    cutoff: '12:00:00',
    timeZoneId: 'Europe/Madrid',
    calendar: 'Target',
    signatures: 2,
    confirmationReference: null,
    confirmed: false,
    updatedBy: 'admin-a',
    updatedByName: 'Admin A',
    updatedAt: '2027-01-10T09:00:00Z',
  },
  check: {
    earliestCollectionDate: '2027-02-05',
    collectionDate: null,
    deadline: null,
    businessDay: null,
    late: null,
  },
};

async function setup(initial: CollectionScheduleView = empty) {
  let view = initial;
  const get = vi.fn(() => Promise.resolve(view));
  const post = vi.fn(async (_url: string, body: { confirmationReference: string | null }) => {
    view = {
      ...simulated,
      version: view.version + 1,
      terms: {
        ...simulated.terms!,
        confirmationReference: body.confirmationReference,
        confirmed: body.confirmationReference !== null,
      },
    };
    return view.version;
  });
  TestBed.configureTestingModule({
    imports: [SepaBankSchedule],
    providers: [{ provide: SessionService, useValue: { get, post } }],
  });
  const fixture = TestBed.createComponent(SepaBankSchedule);
  fixture.componentRef.setInput('communityId', 'community-a');
  fixture.componentRef.setInput('accountId', 'account-1');
  fixture.componentRef.setInput('timeZone', 'Europe/Madrid');
  const root = fixture.nativeElement as HTMLElement;
  const settle = async () => {
    await new Promise((resolve) => setTimeout(resolve));
    await fixture.whenStable();
  };
  await settle();
  const scope = () => openFormModal() ?? root;
  const button = (label: string) =>
    [...scope().querySelectorAll<HTMLButtonElement>('button')].find(
      (item) => item.textContent?.trim() === label,
    )!;
  const click = async (label: string) => {
    button(label).click();
    await settle();
  };
  const field = <T extends HTMLInputElement | HTMLSelectElement>(id: string) =>
    scope().querySelector<T>(id)!;
  const fill = async (id: string, value: string) => {
    const element = field(id);
    element.value = value;
    element.dispatchEvent(new Event(element instanceof HTMLSelectElement ? 'change' : 'input'));
    await fixture.whenStable();
  };
  return { fixture, root, get, post, settle, button, click, field, fill };
}

const path = '/api/communities/community-a/sepa-settings/schedules/account-1';

it('creates the first simulated terms with the community zone as default', async () => {
  const { root, get, post, click, field, fill, button } = await setup();
  expect(get).toHaveBeenCalledExactlyOnceWith(path);
  expect(root.textContent).toContain('Pendent de configurar');
  expect(root.textContent).toContain('Encara no s’han indicat els terminis');

  await click('Configura els terminis');
  expect(field<HTMLInputElement>('#sepa-schedule-zone').value).toBe('Europe/Madrid');
  expect(field<HTMLSelectElement>('#sepa-schedule-calendar').value).toBe('Target');
  expect(button('Desa els terminis').disabled).toBe(true);
  await fill('#sepa-schedule-cutoff', '12:00');
  await fill('#sepa-schedule-signatures', '2');
  await click('Desa els terminis');

  expect(post).toHaveBeenCalledExactlyOnceWith(
    path,
    {
      expectedVersion: 0,
      leadBusinessDays: 2,
      safetyBusinessDays: 1,
      cutoff: '12:00:00',
      timeZoneId: 'Europe/Madrid',
      calendar: 'Target',
      signatures: 2,
      confirmationReference: null,
    },
    'PUT',
  );
  expect(openFormModal()).toBeNull();
  expect(root.textContent).toContain('Terminis desats');
  expect(root.textContent).toContain('Simulació · versió 1');
  expect(root.textContent).toContain('No s’ha de presentar cap remesa real');
});

it('shows stored terms and records the bank confirmation as a new version', async () => {
  const { root, post, click, field, fill } = await setup(simulated);
  expect(root.textContent).toContain('Simulació · versió 1');
  expect(root.textContent).toMatch(/2\s*dies hàbils\s*\+\s*1\s*de marge intern/);
  expect(root.textContent).toContain('12:00 · Europe/Madrid');
  expect(root.textContent).toContain('Calendari TARGET2');
  expect(root.textContent).toContain('05/02/2027');
  expect(root.textContent).toContain('Admin A');

  await click('Modifica els terminis');
  expect(field<HTMLInputElement>('#sepa-schedule-cutoff').value).toBe('12:00');
  await fill('#sepa-schedule-calendar', 'Weekdays');
  await fill('#sepa-schedule-confirmation', '  Correu BBVA ficticí 1  ');
  await click('Desa els terminis');

  expect(post.mock.calls[0][1]).toMatchObject({
    expectedVersion: 1,
    calendar: 'Weekdays',
    confirmationReference: 'Correu BBVA ficticí 1',
  });
  expect(root.textContent).toContain('Confirmat · versió 2');
});

it('keeps the form open with the server message when the version changed', async () => {
  const { post, click, fill } = await setup(simulated);
  post.mockRejectedValueOnce(new HttpErrorResponse({ status: 409, error: { status: 409 } }));
  await click('Modifica els terminis');
  await fill('#sepa-schedule-lead', '3');
  await click('Desa els terminis');

  const modal = openFormModal()!;
  expect(modal).not.toBeNull();
  expect(modal.querySelector('z-alert')).not.toBeNull();
});

const confirmed: CollectionScheduleView = {
  ...simulated,
  version: 2,
  terms: { ...simulated.terms!, confirmationReference: 'Correu BBVA ficticí 1', confirmed: true },
};

it('keeps the confirmation for an internal margin change but drops it when bank terms change', async () => {
  const { post, click, field, fill } = await setup(confirmed);
  await click('Modifica els terminis');
  const reference = () => field<HTMLInputElement>('#sepa-schedule-confirmation').value;
  const cleared = () => openFormModal()!.querySelector('#sepa-schedule-confirmation-cleared');
  expect(reference()).toBe('Correu BBVA ficticí 1');

  await fill('#sepa-schedule-safety', '3');
  expect(reference()).toBe('Correu BBVA ficticí 1');
  expect(cleared()).toBeNull();

  await fill('#sepa-schedule-cutoff', '13:00');
  expect(reference()).toBe('');
  expect(cleared()?.textContent).toContain('la confirmació anterior no les cobreix');
  await click('Desa els terminis');
  expect(post.mock.calls[0][1]).toMatchObject({
    expectedVersion: 2,
    safetyBusinessDays: 3,
    cutoff: '13:00:00',
    confirmationReference: null,
  });
});

it('accepts a new confirmation for changed terms and explains a rejected inherited one', async () => {
  const { post, click, fill } = await setup(confirmed);
  post.mockRejectedValueOnce(
    new HttpErrorResponse({
      status: 400,
      error: {
        code: 'validation.failed',
        errors: { confirmationReference: ['sepa.schedule.confirmation.inherited'] },
      },
    }),
  );
  await click('Modifica els terminis');
  await fill('#sepa-schedule-lead', '3');
  await fill('#sepa-schedule-confirmation', 'Correu BBVA ficticí 2');
  await click('Desa els terminis');
  expect(post.mock.calls[0][1]).toMatchObject({
    leadBusinessDays: 3,
    confirmationReference: 'Correu BBVA ficticí 2',
  });
  expect(openFormModal()!.textContent).toContain('la confirmació anterior del banc no les cobreix');
});

it('rejects out of range values before sending them', async () => {
  const { post, click, fill, button } = await setup(simulated);
  await click('Modifica els terminis');
  await fill('#sepa-schedule-lead', '16');
  expect(button('Desa els terminis').disabled).toBe(true);
  await fill('#sepa-schedule-lead', '2');
  await fill('#sepa-schedule-signatures', '0');
  expect(button('Desa els terminis').disabled).toBe(true);
  await fill('#sepa-schedule-signatures', '1');
  await fill('#sepa-schedule-zone', '  ');
  expect(button('Desa els terminis').disabled).toBe(true);
  expect(post).not.toHaveBeenCalled();
});
