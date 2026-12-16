import { TestBed } from '@angular/core/testing';
import { Location, PlatformLocation } from '@angular/common';
import { MockPlatformLocation } from '@angular/common/testing';
import { AppNavigation } from './app-navigation';

beforeEach(() =>
  TestBed.configureTestingModule({ providers: [{ provide: PlatformLocation, useClass: MockPlatformLocation }, AppNavigation] }),
);

it('restores section, community and detail with browser back and forward', () => {
  const navigation = TestBed.inject(AppNavigation),
    location = TestBed.inject(Location);
  navigation.section('properties', 'community-a');
  const list = TestBed.inject(Location).path();
  navigation.detail('details', 'property-a');
  expect(navigation.state().record).toBe('property-a');
  location.back();
  expect(TestBed.inject(Location).path()).toBe(list);
  expect(navigation.state()).toMatchObject({
    section: 'properties',
    community: 'community-a',
    view: 'list',
    record: '',
  });
  location.forward();
  expect(navigation.state()).toMatchObject({ view: 'details', record: 'property-a' });
});
it('uses the parent entry for explicit back without adding a navigation loop', () => {
  const navigation = TestBed.inject(AppNavigation),
    location = TestBed.inject(Location);
  navigation.section('properties', 'community-a');
  navigation.detail('details', 'property-a');
  navigation.detail('edit', 'property-a');
  navigation.up('details', 'property-a');
  expect(navigation.state().view).toBe('details');
  location.back();
  expect(navigation.state().view).toBe('list');
});
it('restores a direct URL and has a local parent fallback without requiring a previous visit', () => {
  const location = TestBed.inject(Location),
    navigation = TestBed.inject(AppNavigation);
  location.go(
    '/?section=settings&community=community-a&view=coefficient-review&record=property-a&panel=history',
  );
  expect(navigation.state()).toMatchObject({
    section: 'settings',
    community: 'community-a',
    record: 'property-a',
    panel: 'history',
  });
  navigation.up('coefficient-review', 'property-a');
  expect(navigation.state().panel).toBe('');
  expect(navigation.state().record).toBe('property-a');
});
it('clears child views on community changes and resets navigation on logout', () => {
  const navigation = TestBed.inject(AppNavigation);
  navigation.section('settings', 'community-a');
  navigation.detail('coefficient-review', 'property-a');
  navigation.panel('edit');
  navigation.section('overview', 'community-b');
  expect(navigation.state()).toEqual({
    section: 'overview',
    community: 'community-b',
    view: 'list',
    record: '',
    panel: '',
  });
  navigation.reset();
  expect(TestBed.inject(Location).path()).toBe('');
});

it('opens legacy expense links in Economia and returns to them with browser back', () => {
  const location = TestBed.inject(Location);
  const navigation = TestBed.inject(AppNavigation);
  location.go(
    '/?section=expenses&community=community-a&view=import-review&record=batch-a&panel=row-a',
  );
  expect(navigation.state()).toEqual({
    section: 'economy',
    community: 'community-a',
    view: 'import-review',
    record: 'batch-a',
    panel: 'row-a',
  });
  navigation.detail('budget');
  expect(location.path()).toContain('section=economy');
  expect(navigation.state()).toMatchObject({ view: 'budget', record: '', panel: '' });
  TestBed.inject(Location).back();
  expect(navigation.state()).toMatchObject({
    section: 'economy',
    view: 'import-review',
    panel: 'row-a',
  });
});

it('opens the dashboard by default and preserves explicit expense links', () => {
  const navigation = TestBed.inject(AppNavigation);
  navigation.section('economy', 'one');
  expect(navigation.state().view).toBe('dashboard');
  navigation.detail('list');
  expect(navigation.state().view).toBe('list');
  TestBed.inject(Location).back();
  expect(navigation.state().view).toBe('dashboard');
  TestBed.inject(Location).go('/?section=expenses&community=one');
  expect(navigation.state().view).toBe('list');
});
