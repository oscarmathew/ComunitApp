/// <reference types="@angular/localize" />
import { People } from './people';
import { Properties } from './properties';
import { CommunityForm } from './community-form';
import { Invitations } from './invitations';
import { HttpErrorResponse } from '@angular/common/http';
import { SessionService, CommunitySummary } from './session.service';
import { ChangeDetectionStrategy, Component, computed, effect, inject, signal } from '@angular/core';
import { ReactiveFormsModule, FormControl, FormGroup, Validators } from '@angular/forms';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ZardButtonComponent } from './shared/button/button.component';
import { UiPreferencesStore } from './ui-preferences.store';

@Component({
  selector: 'app-root',
  imports: [ReactiveFormsModule, ZardButtonComponent, Invitations, CommunityForm, Properties, People],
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
    email: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.email] }),
    password: new FormControl('', { nonNullable: true, validators: [Validators.required] }),
  });
  private readonly preferences = inject(UiPreferencesStore);
  protected readonly selectedCommunity = computed(() => {
    const savedId = this.preferences.lastCommunityId();
    return this.communities().find(({ id }) => id === savedId) ?? this.communities()[0];
  });
  protected readonly community = new FormControl(this.selectedCommunity()?.id ?? '', {
    nonNullable: true,
  });
  protected readonly communityName = computed(() => this.selectedCommunity()?.name);
  protected readonly menuOpen = signal(false);

  constructor() {
    void this.restore();
    this.community.valueChanges.pipe(takeUntilDestroyed()).subscribe((id) => {
      if (this.communities().some((community) => community.id === id)) {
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
        this.session.communities(this.communityPage()), this.session.capabilities(),
      ]);
      const savedId = this.preferences.lastCommunityId();
      if (savedId && !communities.some(item => item.id === savedId)) {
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
    this.communityPage.update(page => Math.max(1, page + delta));
    this.preferences.setLastCommunity('');
    this.busy.set(true);
    await this.restore();
  }

  protected async communitySaved(id: string): Promise<void> {
    this.preferences.setLastCommunity(id);
    await this.restore();
  }

  protected async login(): Promise<void> {
    if (this.loginForm.invalid || this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.session.changeSession('login', this.loginForm.getRawValue());
      this.loginForm.controls.password.reset();
      await this.restore();
    } catch {
      this.error.set($localize`No s'ha pogut iniciar la sessió. Revisa les dades i torna-ho a provar.`);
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
