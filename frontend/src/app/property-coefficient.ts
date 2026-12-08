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

interface CoefficientState {
  model: string;
  policyVersion: number;
  version: number;
  value: string | null;
  effectiveFrom: string | null;
}
interface CoefficientHistory {
  id: string;
  model: string;
  policyVersion: number;
  version: number;
  value: string;
  reason: string;
  changedByName: string | null;
  effectiveFrom: string;
}
@Component({
  selector: 'app-property-coefficient',
  imports: [ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './property-coefficient.html',
})
export class PropertyCoefficient {
  readonly communityId = input.required<string>();
  readonly propertyId = input.required<string>();
  readonly propertyName = input.required<string>();
  readonly timeZone = input('UTC');
  readonly back = output<void>();
  readonly backLabel = input($localize`Torna a finques`);
  private readonly session = inject(SessionService);
  private readonly navigation = inject(AppNavigation, { optional: true });
  private readonly locale = inject(LOCALE_ID);
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly state = signal<CoefficientState | null>(null);
  protected readonly mode = signal<'view' | 'edit' | 'history'>('view');
  protected readonly history = signal<CoefficientHistory[]>([]);
  protected readonly page = signal(1);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly form = new FormGroup({
    value: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^[0-9]{1,22}([.,][0-9]{1,6})?$/)],
    }),
    reason: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.maxLength(1000)],
    }),
  });
  protected readonly administratorLabel = $localize`Compte d’administració`;
  private request = 0;
  private context() {
    return `${this.communityId()}/${this.propertyId()}`;
  }
  private path(context = this.context()) {
    const [community, property] = context.split('/');
    return `/api/communities/${community}/properties/${property}/coefficient`;
  }
  protected label(model: string) {
    return model === 'Percentage' ? $localize`Percentatge` : $localize`Pes relatiu`;
  }
  protected display(value: string) {
    return value.replace('.', ',');
  }
  protected instant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }
  protected get invalidChange() {
    return this.form.invalid || !this.form.controls.reason.value.trim();
  }
  constructor() {
    effect(() => {
      const context = this.context();
      untracked(() => {
        this.mode.set('view');
        this.form.reset({ value: '', reason: '' });
        this.history.set([]);
        this.page.set(1);
        void this.load(context);
      });
    });
    effect(() => {
      const route = this.navigation?.state();
      const community = this.communityId();
      const state = this.state();
      untracked(() => {
        if (
          !route ||
          route.section !== 'settings' ||
          route.community !== community ||
          route.record !== this.propertyId() ||
          route.view !== 'coefficient-review' ||
          !state
        )
          return;
        if (route.panel === 'edit' && this.mode() !== 'edit') this.edit();
        else if (route.panel === 'history' && this.mode() !== 'history') this.showHistory();
        else if (!route.panel && this.mode() !== 'view') this.cancel();
      });
    });
  }

  private async load(context = this.context()) {
    const request = ++this.request;
    this.loading.set(true);
    this.state.set(null);
    this.message.set('');
    try {
      const state = await this.session.get<CoefficientState>(this.path(context));
      if (request !== this.request || context !== this.context()) return false;
      this.state.set(state);
      return true;
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’ha pogut carregar el coeficient.`);
      return false;
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected edit() {
    const state = this.state();
    if (!state || !state.policyVersion || this.busy()) return;
    this.form.reset({ value: state.value === null ? '' : this.display(state.value), reason: '' });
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
    this.form.reset({ value: '', reason: '' });
    this.message.set('');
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
    const context = this.context();
    this.loading.set(true);
    this.history.set([]);
    this.message.set('');
    try {
      const rows = await this.session.get<CoefficientHistory[]>(
        this.path(context) + `/history?page=${this.page()}&pageSize=50`,
      );
      if (request === this.request && context === this.context()) this.history.set(rows);
    } catch {
      if (request === this.request)
        this.message.set($localize`No s’ha pogut carregar l’historial del coeficient.`);
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }
  protected async save() {
    const state = this.state();
    if (
      !state ||
      !state.policyVersion ||
      this.mode() !== 'edit' ||
      this.busy() ||
      this.invalidChange
    )
      return;
    const context = this.context();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.path(context),
        {
          value: this.form.controls.value.value.replace(',', '.'),
          reason: this.form.controls.reason.value.trim(),
          version: state.version,
          policyVersion: state.policyVersion,
        },
        'PUT',
      );
      if (context !== this.context()) return;
      this.mode.set('view');
      this.closePanel();
      if (await this.load(context)) this.message.set($localize`Coeficient desat amb historial.`);
    } catch (error) {
      if (context === this.context())
        this.message.set(
          apiErrorMessage(
            error,
            $localize`No s’ha pogut desar el coeficient. Revisa el valor, el model i els permisos.`,
          ),
        );
    } finally {
      this.busy.set(false);
    }
  }
}
