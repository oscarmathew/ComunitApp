/// <reference types="@angular/localize" />
import { AppNavigation } from './app-navigation';
import {
  Component,
  computed,
  effect,
  inject,
  input,
  LOCALE_ID,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { UI_IMPORTS } from './shared/ui-imports';
import { communityClock } from './shared/community-clock';
import { SessionService } from './session.service';
import { apiErrorMessage } from './api-error';

type Model = 'Percentage' | 'RelativeWeight';
interface PolicyState {
  model: Model;
  version: number;
  effectiveFrom: string | null;
  reason: string | null;
}
interface PolicyRevision {
  id: string;
  model: Model;
  version: number;
  effectiveFrom: string;
  reason: string;
  changedByName: string | null;
}

@Component({
  selector: 'app-coefficient-policy',
  imports: [ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './coefficient-policy.html',
})
export class CoefficientPolicy {
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  readonly back = output<void>();
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private readonly locale = inject(LOCALE_ID);
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly state = signal<PolicyState | null>(null);
  protected readonly mode = signal<'view' | 'edit' | 'history'>('view');
  protected readonly history = signal<PolicyRevision[]>([]);
  protected readonly page = signal(1);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly percentageLabel = $localize`Percentatges`;
  protected readonly weightLabel = $localize`Pesos relatius`;
  protected readonly actorLabel = $localize`Compte d’administració`;
  private request = 0;
  protected readonly form = new FormGroup({
    model: new FormControl<Model>('Percentage', { nonNullable: true }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000)],
    }),
  });

  constructor() {
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        this.mode.set('view');
        this.form.reset({ model: 'Percentage', reason: '' });
        this.history.set([]);
        this.page.set(1);
        void this.load(community);
      });
    });
  }
  private path(community = this.communityId()) {
    return `/api/communities/${community}/coefficient-policy`;
    effect(() => {
      const route = this.navigation?.state();
      const community = this.communityId();
      const state = this.state();
      untracked(() => {
        if (
          !route ||
          route.section !== 'settings' ||
          route.community !== community ||
          route.view !== 'coefficient-policy' ||
          !state
        )
          return;
        if (route.panel === 'edit' && this.mode() !== 'edit') this.edit();
        else if (route.panel === 'history' && this.mode() !== 'history') this.showHistory();
        else if (!route.panel && this.mode() !== 'view') this.cancel();
      });
    });
  }

  protected formatInstant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }
  protected label(value: Model) {
    return value === 'Percentage' ? this.percentageLabel : this.weightLabel;
  }
  protected get invalidChange() {
    return (
      this.form.invalid ||
      !this.form.controls.reason.value.trim() ||
      (this.state()!.version > 0 && this.form.controls.model.value === this.state()!.model)
    );
  }

  private async load(community = this.communityId()): Promise<boolean> {
    const request = ++this.request;
    this.loading.set(true);
    this.state.set(null);
    this.message.set('');
    try {
      const state = await this.session.get<PolicyState>(this.path(community));
      if (request !== this.request || community !== this.communityId()) return false;
      this.state.set(state);
      return true;
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’ha pogut carregar la configuració dels coeficients.`);
      return false;
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected edit() {
    const state = this.state();
    if (!state || this.busy()) return;
    this.form.reset({ model: state.model, reason: '' });
    this.message.set('');
    this.mode.set('edit');
    this.navigation?.panel('edit');
  }

  private closePanel(): void {
    const route = this.navigation?.state();
    if (route) this.navigation?.up(route.view, route.record);
  }

  protected cancel() {
    this.closePanel();
    this.mode.set('view');
    this.message.set('');
    this.form.reset({ model: this.state()?.model ?? 'Percentage', reason: '' });
  }
  protected reload() {
    this.closePanel();
    this.mode.set('view');
    void this.load();
  }
  protected showHistory() {
    this.mode.set('history');
    this.navigation?.panel('history');
    this.page.set(1);
    this.message.set('');
    void this.loadHistory();
  }
  protected changePage(delta: number) {
    this.page.update((page) => Math.max(1, page + delta));
    void this.loadHistory();
  }
  private async loadHistory() {
    const request = ++this.request;
    const community = this.communityId();
    this.loading.set(true);
    this.history.set([]);
    try {
      const rows = await this.session.get<PolicyRevision[]>(
        this.path() + `/history?page=${this.page()}&pageSize=50`,
      );
      if (request === this.request && community === this.communityId()) this.history.set(rows);
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’ha pogut carregar l’historial de configuració.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected async save() {
    const state = this.state();
    if (!state || this.busy() || this.mode() !== 'edit' || this.invalidChange) return;
    const community = this.communityId();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.path(),
        {
          model: this.form.controls.model.value,
          reason: this.form.controls.reason.value.trim(),
          version: state.version,
        },
        'PUT',
      );
      if (community !== this.communityId()) return;
      this.mode.set('view');
      this.closePanel();
      if (await this.load(community))
        this.message.set($localize`Configuració desada. El canvi queda registrat a l’historial.`);
    } catch (error) {
      if (community === this.communityId())
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut desar la configuració. Revisa les dades i els permisos.`,
          ),
        );
    } finally {
      this.busy.set(false);
    }
  }
}
