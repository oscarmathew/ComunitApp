import { Component, inject, input, output, signal, LOCALE_ID } from '@angular/core';
import { FormBuilder, ReactiveFormsModule, Validators } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucideBan, lucideHistory, lucidePencil } from '@ng-icons/lucide';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { PageWindow } from './shared/table-view';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { communityClock } from './shared/community-clock';

export interface Correction {
  revision: number;
  previousCategory: string | null;
  category: string | null;
  newDescription: string | null;
  original: string;
  description: string;
  amount: string;
  replacement: string | null;
  reason: string;
  actor: string;
  recordedAt: string;
}
interface Source {
  canClassify?: boolean;
  classifications?: Correction[];
  id: string;
  description: string;
  amount: string;
  categoryId: string;
  categoryName: string;
  date: string;
}
interface Category {
  id: string;
  name: string;
}

@Component({
  selector: 'app-expense-corrections',
  imports: [ReactiveFormsModule, NgIcon, CivilDatePipe, ...UI_IMPORTS],
  viewProviders: [provideIcons({ lucideBan, lucideHistory, lucidePencil })],
  templateUrl: './expense-corrections.html',
})
export class ExpenseCorrections {
  readonly base = input.required<string>();
  readonly timeZone = input.required<string>();
  readonly expense = input<Source>();
  readonly selected = output<string>();
  readonly saved = output<string>();
  private readonly session = inject(SessionService);
  private readonly locale = inject(LOCALE_ID);
  private readonly fb = inject(FormBuilder).nonNullable;
  protected readonly mode = signal<'Cancel' | 'Replace' | 'History' | null>(null);
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly entries = signal<PageWindow<Correction> | null>(null);
  protected readonly categories = signal<Category[]>([]);
  protected readonly reason = this.fb.control('', [
    Validators.pattern(/\S/),
    Validators.required,
    Validators.maxLength(1000),
  ]);
  protected readonly form = this.fb.group({
    description: ['', [Validators.required, Validators.pattern(/\S/), Validators.maxLength(1000)]],
    date: ['', Validators.required],
    categoryId: ['', Validators.required],
    amount: ['', [Validators.required, Validators.pattern(/^(?=.*[1-9])\d{1,26}([.,]\d{1,2})?$/)]],
  });
  protected readonly classifyTitle = $localize`Rectifica el concepte o la categoria`;
  protected readonly replaceTitle = $localize`Rectifica la despesa`;
  protected readonly cancelTitle = $localize`Anul·la la despesa`;
  private requestId = '';
  protected instant(text: string) {
    return communityClock(this.locale, this.timeZone()).formatter.format(new Date(text));
  }

  protected async history(page = 1) {
    if (this.busy()) return;
    this.mode.set('History');
    this.error.set('');
    this.busy.set(true);
    try {
      this.entries.set(
        await this.session.get<PageWindow<Correction>>(
          this.base() + '/expenses/corrections?page=' + page,
        ),
      );
    } catch {
      this.error.set($localize`No s’ha pogut carregar l’historial.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected async open(action: 'Replace' | 'Cancel') {
    const source = this.expense();
    if (!source || this.busy() || (source.canClassify && action === 'Cancel')) return;
    this.requestId = crypto.randomUUID();
    this.error.set('');
    this.reason.reset();
    this.form.reset({ ...source, amount: source.amount.replace('.', ',') });
    this.mode.set(action);
    if (action === 'Cancel') return;
    this.categories.set([{ id: source.categoryId, name: source.categoryName }]);
    this.busy.set(true);
    try {
      let page = 1;
      const options: Category[] = [];
      while (true) {
        const data = await this.session.get<PageWindow<Category>>(
          this.base() + '/expense-categories?window=true&pageSize=100&page=' + page++,
        );
        options.push(...data.items);
        if (!data.hasNext) break;
      }
      if (options.some((c) => c.id === source.categoryId)) this.categories.set(options);
    } catch {
      this.error.set($localize`No s’han pogut carregar les altres categories.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected unchanged() {
    const source = this.expense();
    const v = this.form.getRawValue();
    const [whole, fraction = ''] = v.amount.split(/[.,]/);
    return (
      source &&
      source.description === v.description.trim() &&
      source.date === v.date &&
      source.categoryId === v.categoryId &&
      source.amount === whole.replace(/^0+(?=\d)/, '') + '.' + fraction.padEnd(2, '0')
    );
  }

  protected async submit() {
    const source = this.expense();
    const action = this.mode();
    if (
      !source ||
      this.busy() ||
      this.reason.invalid ||
      !action ||
      action === 'History' ||
      (source.canClassify && action === 'Cancel') ||
      (action === 'Replace' && (this.form.invalid || this.unchanged()))
    )
      return;
    const data = this.form.getRawValue();
    const requestId = this.requestId;
    const revision = source.classifications?.[0]?.revision ?? 0;
    const reason = this.reason.value.trim();
    const replacement =
      action === 'Cancel'
        ? null
        : {
            ...data,
            description: data.description.trim(),
            amount: data.amount.replace(',', '.'),
            currency: 'EUR',
            requestId,
          };
    this.busy.set(true);
    this.error.set('');
    try {
      const id = await this.session.post<string>(
        this.base() + '/expenses/' + source.id + '/corrections',
        source.canClassify
          ? {
              requestId,
              action: 'Classify',
              reason,
              revision,
              classification: { categoryId: data.categoryId, description: data.description.trim() },
            }
          : { requestId, action, reason, revision, replacement },
      );
      this.mode.set(null);
      this.saved.emit(id);
    } catch {
      this.error.set(
        $localize`No s’ha pogut confirmar el canvi. Revisa les dades i torna a obrir la fitxa per veure si ha canviat.`,
      );
    } finally {
      this.busy.set(false);
    }
  }
}
