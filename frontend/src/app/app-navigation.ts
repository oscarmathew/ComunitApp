import { DestroyRef, Injectable, inject, signal } from '@angular/core';
import { Location } from '@angular/common';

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
  private readonly location = inject(Location);
  private readonly current = signal<NavigationState>(this.read(this.location.path(true)));
  readonly state = this.current.asReadonly();

  constructor() {
    const unsubscribe = this.location.onUrlChange((url) => this.current.set(this.read(url)));
    inject(DestroyRef).onDestroy(unsubscribe);
  }

  private read(url: string): NavigationState {
    const [path] = url.split('#', 1);
    const queryStart = path.indexOf('?');
    const query = new URLSearchParams(queryStart === -1 ? '' : path.slice(queryStart + 1));
    const value = (key: string) => {
      const values = query.getAll(key);
      return values.length === 1 ? values[0] : undefined;
    };
    const requestedSection = value('section');
    const section = sections.find((item) => item === requestedSection);
    return {
      section: requestedSection === 'expenses' ? 'economy' : (section ?? 'overview'),
      community: value('community') ?? '',
      view: value('view') ?? (requestedSection === 'economy' ? 'dashboard' : 'list'),
      record: value('record') ?? '',
      panel: value('panel') ?? '',
    };
  }

  private url(state: NavigationState): string {
    const query = new URLSearchParams();
    if (state.section !== 'overview') query.set('section', state.section);
    if (state.community) query.set('community', state.community);
    if (state.view !== (state.section === 'economy' ? 'dashboard' : 'list')) {
      query.set('view', state.view);
    }
    if (state.record) query.set('record', state.record);
    if (state.panel) query.set('panel', state.panel);
    return query.size ? `/?${query}` : '/';
  }

  private go(next: NavigationState, replaceUrl = false): void {
    const url = this.url(next);
    const previous = this.location.path(true);
    if (this.location.normalize(url) === this.location.normalize(previous)) return;
    const historyState = { comunitappParent: previous };
    if (replaceUrl) this.location.replaceState(url, '', historyState);
    else this.location.go(url, '', historyState);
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
  open(section: Section, community: string, view: string): void {
    this.go({ section, community, view, record: '', panel: '' });
  }
  statementRow(batch: string, row: string): void {
    this.go({ ...this.state(), view: 'import-review', record: batch, panel: row });
  }
  panel(panel: string): void {
    this.go({ ...this.state(), panel });
  }
  up(view = 'list', record = '', panel = ''): void {
    const next = { ...this.state(), view, record, panel };
    const currentUrl = this.location.normalize(this.location.path(true));
    if (this.location.normalize(this.url(next)) === currentUrl) return;
    const parent = (this.location.getState() as { comunitappParent?: string })?.comunitappParent;
    if (typeof parent === 'string' && this.url(this.read(parent)) === this.url(next))
      this.location.back();
    else this.go(next, true);
  }
  reset(): void {
    this.go({ section: 'overview', community: '', view: 'list', record: '', panel: '' }, true);
  }
}
