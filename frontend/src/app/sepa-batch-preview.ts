import {
  Component,
  DestroyRef,
  effect,
  inject,
  input,
  output,
  signal,
  untracked,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { apiErrorMessage } from './api-error';
import { AppNavigation } from './app-navigation';
import { cents } from './budget-execution';
import { money } from './finance-overview';
import { SepaSettingsState } from './sepa-settings';
import { SessionService } from './session.service';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { TablePager } from './shared/list-controls';
import { UI_IMPORTS } from './shared/ui-imports';

interface BatchPreview {
  readyCount: number;
  blockedCount: number;
  total: string;
  items: {
    id: string;
    property: string;
    kind: string;
    propertyName: string;
    payerName: string;
    dueDate: string;
    amount: string;
    mandateReference: string | null;
    maskedIban: string | null;
    blocker: 'missing' | 'ambiguous' | null;
  }[];
}

@Component({
  selector: 'app-sepa-batch-preview',
  imports: [ReactiveFormsModule, CivilDatePipe, TablePager, ...UI_IMPORTS],
  templateUrl: './sepa-batch-preview.html',
})
export class SepaBatchPreview {
  readonly communityId = input.required<string>();
  readonly back = output();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly navigation = inject(AppNavigation, { optional: true });
  protected readonly profile = signal<SepaSettingsState | null>(null);
  private profileRequest = 0;
  protected readonly filters = inject(FormBuilder).nonNullable.group({
    creditorIdentifier: [
      '',
      [Validators.required, Validators.minLength(16), Validators.maxLength(16)],
    ],
    from: ['', Validators.required],
    to: ['', Validators.required],
    collectionDate: ['', Validators.required],
  });
  protected readonly preview = signal<BatchPreview | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly page = signal(1);
  protected readonly pageSize = signal(25);
  private request = 0;

  constructor() {
    this.filters.valueChanges.subscribe(() => {
      this.preview.set(null);
      this.error.set('');
    });
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        ++this.request;
        this.busy.set(false);
        this.filters.reset();
        void this.loadProfile(community);
      });
    });
  }

  // Manual entry stays available while older clients and unconfigured communities need it.
  private async loadProfile(community: string) {
    const request = ++this.profileRequest;
    this.profile.set(null);
    try {
      const profile = await this.session.get<SepaSettingsState>(
        `/api/communities/${community}/sepa-settings`,
      );
      if (
        this.destroy.destroyed ||
        request !== this.profileRequest ||
        community !== this.communityId()
      )
        return;
      this.profile.set(profile);
      const control = this.filters.controls.creditorIdentifier;
      if (profile.creditorIdentifier && !control.value)
        control.setValue(profile.creditorIdentifier);
    } catch {
      // The preview still works with a manually entered creditor.
    }
  }

  protected configureCreditor() {
    this.navigation?.open('settings', this.communityId(), 'sepa');
  }

  protected eur(value: string) {
    return money(cents(value));
  }

  protected async load() {
    if (this.filters.invalid || this.busy()) return;
    const values = this.filters.getRawValue();
    this.preview.set(null);
    this.error.set('');
    if (values.from > values.to || values.to > values.collectionDate) {
      this.error.set(
        $localize`Revisa el període. La data de cobrament ha de ser igual o posterior al final del període.`,
      );
      return;
    }
    const query = new URLSearchParams({
      ...values,
      creditorIdentifier: values.creditorIdentifier.trim().toUpperCase(),
    });
    const community = this.communityId();
    const request = ++this.request;
    this.busy.set(true);
    try {
      const result = await this.session.get<BatchPreview>(
        `/api/communities/${community}/sepa-batches/preview?${query}`,
      );
      if (!this.destroy.destroyed && request === this.request && community === this.communityId()) {
        this.page.set(1);
        this.preview.set(result);
      }
    } catch (error) {
      if (!this.destroy.destroyed && request === this.request && community === this.communityId())
        this.error.set(
          apiErrorMessage(error, $localize`No s’ha pogut preparar la previsualització del lot.`),
        );
    } finally {
      if (!this.destroy.destroyed && request === this.request) this.busy.set(false);
    }
  }
}
