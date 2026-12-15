/// <reference types="@angular/localize" />
import { HttpErrorResponse } from '@angular/common/http';
import {
  ChangeDetectionStrategy,
  Component,
  DestroyRef,
  computed,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBuilding2,
  lucideCheck,
  lucideChevronLeft,
  lucideChevronRight,
  lucideRefreshCw,
  lucideRocket,
} from '@ng-icons/lucide';
import { AllocationRules } from './allocation-rules';
import { apiErrorMessage } from './api-error';
import { AppNavigation } from './app-navigation';
import { BudgetPreview } from './budget-preview';
import { CategoryCatalog } from './category-catalog';
import { CoefficientPolicy } from './coefficient-policy';
import { CoefficientReview } from './coefficient-review';
import { CommunityBoard } from './community-board';
import { CommunityForm } from './community-form';
import { CommunityUsers } from './community-users';
import { DuesPreview } from './dues-preview';
import { ExpenseCategories } from './expense-categories';
import { People } from './people';
import { Properties } from './properties';
import { CommunitySummary, SessionService } from './session.service';
import { SetupBankAccounts } from './setup-bank-accounts';
import { UI_IMPORTS } from './shared/ui-imports';

export type SetupStepState = 'Done' | 'Skipped' | 'Pending';
export interface SetupStep {
  id: string;
  required: boolean;
  state: SetupStepState;
  count: number;
  missing: number;
  detail: string | null;
}
export interface CommunitySetupState {
  communityId: string;
  status: 'Configuring' | 'Active';
  currentStep: string;
  skipped: string[];
  version: number;
  activatedAt: string | null;
  canActivate: boolean;
  steps: SetupStep[];
}

const SUMMARY = 'summary';

@Component({
  selector: 'app-community-setup',
  // Embedded modules run in their self-contained mode instead of driving the shell URL.
  providers: [{ provide: AppNavigation, useValue: null }],
  viewProviders: [
    provideIcons({
      lucideBuilding2,
      lucideCheck,
      lucideChevronLeft,
      lucideChevronRight,
      lucideRefreshCw,
      lucideRocket,
    }),
  ],
  imports: [
    NgIcon,
    AllocationRules,
    BudgetPreview,
    CategoryCatalog,
    CoefficientPolicy,
    CoefficientReview,
    CommunityBoard,
    CommunityForm,
    CommunityUsers,
    DuesPreview,
    ExpenseCategories,
    People,
    Properties,
    SetupBankAccounts,
    ...UI_IMPORTS,
  ],
  templateUrl: './community-setup.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class CommunitySetup {
  readonly community = input.required<CommunitySummary>();
  readonly activated = output<void>();
  readonly communitySaved = output<string>();
  private readonly session = inject(SessionService);
  private request = 0;
  protected readonly setup = signal<CommunitySetupState | null>(null);
  protected readonly current = signal('general');
  protected readonly loading = signal(true);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly notice = signal('');
  protected readonly coefficientView = signal<'policy' | 'review'>('review');
  protected readonly categoryImport = signal(false);
  protected readonly confirming = signal(false);

  protected readonly labels: Record<string, { title: string; description: string }> = {
    general: {
      title: $localize`Dades generals`,
      description: $localize`Revisa el nom i la zona horària de la comunitat.`,
    },
    properties: {
      title: $localize`Finques`,
      description: $localize`Dona d’alta els habitatges, locals i la resta d’elements privatius.`,
    },
    people: {
      title: $localize`Persones i titularitats`,
      description: $localize`Registra els propietaris i vincula’ls a cada finca.`,
    },
    coefficients: {
      title: $localize`Coeficients`,
      description: $localize`Tria el model de coeficients i introdueix el valor de cada finca.`,
    },
    board: {
      title: $localize`Junta`,
      description: $localize`Nomena els càrrecs de la junta de propietaris.`,
    },
    accounts: {
      title: $localize`Comptes bancaris`,
      description: $localize`Identifica els comptes on es reben els moviments de la comunitat.`,
    },
    categories: {
      title: $localize`Categories de despesa`,
      description: $localize`Importa-les del catàleg, d’un Excel o d’un CSV, o crea-les a mà.`,
    },
    rules: {
      title: $localize`Regles de repartiment`,
      description: $localize`Defineix com es reparteix cada partida i les exempcions.`,
    },
    budget: {
      title: $localize`Pressupost`,
      description: $localize`Prepara i aprova el pressupost i el fons de reserva.`,
    },
    dues: {
      title: $localize`Quotes`,
      description: $localize`Configura les quotes i la periodicitat a partir del pressupost.`,
    },
    invitations: {
      title: $localize`Invitacions`,
      description: $localize`Convida els veïns que han de tenir accés digital.`,
    },
    [SUMMARY]: {
      title: $localize`Resum i activació`,
      description: $localize`Revisa els pendents i activa la comunitat quan estigui a punt.`,
    },
  };
  protected readonly stateLabels: Record<SetupStepState, string> = {
    Done: $localize`Fet`,
    Skipped: $localize`Ajornat`,
    Pending: $localize`Pendent`,
  };
  protected readonly requiredLabel = $localize`Obligatori`;
  protected readonly optionalLabel = $localize`Opcional`;

  protected readonly order = computed(() => [
    ...(this.setup()?.steps.map((step) => step.id) ?? []),
    SUMMARY,
  ]);
  protected readonly index = computed(() => Math.max(0, this.order().indexOf(this.current())));
  protected readonly step = computed(() =>
    this.setup()?.steps.find((step) => step.id === this.current()),
  );
  protected readonly completed = computed(
    () => this.setup()?.steps.filter((step) => step.state === 'Done').length ?? 0,
  );
  protected readonly progress = computed(() => {
    const total = this.setup()?.steps.length ?? 0;
    return total ? Math.round((this.completed() / total) * 100) : 0;
  });
  protected readonly missingRequired = computed(
    () => this.setup()?.steps.filter((step) => step.required && step.state !== 'Done') ?? [],
  );
  protected readonly hint = computed(() => {
    const step = this.step();
    if (!step || step.state === 'Done') return '';
    if (step.id === 'people' && step.missing > 0)
      return $localize`Hi ha ${step.missing}:count: finques sense cap titular.`;
    if (step.id === 'budget' && step.detail === 'Draft')
      return $localize`Hi ha un pressupost en esborrany. Cal aprovar-lo per completar aquest pas.`;
    if (step.id === 'coefficients')
      switch (step.detail) {
        case 'ModelRequired':
          return $localize`Primer cal triar el model de coeficients.`;
        case 'NoProperties':
          return $localize`Primer cal donar d’alta les finques.`;
        case 'MissingValues':
          return $localize`Falten coeficients en ${step.missing}:count: finques.`;
        case 'PercentageTotalInvalid':
          return $localize`Els percentatges han de sumar exactament 100.`;
        case 'WeightTotalInvalid':
          return $localize`La suma dels pesos no és vàlida.`;
      }
    return '';
  });

  constructor() {
    inject(DestroyRef).onDestroy(() => this.request++);
    effect(() => {
      this.community().id;
      untracked(() => void this.load(true));
    });
  }

  private path(): string {
    return `/api/communities/${this.community().id}/setup`;
  }

  private async load(resume: boolean): Promise<CommunitySetupState | null> {
    const request = ++this.request;
    if (resume) this.loading.set(true);
    try {
      const result = await this.session.get<CommunitySetupState>(this.path());
      if (request !== this.request) return null;
      this.setup.set(result);
      if (resume) this.show(result.currentStep);
      return result;
    } catch (error) {
      if (request === this.request)
        this.message.set(apiErrorMessage(error, $localize`No s’ha pogut carregar l’assistent.`));
      return null;
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  private show(step: string): void {
    this.current.set(step);
    this.confirming.set(false);
    this.categoryImport.set(false);
    if (step === 'coefficients')
      this.coefficientView.set(
        this.setup()?.steps.find((item) => item.id === step)?.detail === 'ModelRequired'
          ? 'policy'
          : 'review',
      );
  }

  protected async refresh(): Promise<void> {
    if (this.busy()) return;
    this.busy.set(true);
    this.message.set('');
    try {
      await this.load(false);
    } finally {
      this.busy.set(false);
    }
  }

  protected async next(): Promise<void> {
    if (this.busy() || this.current() === SUMMARY) return;
    this.busy.set(true);
    this.message.set('');
    this.notice.set('');
    try {
      const fresh = await this.load(false);
      if (!fresh) return;
      const step = fresh.steps.find((item) => item.id === this.current());
      if (step?.required && step.state !== 'Done') {
        this.message.set($localize`Completa aquest pas obligatori abans de continuar.`);
        return;
      }
      const skipped =
        step && step.state === 'Pending' ? [...fresh.skipped, step.id] : fresh.skipped;
      await this.save(this.order()[this.index() + 1], skipped);
    } finally {
      this.busy.set(false);
    }
  }

  protected async back(): Promise<void> {
    if (this.busy() || this.index() === 0) return;
    await this.goTo(this.order()[this.index() - 1]);
  }

  protected async goTo(step: string): Promise<void> {
    const setup = this.setup();
    if (this.busy() || !setup || step === this.current() || !this.order().includes(step)) return;
    this.busy.set(true);
    this.message.set('');
    this.notice.set('');
    try {
      await this.save(step, setup.skipped);
    } finally {
      this.busy.set(false);
    }
  }

  private async save(step: string, skipped: string[]): Promise<void> {
    const setup = this.setup();
    if (!setup) return;
    const request = this.request;
    try {
      const result = await this.session.post<CommunitySetupState>(
        this.path(),
        { version: setup.version, currentStep: step, skipped: [...new Set(skipped)] },
        'PUT',
      );
      if (request !== this.request) return;
      this.setup.set(result);
      this.show(step);
    } catch (error) {
      if (request !== this.request) return;
      if (error instanceof HttpErrorResponse && error.status === 409) {
        await this.load(true);
        this.notice.set(
          $localize`L’alta s’ha actualitzat des d’una altra sessió. S’ha recuperat l’estat més recent.`,
        );
      } else this.message.set(apiErrorMessage(error, $localize`No s’ha pogut desar el progrés.`));
    }
  }

  protected async activate(): Promise<void> {
    const setup = this.setup();
    if (this.busy() || !setup?.canActivate) return;
    this.busy.set(true);
    this.message.set('');
    this.notice.set('');
    const request = this.request;
    try {
      const result = await this.session.post<CommunitySetupState>(this.path() + '/activate', {
        version: setup.version,
      });
      if (request !== this.request) return;
      this.setup.set(result);
      this.activated.emit();
    } catch (error) {
      if (request !== this.request) return;
      this.confirming.set(false);
      await this.load(false);
      this.message.set(
        error instanceof HttpErrorResponse && error.status === 409
          ? $localize`L’alta s’ha actualitzat des d’una altra sessió. Revisa el resum i torna-ho a provar.`
          : apiErrorMessage(
              error,
              $localize`Encara falten passos obligatoris per activar la comunitat.`,
            ),
      );
    } finally {
      this.busy.set(false);
    }
  }

  protected stepChanged(event: Event): void {
    void this.goTo((event.target as HTMLSelectElement).value);
  }
}
