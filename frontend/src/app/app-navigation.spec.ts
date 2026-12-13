import { TestBed } from '@angular/core/testing';
import { Location } from '@angular/common';
import { provideLocationMocks } from '@angular/common/testing';
import { NavigationEnd, Router, provideRouter } from '@angular/router';
import { firstValueFrom, filter, take } from 'rxjs';
import { AppNavigation } from './app-navigation';
import { routes } from './app.routes';

beforeEach(() =>
  TestBed.configureTestingModule({
    providers: [provideRouter(routes), provideLocationMocks(), AppNavigation],
  }),
);
function settled(action: () => void): Promise<unknown> {
  const end = firstValueFrom(
    TestBed.inject(Router).events.pipe(
      filter((event) => event instanceof NavigationEnd),
      take(1),
    ),
  );
  action();
  return end;
}
it('restores section, community and detail with browser back and forward', async () => {
  await settled(() => TestBed.inject(Router).initialNavigation());
  const navigation = TestBed.inject(AppNavigation),
    location = TestBed.inject(Location);
  await settled(() => navigation.section('properties', 'community-a'));
  const list = TestBed.inject(Router).url;
  await settled(() => navigation.detail('details', 'property-a'));
  expect(navigation.state().record).toBe('property-a');
  await settled(() => location.back());
  expect(TestBed.inject(Router).url).toBe(list);
  expect(navigation.state()).toMatchObject({
    section: 'properties',
    community: 'community-a',
    view: 'list',
    record: '',
  });
  await settled(() => location.forward());
  expect(navigation.state()).toMatchObject({ view: 'details', record: 'property-a' });
});
it('uses the parent entry for explicit back without adding a navigation loop', async () => {
  await settled(() => TestBed.inject(Router).initialNavigation());
  const navigation = TestBed.inject(AppNavigation),
    location = TestBed.inject(Location);
  await settled(() => navigation.section('properties', 'community-a'));
  await settled(() => navigation.detail('details', 'property-a'));
  await settled(() => navigation.detail('edit', 'property-a'));
  await settled(() => navigation.up('details', 'property-a'));
  expect(navigation.state().view).toBe('details');
  await settled(() => location.back());
  expect(navigation.state().view).toBe('list');
});
it('restores a direct URL and has a local parent fallback without requiring a previous visit', async () => {
  await settled(() => TestBed.inject(Router).initialNavigation());
  const router = TestBed.inject(Router),
    navigation = TestBed.inject(AppNavigation);
  await router.navigateByUrl(
    '/?section=settings&community=community-a&view=coefficient-review&record=property-a&panel=history',
  );
  expect(navigation.state()).toMatchObject({
    section: 'settings',
    community: 'community-a',
    record: 'property-a',
    panel: 'history',
  });
  await settled(() => navigation.up('coefficient-review', 'property-a'));
  expect(navigation.state().panel).toBe('');
  expect(navigation.state().record).toBe('property-a');
});
it('clears child views on community changes and resets navigation on logout', async () => {
  await settled(() => TestBed.inject(Router).initialNavigation());
  const navigation = TestBed.inject(AppNavigation);
  await settled(() => navigation.section('settings', 'community-a'));
  await settled(() => navigation.detail('coefficient-review', 'property-a'));
  await settled(() => navigation.panel('edit'));
  await settled(() => navigation.section('overview', 'community-b'));
  expect(navigation.state()).toEqual({
    section: 'overview',
    community: 'community-b',
    view: 'list',
    record: '',
    panel: '',
  });
  await settled(() => navigation.reset());
  expect(TestBed.inject(Router).url).toBe('/');
});

it('opens legacy expense links in Economia and returns to them with browser back', async () => {
  await settled(() => TestBed.inject(Router).initialNavigation());
  const router = TestBed.inject(Router);
  const navigation = TestBed.inject(AppNavigation);
  await router.navigateByUrl(
    '/?section=expenses&community=community-a&view=import-review&record=batch-a&panel=row-a',
  );
  expect(navigation.state()).toEqual({
    section: 'economy',
    community: 'community-a',
    view: 'import-review',
    record: 'batch-a',
    panel: 'row-a',
  });
  await settled(() => navigation.detail('budget'));
  expect(router.url).toContain('section=economy');
  expect(navigation.state()).toMatchObject({ view: 'budget', record: '', panel: '' });
  await settled(() => TestBed.inject(Location).back());
  expect(navigation.state()).toMatchObject({
    section: 'economy',
    view: 'import-review',
    panel: 'row-a',
  });
});

it('opens the dashboard by default and preserves explicit expense links', async () => {
  await settled(() => TestBed.inject(Router).initialNavigation());
  const navigation = TestBed.inject(AppNavigation);
  await settled(() => navigation.section('economy', 'one'));
  expect(navigation.state().view).toBe('dashboard');
  await settled(() => navigation.detail('list'));
  expect(navigation.state().view).toBe('list');
  await settled(() => TestBed.inject(Location).back());
  expect(navigation.state().view).toBe('dashboard');
  await TestBed.inject(Router).navigateByUrl('/?section=expenses&community=one');
  expect(navigation.state().view).toBe('list');
});
