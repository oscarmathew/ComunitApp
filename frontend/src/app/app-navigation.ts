import { Injectable, inject, signal } from '@angular/core';
import { Location } from '@angular/common';
import { NavigationEnd, Router } from '@angular/router';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';

export type Section =
  | 'overview'
  | 'properties'
  | 'people'
  | 'contacts'
  | 'settings'
  | 'invitations'
  | 'account'
  | 'economy'
  | 'communities'
  | 'users';
export interface NavigationState {
  section: Section;
  community: string;
  view: string;
  record: string;
  panel: string;
}
const sections: Section[] = [
  'overview',
  'properties',
  'people',
  'contacts',
  'settings',
  'invitations',
  'account',
  'users',
  'economy',
  'communities',
];

// The shell owns this adapter. Standalone feature tests/embeddings can omit it.
@Injectable()
export class AppNavigation {
  private readonly router = inject(Router);
  private readonly location = inject(Location);
  private readonly current = signal<NavigationState>(this.read());
  readonly state = this.current.asReadonly();

  constructor() {
    this.router.events.pipe(takeUntilDestroyed()).subscribe((event) => {
      if (event instanceof NavigationEnd) this.current.set(this.read());
    });
  }
  private read(url = this.router.url): NavigationState {
    const query = this.router.parseUrl(url).queryParams;
    const section = query['section'] === 'expenses' ? 'economy' : query['section'];
    return {
      section: sections.includes(section) ? section : 'overview',
      community: typeof query['community'] === 'string' ? query['community'] : '',
      view:
        typeof query['view'] === 'string'
          ? query['view']
          : query['section'] === 'economy'
            ? 'dashboard'
            : 'list',
      record: typeof query['record'] === 'string' ? query['record'] : '',
      panel: typeof query['panel'] === 'string' ? query['panel'] : '',
    };
  }
  private url(state: NavigationState): string {
    return this.router.serializeUrl(
      this.router.createUrlTree(['/'], {
        queryParams: {
          section: state.section === 'overview' ? null : state.section,
          community: state.community || null,
          view:
            state.view === (state.section === 'economy' ? 'dashboard' : 'list') ? null : state.view,
          record: state.record || null,
          panel: state.panel || null,
        },
      }),
    );
  }
  private go(next: NavigationState, replaceUrl = false): void {
    const url = this.url(next);
    if (url === this.router.url) return;
    const previous = this.router.url;
    void this.router.navigateByUrl(url, { replaceUrl, state: { comunitappParent: previous } });
  }
  section(section: Section, community: string, replaceUrl = false): void {
    this.go(
      {
        section,
        community,
        view: section === 'economy' ? 'dashboard' : 'list',
        record: '',
        panel: '',
      },
      replaceUrl,
    );
  }
  detail(view: string, record = '', replaceUrl = false): void {
    const current = this.state();
    if (current.view === view && current.record === record) return;
    this.go({ ...current, view, record, panel: '' }, replaceUrl);
  }
  statementRow(batch: string, row: string): void {
    this.go({ ...this.state(), view: 'import-review', record: batch, panel: row });
  }
  panel(panel: string): void {
    this.go({ ...this.state(), panel });
  }
  up(view = 'list', record = '', panel = ''): void {
    const next = { ...this.state(), view, record, panel };
    if (this.url(next) === this.router.url) return;
    const parent = (this.location.getState() as { comunitappParent?: string })?.comunitappParent;
    if (parent && this.url(this.read(parent)) === this.url(next)) this.location.back();
    else this.go(next, true);
  }
  reset(): void {
    this.go({ section: 'overview', community: '', view: 'list', record: '', panel: '' }, true);
  }
}
