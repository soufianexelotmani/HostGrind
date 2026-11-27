import { provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { provideTransloco } from '@jsverse/transloco';
import { UiTranslationLoader } from '../../core/config/ui-translations';
import { LifecyclePanel } from './lifecycle-panel';

describe('reservation lifecycle panel', () => {
  beforeAll(() => {
    if (!HTMLDialogElement.prototype.showModal) {
      Object.defineProperty(HTMLDialogElement.prototype, 'showModal', { configurable: true,
        value(this: HTMLDialogElement) { this.open = true; } });
      Object.defineProperty(HTMLDialogElement.prototype, 'close', { configurable: true,
        value(this: HTMLDialogElement) { this.open = false; this.dispatchEvent(new Event('close')); } });
    }
  });

  it('uses server actions and sends the selected release decision and version', async () => {
    TestBed.configureTestingModule({providers: [provideHttpClient(), provideHttpClientTesting(),
      provideTransloco({config: {availableLangs: ['en', 'fr', 'ar'], defaultLang: 'en'}, loader: UiTranslationLoader})]});
    const fixture = TestBed.createComponent(LifecyclePanel);
    fixture.componentRef.setInput('organization', 'org');
    fixture.componentRef.setInput('reservationId', 'stay');
    const path = '/api/v1/organizations/org/reservations/stay';
    const http = TestBed.inject(HttpTestingController);
    fixture.detectChanges();
    http.expectOne(path + '/lifecycle').flush({actions:['no-show'], warnings:[], businessDate:'2032-01-01'});
    http.expectOne(path).flush({version:'version', summary:{reference:'Synthetic stay',checkInDate:'2032-01-01',checkOutDate:'2032-01-03'}});
    (await vi.waitFor(() => http.expectOne(req => req.url === path + '/lifecycle/history')))
      .flush({items:[], total:0, pageNumber:1, pageSize:10});
    fixture.detectChanges();
    const root: HTMLElement = fixture.nativeElement;
    const actions = Array.from(root.querySelectorAll('section button'));
    expect(actions.map(button => button.textContent?.trim())).toEqual(['Declare NoShow']);
    (actions[0] as HTMLButtonElement).click();
    fixture.detectChanges();
    const form = root.querySelector('form')!;
    const submit = () => form.dispatchEvent(new Event('submit', {cancelable:true}));
    submit();
    http.expectNone(path + '/no-show');
    const reason = form.querySelector('textarea')!;
    reason.value = 'Synthetic absence'; reason.dispatchEvent(new Event('input'));
    const release = form.querySelector('select')!;
    release.value = 'retain'; release.dispatchEvent(new Event('change'));
    submit(); submit();
    const write = http.expectOne(path + '/no-show');
    expect(write.request.body).toEqual({version:'version', reason:'Synthetic absence', releaseRemainingNights:false});
    write.flush({code:'availability_stale'}, {status:409,statusText:'Conflict'});
    await fixture.whenStable();
    fixture.detectChanges();
    expect(form.querySelector('[role=alert]')?.textContent).toContain('reservation changed');
    expect(reason.value).toBe('Synthetic absence');
    http.verify();
  });
});
