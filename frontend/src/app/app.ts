/// <reference types="@angular/localize" />
import { GlobalCommunities } from './global-communities';
import { ExpenseCategories } from './expense-categories';
import { CoefficientPolicy } from './coefficient-policy';
import { People } from './people';
import { Properties } from './properties';
import { CommunityForm } from './community-form';
import { Invitations } from './invitations';
import { HttpErrorResponse } from '@angular/common/http';
import { SessionService, CommunitySummary } from './session.service';
import {
  ChangeDetectionStrategy,
  Component,
  computed,
  effect,
  inject,
  signal,
} from '@angular/core';
import { ReactiveFormsModule, FormControl, FormGroup, Validators } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { NgIcon, provideIcons } from '@ng-icons/core';
import {
  lucideBuilding2,
  lucideMenu,
  lucideLogOut,
  lucideGlobe,
  lucideArrowRight,
  lucideShieldCheck,
  lucideLayoutDashboard,
  lucideHouse,
  lucideUsers,
  lucideSettings,
  lucideTags,
  lucideUserPlus,
} from '@ng-icons/lucide';
import { UI_IMPORTS } from './shared/ui-imports';
import { UiPreferencesStore } from './ui-preferences.store';

type Section =
  'overview' | 'properties' | 'people' | 'settings' | 'invitations' | 'expenses' | 'communities';

@Component({
  selector: 'app-root',
  imports: [
    ReactiveFormsModule,
    NgIcon,
    ...UI_IMPORTS,
    Invitations,
    CommunityForm,
    Properties,
    People,
    CoefficientPolicy,
    ExpenseCategories,
    GlobalCommunities,
  ],
  viewProviders: [
    provideIcons({
      lucideBuilding2,
      lucideMenu,
      lucideLogOut,
      lucideGlobe,
      lucideArrowRight,
      lucideShieldCheck,
      lucideLayoutDashboard,
      lucideHouse,
      lucideUsers,
      lucideSettings,
      lucideTags,
      lucideUserPlus,
    }),
  ],
  templateUrl: './app.html',
  changeDetection: ChangeDetectionStrategy.OnPush,
})
export class App {
  private readonly session = inject(SessionService);
  protected readonly canCreateCommunity = signal(false);
  protected readonly communityPage = signal(1);
  protected readonly communities = signal<CommunitySummary[]>([]);
  protected readonly signedIn = signal(false);
  protected readonly busy = signal(true);
  protected readonly error = signal('');
  protected readonly loginForm = new FormGroup({
    email: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.email],
    }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });
  private readonly preferences = inject(UiPreferencesStore);
  protected readonly selectedCommunity = computed<CommunitySummary | undefined>(() => {
    const savedId = this.preferences.lastCommunityId();
    return this.communities().find(({ id }) => id === savedId) ?? this.communities()[0];
  });
  protected readonly community = new FormControl(this.selectedCommunity()?.id ?? '', {
    nonNullable: true,
  });
  protected readonly communityName = computed(() => this.selectedCommunity()?.name);
  protected readonly menuOpen = signal(false);
  protected readonly activeSection = signal<Section>('overview');
  protected readonly communityMode = signal<'view' | 'edit' | 'coefficient-policy'>('view');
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
        label: $localize`Persones`,
        icon: 'lucideUsers',
        description: $localize`Organitza les fitxes i les dades de contacte.`,
      });
    if (this.selectedCommunity()?.canInvite)
      items.push({
        id: 'expenses',
        label: $localize`Despeses`,
        icon: 'lucideTags',
        description: $localize`Defineix les categories de despesa de la comunitat.`,
      });
    items.push({
      id: 'invitations',
      label: $localize`Invitacions`,
      icon: 'lucideUserPlus',
      description: $localize`Gestiona les invitacions d’accés a la comunitat.`,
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
    return items;
  });
  protected readonly communityNavigation = computed(() =>
    this.navigation().filter((item) => item.id !== 'communities'),
  );
  protected readonly globalLabel = $localize`Administració global`;
  protected readonly sectionTitle = computed(
    () => this.navigation().find((item) => item.id === this.activeSection())?.label ?? '',
  );
  protected readonly sectionDescription = computed(() =>
    this.activeSection() === 'overview'
      ? $localize`Benvingut al teu espai. Tria una secció per començar.`
      : (this.navigation().find((item) => item.id === this.activeSection())?.description ?? ''),
  );

  protected openCommunity(community: CommunitySummary): void {
    if (!this.communities().some((item) => item.id === community.id))
      this.communities.update((items) => [...items, community]);
    this.community.setValue(community.id);
    this.navigate('overview');
  }

  protected navigate(section: Section): void {
    if (!this.navigation().some((item) => item.id === section)) return;
    this.communityMode.set('view');
    this.activeSection.set(section);
    this.menuOpen.set(false);
  }

  constructor() {
    void this.restore();
    effect(() => {
      if (!this.navigation().some((item) => item.id === this.activeSection()))
        this.activeSection.set('overview');
    });
    this.community.valueChanges.pipe(takeUntilDestroyed()).subscribe((id) => {
      if (this.communities().some((community) => community.id === id)) {
        this.communityMode.set('view');
        this.preferences.setLastCommunity(id);
      }
    });
    effect(() => {
      const id = this.selectedCommunity()?.id ?? '';
      if (this.community.value !== id) {
        this.community.setValue(id, { emitEvent: false });
      }
    });
  }
  protected async restore(): Promise<void> {
    try {
      const [communities, capabilities] = await Promise.all([
        this.session.communities(this.communityPage()),
        this.session.capabilities(),
      ]);
      const savedId = this.preferences.lastCommunityId();
      if (savedId && !communities.some((item) => item.id === savedId)) {
        try {
          const selected = await this.session.get<CommunitySummary>('/api/communities/' + savedId);
          if (selected?.id) communities.push(selected);
        } catch (error) {
          if (!(error instanceof HttpErrorResponse && error.status === 404)) throw error;
        }
      }
      this.communities.set(communities);
      this.canCreateCommunity.set(capabilities.canCreateCommunity);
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
  }

  protected async login(): Promise<void> {
    if (this.loginForm.invalid || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.session.changeSession('login', this.loginForm.getRawValue());
      this.activeSection.set('overview');
      this.loginForm.controls.password.reset();
      await this.restore();
    } catch {
      this.error.set(
        $localize`No s'ha pogut iniciar la sessió. Revisa les dades i torna-ho a provar.`,
      );
    } finally {
      this.busy.set(false);
    }
  }

  protected async logout(): Promise<void> {
    this.busy.set(true);
    this.error.set('');
    try {
      await this.session.changeSession('logout');
      this.communities.set([]);
      this.signedIn.set(false);
      this.menuOpen.set(false);
    } catch {
      this.error.set($localize`No s'ha pogut tancar la sessió. Torna-ho a provar.`);
    } finally {
      this.busy.set(false);
    }
  }
}
