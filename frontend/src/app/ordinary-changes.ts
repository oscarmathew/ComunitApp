import {
  Component,
  DestroyRef,
  inject,
  input,
  LOCALE_ID,
  OnInit,
  output,
  signal,
} from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { communityClock } from './shared/community-clock';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';

type Action = 'Correct' | 'Cancel' | 'Reissue';
interface Review {
  version: number;
  cancelled: boolean;
  blocked: boolean;
  ownershipId: string;
  payerName: string;
  dueDate: string;
  amount: string;
  propertyName: string;
  options: { id: string; name: string; from: string; to: string | null }[];
  history: {
    version: number;
    action: Action | 'Issue';
    payerName: string;
    reason: string | null;
    actor: string;
    recordedAt: string;
  }[];
}

@Component({
  selector: 'app-ordinary-changes',
  imports: [ReactiveFormsModule, CivilDatePipe, ...UI_IMPORTS],
  templateUrl: './ordinary-changes.html',
})
export class OrdinaryChanges implements OnInit {
  readonly communityId = input.required<string>();
  readonly receiptId = input.required<string>();
  readonly timeZone = input.required<string>();
  readonly saved = output<void>();
  readonly closed = output<void>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly locale = inject(LOCALE_ID);
  protected readonly data = signal<Review | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly action = signal<Action | null>(null);
  protected readonly form = inject(FormBuilder).nonNullable.group({
    ownershipId: [''],
    reason: ['', [Validators.required, Validators.pattern(/\S/), Validators.maxLength(1000)]],
  });
  protected readonly labels = {
    Issue: $localize`Emissió`,
    Correct: $localize`Canvi de pagador`,
    Cancel: $localize`Anul·lació`,
    Reissue: $localize`Nova emissió`,
  };
  protected readonly confirm = {
    Correct: $localize`Confirma el canvi de pagador`,
    Cancel: $localize`Confirma l’anul·lació`,
    Reissue: $localize`Confirma la nova emissió`,
  };
  private signature = '';
  private requestId = '';
  private get path() {
    return `/api/communities/${this.communityId()}/receipts/ordinary/${this.receiptId()}/changes`;
  }
  protected instant(value: string) {
    return communityClock(this.locale, this.timeZone()).formatter.format(new Date(value));
  }
  ngOnInit() {
    void this.load();
  }
  protected async load() {
    if (this.busy()) return;
    this.busy.set(true);
    this.error.set('');
    this.action.set(null);
    this.data.set(null);
    try {
      this.data.set(await this.session.get<Review>(this.path));
    } catch {
      this.error.set($localize`No s’ha pogut consultar el rebut.`);
    } finally {
      this.busy.set(false);
    }
  }
  protected canCorrect(r: Review) {
    return r.options.some((p) => p.id !== r.ownershipId);
  }
  protected choose(action: Action | null) {
    if (this.busy()) return;
    this.action.set(action);
    this.error.set('');
    this.form.reset();
  }
  protected async submit() {
    const review = this.data(),
      action = this.action();
    if (
      !action ||
      !review ||
      review.blocked ||
      this.busy() ||
      this.form.invalid ||
      review.cancelled !== (action === 'Reissue')
    )
      return;
    const ownershipId = action === 'Cancel' ? null : this.form.controls.ownershipId.value;
    if (
      ownershipId !== null &&
      (!review.options.some((p) => p.id === ownershipId) ||
        (action === 'Correct' && ownershipId === review.ownershipId))
    )
      return;
    const body = {
      action,
      ownershipId,
      reason: this.form.controls.reason.value.trim(),
      version: review.version,
    };
    const signature = JSON.stringify(body);
    if (this.signature !== signature) {
      this.signature = signature;
      this.requestId = crypto.randomUUID();
    }
    this.busy.set(true);
    this.error.set('');
    try {
      await this.session.post(this.path, { ...body, requestId: this.requestId });
      if (!this.destroy.destroyed) this.saved.emit();
    } catch {
      this.error.set(
        $localize`No s’ha pogut confirmar. Recarrega el rebut per revisar el pagador i els cobraments vigents.`,
      );
    } finally {
      this.busy.set(false);
    }
  }
}
