/// <reference types="@angular/localize" />
import { communityClock } from './shared/community-clock';
import { nextStart, previousApproval, PreviousSpending, rollover } from './budget-rollover';
import { BudgetTracking } from './budget-tracking';
import { BudgetPartPicker } from './budget-part-picker';
import { NgTemplateOutlet } from '@angular/common';
import {
  Component,
  computed,
  DestroyRef,
  inject,
  input,
  OnInit,
  output,
  signal,
} from '@angular/core';
import { ReactiveFormsModule, FormControl } from '@angular/forms';
import { toSignal } from '@angular/core/rxjs-interop';
import { CivilDatePipe } from './shared/civil-date.pipe';
import { UI_IMPORTS } from './shared/ui-imports';
import { ZardCheckboxComponent } from './shared/checkbox';
import { PageWindow } from './shared/table-view';
import { BudgetImpact } from './budget-impact';
import { SessionService } from './session.service';
import { budgetComposition, BudgetPart } from './budget-composition';

import { BudgetEntry } from './assembly-budget';
import { BudgetReport } from './budget-report';

@Component({
  selector: 'app-budget-preview',
  imports: [
    BudgetImpact,
    BudgetTracking,
    BudgetReport,
    BudgetPartPicker,
    NgTemplateOutlet,
    CivilDatePipe,
    ReactiveFormsModule,
    ZardCheckboxComponent,
    ...UI_IMPORTS,
  ],
  templateUrl: './budget-preview.html',
})
export class BudgetPreview implements OnInit {
  readonly section = input('planning');
  readonly communityName = input('');
  protected readonly priorApproval = computed(() =>
    previousApproval(this.entries(), this.selected()?.start ?? ''),
  );
  readonly timeZone = input('UTC');
  readonly plan = output<void>();
  readonly communityId = input.required<string>();
  private readonly session = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  protected readonly parts = signal<BudgetPart[]>([]);
  protected readonly state = signal<'loading' | 'ready' | 'error'>('loading');
  protected readonly enabled = new FormControl(false, { nonNullable: true });
  protected readonly rate = new FormControl('', { nonNullable: true });
  private readonly includeReserve = toSignal(this.enabled.valueChanges, { initialValue: false });
  private readonly percent = toSignal(this.rate.valueChanges, { initialValue: '' });
  protected readonly result = computed(() =>
    budgetComposition(
      this.parts(),
      this.includeReserve() ? this.percent() : null,
      $localize`Fons de reserva`,
    ),
  );
  protected readonly colors = ['#2563eb', '#047857', '#be185d', '#7c3aed', '#0e7490', '#b45309'];
  protected readonly shareFormat = new Intl.NumberFormat('ca', { maximumFractionDigits: 2 });
  private readonly wholeFormat = new Intl.NumberFormat('ca');

  protected readonly entries = signal<BudgetEntry[]>([]);
  protected readonly visibleEntries = computed(() => {
    if (this.section() === 'history') return this.entries();
    const seen = new Set<string>();
    return this.entries().filter((entry) => {
      if (seen.has(entry.start)) return false;
      seen.add(entry.start);
      return true;
    });
  });
  protected readonly selected = signal<BudgetEntry | null>(null);
  protected readonly mode = signal<'list' | 'view' | 'edit' | 'report'>('list');
  protected readonly busy = signal(false);
  protected readonly feedback = signal('');
  protected readonly start = new FormControl('', { nonNullable: true });
  protected readonly meeting = new FormControl('', { nonNullable: true });
  protected readonly effective = new FormControl('', { nonNullable: true });
  protected readonly agreement = new FormControl('', { nonNullable: true });
  protected readonly reason = new FormControl('', { nonNullable: true });
  protected readonly current = computed(() =>
    this.entries().find((row) => row.start === this.selected()?.start),
  );
  protected readonly approved = computed(() =>
    this.entries().find((row) => row.start === this.selected()?.start && row.approved),
  );
  protected categories: BudgetPart[] = [];
  protected readonly steps = [$localize`Partides`, $localize`Imports`, $localize`Resum`];
  protected readonly step = signal(0);
  protected readonly missing = computed(() => this.parts().filter((part) => !part.amount).length);
  private readonly removedAmounts = new Map<string, string>();

  protected add(parts: BudgetPart[]) {
    const existing = new Set(this.parts().map((part) => part.id));
    const additions = parts
      .filter((part) => !existing.has(part.id))
      .map((part) => ({ ...part, amount: this.removedAmounts.get(part.id) ?? '' }));
    this.parts.update((current) => [...current, ...additions]);
    this.feedback.set('');
  }

  protected remove(id: string) {
    const part = this.parts().find((part) => part.id === id);
    if (!part) return;
    this.removedAmounts.set(id, part.amount);
    this.parts.update((parts) => parts.filter((item) => item.id !== id));
  }

  protected move(direction: 1 | -1) {
    this.feedback.set('');
    if (this.busy()) return;
    if (direction === 1) {
      if (!this.start.value || !this.parts().length) {
        this.feedback.set($localize`Indica la data d’inici i tria almenys una categoria.`);
        return;
      }
      if (this.step() === 1) {
        if (this.result().error) return;
        if (this.missing()) {
          this.feedback.set(
            $localize`Completa els imports pendents o torna a Partides per treure una categoria.`,
          );
          return;
        }
      }
    }
    this.step.update((step) => step + direction);
  }

  private get path() {
    return `/api/communities/${this.communityId()}/budgets`;
  }

  ngOnInit() {
    void this.load();
  }

  protected async load() {
    this.state.set('loading');
    try {
      const entries = await this.session.get<BudgetEntry[]>(this.path);
      const parts: BudgetPart[] = [];
      for (let page = 1; this.section() === 'planning'; page++) {
        const response = await this.session.get<PageWindow<{ id: string; name: string }>>(
          `/api/communities/${this.communityId()}/expense-categories?page=${page}&pageSize=100&window=true&sortBy=name`,
        );
        if (this.destroy.destroyed) return;
        parts.push(...response.items.map((row) => ({ ...row, amount: '' })));
        if (!response.hasNext) break;
      }
      this.categories = parts;
      this.entries.set(entries);
      this.mode.set('list');
      this.feedback.set('');
      this.state.set('ready');
    } catch {
      if (!this.destroy.destroyed) this.state.set('error');
    }
  }

  private readonly startDate = toSignal(this.start.valueChanges, { initialValue: '' });
  protected readonly previous = computed(() => previousApproval(this.entries(), this.startDate()));
  protected readonly reference = signal<
    | (ReturnType<typeof rollover> & {
        source: BudgetEntry;
        cutoff: string | null;
      })
    | null
  >(null);
  protected readonly extraCategories = computed(() => {
    const ids = new Set(this.parts().map((part) => part.id));
    return this.reference()?.extra.filter((part) => !ids.has(part.id)) ?? [];
  });

  protected readonly extraNames = computed(() =>
    this.extraCategories()
      .map((part) => part.name)
      .join(', '),
  );

  protected today() {
    const timeZone = communityClock('ca', this.timeZone()).zone;
    return new Intl.DateTimeFormat('sv-SE', { timeZone }).format(new Date());
  }

  protected async copyPrevious() {
    const source = this.previous();
    if (!source || this.busy() || this.selected() || this.parts().length || this.reference())
      return;
    this.busy.set(true);
    this.feedback.set('');
    const today = this.today();
    const cutoff = today < source.start ? null : today < source.end ? today : source.end;
    try {
      const [snapshot, spending] = await Promise.all([
        this.session.get<{ entry: BudgetEntry; lines: BudgetPart[] }>(
          `${this.path}/${source.start}/${source.version}`,
        ),
        cutoff
          ? this.session.get<PreviousSpending>(
              `/api/communities/${this.communityId()}/expense-report?from=${source.start}&to=${cutoff}&pageSize=1`,
            )
          : null,
      ]);
      if (this.destroy.destroyed || this.previous() !== source || this.parts().length) return;
      const data = rollover(this.categories, snapshot.lines, spending);
      this.removedAmounts.clear();
      this.reference.set({ ...data, source: snapshot.entry, cutoff });
      this.parts.set(data.parts);
      this.enabled.setValue(snapshot.entry.reserveRate !== null);
      this.rate.setValue(snapshot.entry.reserveRate ?? '');
    } catch {
      this.feedback.set(
        $localize`No s’ha pogut copiar el pressupost. Torna-ho a provar o tria les partides manualment.`,
      );
    } finally {
      this.busy.set(false);
    }
  }

  protected edit(entry: BudgetEntry | null) {
    this.feedback.set('');
    this.selected.set(entry);
    this.reference.set(null);
    const latest = this.entries()[0];
    this.start.setValue(
      entry?.start ?? (latest ? nextStart(latest.end) : this.today().slice(0, 4) + '-01-01'),
    );
    this.step.set(0);
    this.removedAmounts.clear();
    if (!entry) this.parts.set([]);
    this.enabled.setValue(entry?.reserveRate != null);
    this.rate.setValue(entry?.reserveRate ?? '');
    this.mode.set('edit');
  }

  protected readonly createTitle = $localize`Nou pressupost anual`;
  protected readonly editTitle = $localize`Edita l’esborrany del pressupost`;

  protected async cancelEdit() {
    const entry = this.selected();
    if (entry) await this.open(entry);
    else {
      this.feedback.set('');
      this.mode.set('list');
    }
  }

  protected async open(entry: BudgetEntry) {
    this.busy.set(true);
    this.feedback.set('');
    try {
      const data = await this.session.get<{ entry: BudgetEntry; lines: BudgetPart[] }>(
        `${this.path}/${entry.start}/${entry.version}`,
      );
      if (this.destroy.destroyed) return;
      this.selected.set(data.entry);
      this.parts.set(data.lines);
      this.enabled.setValue(data.entry.reserveRate !== null);
      this.rate.setValue(data.entry.reserveRate ?? '');
      this.meeting.reset();
      this.effective.setValue(entry.start);
      this.agreement.reset();
      this.reason.reset();
      this.mode.set('view');
    } catch {
      this.feedback.set($localize`No s’ha pogut obrir la versió.`);
    } finally {
      this.busy.set(false);
    }
  }

  protected async write(approve: boolean) {
    if (this.busy()) return;
    this.feedback.set('');
    const entry = this.selected();
    const start = entry?.start ?? this.start.value;
    const date = new Date(start + 'T00:00:00Z');
    if (!Number.isFinite(date.getTime())) {
      this.feedback.set($localize`Indica l’inici de l’exercici.`);
      return;
    }
    const month = date.getUTCMonth();
    date.setUTCFullYear(date.getUTCFullYear() + 1);
    if (date.getUTCMonth() !== month) date.setUTCDate(0);
    date.setUTCDate(date.getUTCDate() - 1);
    const dataEnd = date.toISOString().slice(0, 10);
    const lines = this.parts()
      .filter((row) => row.amount !== '')
      .map((row) => ({ id: row.id, amount: row.amount.replace(',', '.') }));
    if (!approve && (this.step() !== 2 || this.missing() || !lines.length || this.result().error)) {
      this.feedback.set($localize`Revisa les partides i la reserva.`);
      return;
    }
    if (
      approve &&
      (!this.meeting.value ||
        !this.effective.value ||
        this.effective.value < start ||
        this.effective.value > dataEnd ||
        !this.agreement.value.trim() ||
        (this.approved() && !this.reason.value.trim()))
    ) {
      this.feedback.set($localize`Completa les dades de l’acord.`);
      return;
    }
    const expectedVersion = entry?.version ?? 0;
    const body = approve
      ? {
          expectedVersion,
          meetingDate: this.meeting.value,
          effectiveFrom: this.effective.value,
          agreement: this.agreement.value,
          reason: this.reason.value || null,
        }
      : {
          expectedVersion,
          end: date.toISOString().slice(0, 10),
          lines,
          reserveRate: this.enabled.value ? this.rate.value.replace(',', '.') : null,
        };
    this.busy.set(true);
    try {
      await this.session.post<number>(
        `${this.path}/${start}${approve ? '/approvals' : ''}`,
        body,
        approve ? 'POST' : 'PUT',
      );
      await this.load();
    } catch (error) {
      this.feedback.set(
        (error as { status?: number }).status === 409
          ? $localize`L’exercici se solapa o la versió ha canviat. Actualitza l’historial.`
          : $localize`No s’ha pogut registrar el canvi. Revisa les dades i torna-ho a provar.`,
      );
    } finally {
      this.busy.set(false);
    }
  }

  protected change(id: string, amount: string) {
    this.feedback.set('');
    this.parts.update((parts) => parts.map((p) => (p.id === id ? { ...p, amount } : p)));
  }

  protected euros(cents: bigint) {
    return (
      this.wholeFormat.format(cents / 100n) +
      ',' +
      (cents % 100n).toString().padStart(2, '0') +
      ' €'
    );
  }
}
