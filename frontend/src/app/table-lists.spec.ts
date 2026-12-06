import { TestBed } from '@angular/core/testing';
import { People } from './people';
import { Properties } from './properties';
import { SessionService } from './session.service';
for (const { component, field } of [
  { component: People, field: '#people-search' },
  { component: Properties, field: '#properties-search' },
]) {
  it(`${field}: preserves a server search when changing sorting or page size`, async () => {
    const get = vi.fn().mockResolvedValue({ items: [], page: 1, pageSize: 50, hasNext: false });
    TestBed.configureTestingModule({
      imports: [component],
      providers: [{ provide: SessionService, useValue: { get } }],
    });
    await TestBed.compileComponents();
    const fixture = TestBed.createComponent<People | Properties>(component);
    fixture.componentRef.setInput('communityId', 'community-a');
    fixture.componentRef.setInput('canEdit', true);
    await fixture.whenStable();
    const root = fixture.nativeElement as HTMLElement;
    const search = root.querySelector<HTMLInputElement>(field)!;
    search.value = 'Example';
    search.dispatchEvent(new Event('input'));
    search.closest('form')!.querySelector<HTMLButtonElement>('button')!.click();
    await fixture.whenStable();
    const order = root.querySelectorAll<HTMLSelectElement>('app-list-controls select')[1];
    order.value = 'desc';
    order.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    expect(get).toHaveBeenLastCalledWith(expect.stringContaining('descending=true&search=Example'));
    expect(search.value).toBe('Example');
    const size = root.querySelector<HTMLSelectElement>('app-table-pager select')!;
    size.value = '10';
    size.dispatchEvent(new Event('change'));
    await fixture.whenStable();
    expect(get).toHaveBeenLastCalledWith(expect.stringContaining('pageSize=10'));
    expect(get).toHaveBeenLastCalledWith(expect.stringContaining('&search=Example'));
    expect(root.querySelector<HTMLInputElement>(field)!.value).toBe('Example');
  });
}
afterEach(() => localStorage.removeItem('comunitapp.ui.table-page-size'));
