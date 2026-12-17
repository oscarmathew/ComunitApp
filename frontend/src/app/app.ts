import { CommunitySettings } from './community-settings';
import { CommunitySetup } from './community-setup';
import { CommunityUsers } from './community-users';
/// <reference types="@angular/localize" />
import { GlobalCommunities } from './global-communities';
import { ExpenseWorkspace } from './expense-workspace';
import { People } from './people';
import { Contacts } from './contacts';
import { Properties } from './properties';
import { Invitations } from './invitations';
import { PasswordRecovery } from './password-recovery';
import { AccountSecurity } from './account-security';
import { HttpErrorResponse } from '@angular/common/http';
import { SessionService, CommunitySummary } from './session.service';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
  untracked,
} from '@angular/core';
import { ReactiveFormsModule, FormControl, FormGroup, Validators } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBuilding2,
  lucideMenu,
  lucideLogOut,
  lucideGlobe,
  lucideShieldCheck,
  lucideLayoutDashboard,
  lucideHouse,
  lucideUsers,
  lucideSettings,
  lucideWallet,
  lucideUserPlus,
  lucideContact,
  lucideHourglass,
} from '@ng-icons/lucide';
import { ZardAlertComponent } from './shared/alert';
import { ZardBadgeComponent } from './shared/badge';
import { ZardButtonComponent } from './shared/button';
import {
  ZardCardComponent,
  ZardCardContentComponent,
  ZardCardFooterComponent,
  ZardCardHeaderComponent,
} from './shared/card';
import { ZardFieldComponent, ZardFieldErrorComponent } from './shared/field';
import { ZardInputComponent } from './shared/input';
import { ZardNativeSelectDirective } from './shared/native-select';
import { UiPreferencesStore } from './ui-preferences.store';

import { AppNavigation, Section } from './app-navigation';

@Component({
  selector: 'app-root',
  providers: [AppNavigation],
  imports: [
    ReactiveFormsModule,
    NgIcon,
    ZardAlertComponent,
    ZardBadgeComponent,
    ZardButtonComponent,
    ZardCardComponent,
    ZardCardContentComponent,
    ZardCardFooterComponent,
    ZardCardHeaderComponent,
    ZardFieldComponent,
    ZardFieldErrorComponent,
    ZardInputComponent,
    ZardNativeSelectDirective,
    Invitations,
    CommunitySettings,
    CommunitySetup,
    PasswordRecovery,
    AccountSecurity,
    CommunityUsers,
    Properties,
    People,
    Contacts,
    ExpenseWorkspace,
    GlobalCommunities,
  ],
  viewProviders: [
    provideIcons({
      lucideBuilding2,
      lucideMenu,
      lucideLogOut,
      lucideGlobe,
      lucideShieldCheck,
      lucideLayoutDashboard,
      lucideHouse,
      lucideUsers,
      lucideSettings,
      lucideWallet,
      lucideUserPlus,
      lucideContact,
      lucideHourglass,
    }),
  ],
  templateUrl: './app.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  private readonly session = inject(SessionService);
  private readonly history = inject(AppNavigation);
  protected readonly canCreateCommunity = signal(false);
  protected readonly twoFactorSetupRequired = signal(false);
  protected readonly twoFactorStep = signal(false);
  protected readonly useRecoveryCode = signal(false);
  protected readonly twoFactorCode = new FormControl('', {
    nonNullable: true,
    validators: [Validators.required, Validators.maxLength(32)],
  });
  protected readonly twoFactorForm = new FormGroup({ code: this.twoFactorCode });
  protected readonly communityPage = signal(1);
  protected readonly communities = signal<CommunitySummary[]>([]);
  protected readonly signedIn = signal(false);
  protected readonly busy = signal(true);
  protected readonly error = signal('');
  protected readonly notice = signal('');
  protected readonly entryPanel = signal<'recovery' | 'invitation' | null>(
    new URLSearchParams(window.location.search).has('password-reset') ? 'recovery' : null,
  );
  protected readonly loginForm = new FormGroup({
    email: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.email],
    }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });
  private readonly preferences = inject(UiPreferencesStore);
  protected readonly selectedCommunity = computed<CommunitySummary | undefined>(() => {
    const savedId = this.history.state().community || this.preferences.lastCommunityId();
    return this.communities().find(({ id }) => id === savedId) ?? this.communities()[0];
  });
  protected readonly community = new FormControl(this.selectedCommunity()?.id ?? '', {
    nonNullable: true,
  });
  protected readonly communityName = computed(() => this.selectedCommunity()?.name);
  protected readonly menuOpen = signal(false);
  protected readonly activeSection = signal<Section>('overview');
  // A community in setup opens the onboarding wizard instead of its sections (ADR 0042/0049).
  // Global catalog and invitation acceptance stay reachable so users can leave it.
  protected readonly setupCommunity = computed(() => {
    const selected = this.selectedCommunity();
    const section = this.activeSection();
    return this.signedIn() &&
      !this.twoFactorSetupRequired() &&
      selected?.setupStatus === 'Configuring' &&
      section !== 'communities' &&
      section !== 'invitations'
      ? selected
      : undefined;
  });
  protected readonly communityMode = signal<
    'view' | 'edit' | 'coefficient-policy' | 'coefficient-review' | 'board' | 'sepa'
  >('view');
  protected readonly noCommunityLabel = $localize`Sense comunitat assignada`;
  protected readonly administratorLabel = $localize`Administració`;
  protected readonly memberLabel = $localize`Consulta`;
  protected readonly navigation = computed(() => {
    const items: { id: Section; label: string; icon: string; description: string }[] = [
      {
        id: 'overview',
        label: $localize`Inici`,
        icon: 'lucideLayoutDashboard',
        description: $localize`El teu espai de comunitat.`,
      },
    ];
    if (this.selectedCommunity())
      items.push({
        id: 'properties',
        label: $localize`Finques`,
        icon: 'lucideHouse',
        description: $localize`Consulta i gestiona els habitatges i locals.`,
      });
    if (this.selectedCommunity()?.canInvite)
      items.push({
        id: 'people',
        label: $localize`Veïns`,
        icon: 'lucideUsers',
        description: $localize`Fitxes dels veïns, finques i accés digital opcional.`,
      });
    if (this.selectedCommunity())
      items.push({
        id: 'contacts',
        label: $localize`Contactes`,
        icon: 'lucideContact',
        description: $localize`Professionals i serveis de confiança de la comunitat.`,
      });
    if (this.selectedCommunity()?.canInvite)
      items.push({
        id: 'economy',
        label: $localize`Economia`,
        icon: 'lucideWallet',
        description: $localize`Gestiona despeses, pressupostos, derrames i extractes bancaris.`,
      });
    if (this.selectedCommunity()?.canInvite)
      items.push({
        id: 'settings',
        label: $localize`Configuració`,
        icon: 'lucideSettings',
        description: $localize`Configura les dades de la comunitat activa.`,
      });
    if (this.canCreateCommunity())
      items.push({
        id: 'communities',
        label: $localize`Comunitats`,
        icon: 'lucideBuilding2',
        description: $localize`Catàleg i administració global de comunitats.`,
      });
    items.push({
      id: 'account',
      label: $localize`Seguretat del compte`,
      icon: 'lucideShieldCheck',
      description: $localize`Gestiona la verificació en dos passos del teu compte.`,
    });
    items.push({
      id: 'invitations',
      label: $localize`Accepta una invitació`,
      icon: 'lucideUserPlus',
      description: $localize`Incorpora una comunitat al teu compte amb una invitació privada.`,
    });
    return items;
  });
  protected readonly invitationLabel = $localize`Accepta una invitació`;
  protected readonly communityNavigation = computed(() =>
    this.navigation().filter(
      (item) => item.id !== 'communities' && item.id !== 'invitations' && item.id !== 'account',
    ),
  );
  protected readonly globalLabel = $localize`Administració global`;
  protected readonly sectionTitle = computed(
    () => this.navigation().find((item) => item.id === this.activeSection())?.label ?? '',
  );
  protected readonly sectionDescription = computed(() =>
    this.activeSection() === 'overview'
      ? $localize`Benvingut al teu espai. Tria una secció del menú per començar.`
      : (this.navigation().find((item) => item.id === this.activeSection())?.description ?? ''),
  );

  protected openCommunity(community: CommunitySummary): void {
    if (!this.communities().some((item) => item.id === community.id))
      this.communities.update((items) => [...items, community]);
    this.preferences.setLastCommunity(community.id);
    this.community.setValue(community.id, { emitEvent: false });
    this.history.section('overview', community.id);
    this.menuOpen.set(false);
  }

  protected navigate(section: Section): void {
    if (!this.navigation().some((item) => item.id === section)) return;
    this.notice.set('');
    this.communityMode.set('view');
    this.activeSection.set(section);
    this.menuOpen.set(false);
    this.history.section(section, this.selectedCommunity()?.id ?? '');
  }

  protected settingsView(
    view: 'view' | 'edit' | 'coefficient-policy' | 'coefficient-review' | 'board' | 'sepa',
  ): void {
    this.communityMode.set(view);
    if (view === 'view') this.history.up();
    else this.history.detail(view);
  }

  constructor() {
    void this.restoreAtStartup();
    effect(() => {
      if (!this.navigation().some((item) => item.id === this.activeSection()))
        this.activeSection.set('overview');
    });
    this.community.valueChanges.pipe(takeUntilDestroyed()).subscribe((id) => {
      if (this.communities().some((community) => community.id === id)) {
        this.communityMode.set('view');
        this.preferences.setLastCommunity(id);
        this.history.section('overview', id);
      }
    });
    effect(() => {
      const route = this.history.state();
      const signedIn = this.signedIn();
      const communities = this.communities();
      const allowedSections = this.navigation();
      untracked(() => {
        if (!signedIn) return;
        if (route.community && communities.some((item) => item.id === route.community))
          this.preferences.setLastCommunity(route.community);
        const selected = this.selectedCommunity();
        if (
          (route.community && selected?.id !== route.community) ||
          !allowedSections.some((item) => item.id === route.section)
        ) {
          this.history.section('overview', selected?.id ?? '', true);
          this.activeSection.set('overview');
          return;
        }
        this.activeSection.set(route.section);
        this.communityMode.set(
          route.section === 'settings' &&
            (route.view === 'edit' ||
              route.view === 'coefficient-policy' ||
              route.view === 'coefficient-review' ||
              route.view === 'board' ||
              route.view === 'sepa')
            ? route.view
            : 'view',
        );
        this.menuOpen.set(false);
      });
    });
    effect(() => {
      const id = this.selectedCommunity()?.id ?? '';
      if (this.community.value !== id) {
        this.community.setValue(id, { emitEvent: false });
      }
    });
  }
  // The API may still be starting when the page loads (e.g. both launched together in development).
  private async restoreAtStartup(): Promise<void> {
    for (let attempt = 0; attempt < 5; attempt++) {
      await this.restore();
      if (!this.error()) return;
      this.error.set('');
      this.busy.set(true);
      await new Promise((resolve) => setTimeout(resolve, 2000));
    }
    await this.restore();
  }

  protected async restore(): Promise<void> {
    try {
      const [communities, capabilities] = await Promise.all([
        this.session.communities(this.communityPage()),
        this.session.capabilities(),
      ]);
      const savedId = this.history.state().community || this.preferences.lastCommunityId();
      if (savedId && !communities.some((item) => item.id === savedId)) {
        try {
          const selected = await this.session.get<CommunitySummary>('/api/communities/' + savedId);
          if (selected?.id) communities.push(selected);
        } catch (error) {
          if (!(error instanceof HttpErrorResponse && [400, 403, 404].includes(error.status)))
            throw error;
        }
      }
      this.communities.set(communities);
      this.canCreateCommunity.set(capabilities.canCreateCommunity);
      this.twoFactorSetupRequired.set(capabilities.twoFactorSetupRequired === true);
      this.signedIn.set(true);
    } catch (error) {
      this.communities.set([]);
      this.signedIn.set(false);
      if (!(error instanceof HttpErrorResponse && error.status === 401)) {
        this.error.set($localize`No s'ha pogut connectar. Torna-ho a provar.`);
      }
    } finally {
      this.busy.set(false);
    }
  }

  protected async changeCommunityPage(delta: number): Promise<void> {
    this.communityPage.update((page) => Math.max(1, page + delta));
    this.preferences.setLastCommunity('');
    this.busy.set(true);
    await this.restore();
  }

  protected async communitySaved(id: string): Promise<void> {
    this.preferences.setLastCommunity(id);
    await this.restore();
    this.communityMode.set('view');
    this.history.up();
  }

  protected async setupActivated(): Promise<void> {
    await this.restore();
    this.history.section('overview', this.selectedCommunity()?.id ?? '', true);
    this.notice.set($localize`Comunitat activada. Ja és accessible per als seus membres.`);
  }

  protected async login(): Promise<void> {
    if (this.loginForm.invalid || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const result = await this.session.post<{ twoFactorRequired?: boolean } | null>(
        '/api/session/login',
        this.loginForm.getRawValue(),
      );
      this.loginForm.controls.password.reset();
      if (result?.twoFactorRequired) {
        this.twoFactorCode.reset();
        this.useRecoveryCode.set(false);
        this.twoFactorStep.set(true);
        return;
      }
      await this.restore();
    } catch {
      this.error.set(
        $localize`No s'ha pogut iniciar la sessió. Revisa les dades i torna-ho a provar.`,
      );
    } finally {
      this.busy.set(false);
    }
  }

  protected async completeTwoFactor(): Promise<void> {
    if (this.twoFactorCode.invalid || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    const value = this.twoFactorCode.value;
    try {
      await this.session.post(
        '/api/session/two-factor',
        this.useRecoveryCode() ? { recoveryCode: value } : { code: value },
      );
      this.twoFactorStep.set(false);
      this.twoFactorCode.reset();
      await this.restore();
    } catch {
      this.error.set($localize`El codi no és vàlid o ha caducat. Torna-ho a provar.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected cancelTwoFactor(): void {
    this.twoFactorStep.set(false);
    this.twoFactorCode.reset();
    this.error.set('');
  }

  protected async logout(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.session.changeSession('logout');
      this.communities.set([]);
      this.signedIn.set(false);
      this.menuOpen.set(false);
      this.history.reset();
    } catch {
      this.error.set($localize`No s'ha pogut tancar la sessió. Torna-ho a provar.`);
    } finally {
      this.busy.set(false);
    }
  }
}
