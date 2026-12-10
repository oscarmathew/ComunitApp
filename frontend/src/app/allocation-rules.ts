/// <reference types="@angular/localize" />
import { Component, computed, effect, inject, input, LOCALE_ID, signal, untracked } from '@angular/core';
import { FormControl, FormGroup, ReactiveFormsModule, Validators } from '@angular/forms';
import { SessionService } from './session.service';
import { UI_IMPORTS } from './shared/ui-imports';
import { PageWindow } from './shared/table-view';
import { communityClock } from './shared/community-clock';
import { apiErrorMessage } from './api-error';

export interface AllocationRule {
  id: string;
  name: string;
  method: 'Coefficient' | 'Equal';
  expenseCategoryId: string | null;
  participantCount: number;
  version: number;
  effectiveFrom: string;
}
interface RuleDetails {
  id: string;
  name: string;
  method: 'Coefficient' | 'Equal';
  expenseCategoryId: string | null;
  propertyIds: string[];
  version: number;
}
interface RuleRevision {
  id: string;
  version: number;
  name: string;
  method: string;
  propertyIds: string[];
  reason: string;
  changedByName: string | null;
  effectiveFrom: string;
}
interface PropertyOption {
  id: string;
  name: string;
  isArchived: boolean;
}
interface CategoryOption {
  id: string;
  name: string;
}
interface Preview {
  amount: string;
  method: string;
  at: string;
  shares: { propertyId: string; propertyName: string; weight: string; amount: string }[];
  excluded: { propertyId: string; propertyName: string; reason: string }[];
}

@Component({
  selector: 'app-allocation-rules',
  imports: [ReactiveFormsModule, ...UI_IMPORTS],
  templateUrl: './allocation-rules.html',
})
export class AllocationRules {
  readonly communityId = input.required<string>();
  readonly timeZone = input('UTC');
  private readonly session = inject(SessionService);
  private readonly locale = inject(LOCALE_ID);
  private request = 0;
  protected readonly clock = computed(() => communityClock(this.locale, this.timeZone()));
  protected readonly rules = signal<AllocationRule[]>([]);
  protected readonly properties = signal<PropertyOption[]>([]);
  protected readonly categories = signal<CategoryOption[]>([]);
  protected readonly selected = signal<Set<string>>(new Set());
  protected readonly editing = signal<RuleDetails | null>(null);
  protected readonly history = signal<RuleRevision[]>([]);
  protected readonly preview = signal<Preview | null>(null);
  protected readonly previewRule = signal<AllocationRule | null>(null);
  protected readonly loading = signal(false);
  protected readonly busy = signal(false);
  protected readonly message = signal('');
  protected readonly mode = signal<'list' | 'form' | 'history' | 'preview'>('list');
  protected readonly activeProperties = computed(() => this.properties().filter((p) => !p.isArchived));
  protected readonly form = new FormGroup({
    name: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(100)] }),
    method: new FormControl<'Coefficient' | 'Equal'>('Coefficient', { nonNullable: true }),
    expenseCategoryId: new FormControl('', { nonNullable: true }),
    reason: new FormControl('', { nonNullable: true, validators: [Validators.required, Validators.maxLength(1000)] }),
  });
  protected readonly previewForm = new FormGroup({
    amount: new FormControl('', {
      nonNullable: true,
      validators: [Validators.required, Validators.pattern(/^[0-9]{1,12}(\.[0-9]{1,2})?$/)],
    }),
  });

  constructor() {
    effect(() => {
      const community = this.communityId();
      untracked(() => {
        this.mode.set('list');
        this.message.set('');
        void this.load(community);
      });
    });
  }

  private path(community = this.communityId()) {
    return `/api/communities/${community}/allocation-rules`;
  }

  protected async load(community = this.communityId()) {
    const request = ++this.request;
    this.loading.set(true);
    try {
      const rules = await this.session.get<AllocationRule[]>(`${this.path(community)}?page=1&pageSize=100`);
      if (request === this.request && community === this.communityId()) this.rules.set(rules);
    } catch (error) {
      if (request === this.request)
        this.message.set(apiErrorMessage(error, $localize`No s’han pogut carregar les regles de repartiment.`));
    } finally {
      if (request === this.request) this.loading.set(false);
    }
  }

  private async loadOptions(community: string) {
    const properties: PropertyOption[] = [];
    for (let page = 1; page <= 50; page++) {
      const result = await this.session.get<PageWindow<PropertyOption>>(
        `/api/communities/${community}/properties?page=${page}&pageSize=100&window=true&sortBy=name`,
      );
      properties.push(...result.items);
      if (!result.hasNext) break;
    }
    const categories = await this.session.get<PageWindow<CategoryOption> | CategoryOption[]>(
      `/api/communities/${community}/expense-categories?page=1&pageSize=100`,
    );
    if (community !== this.communityId()) return;
    this.properties.set(properties);
    this.categories.set(Array.isArray(categories) ? categories : categories.items);
  }

  protected async create() {
    await this.openForm(null);
  }

  protected async edit(rule: AllocationRule) {
    try {
      await this.openForm(await this.session.get<RuleDetails>(`${this.path()}/${rule.id}`));
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s’ha pogut carregar la regla.`));
    }
  }

  private async openForm(rule: RuleDetails | null) {
    const community = this.communityId();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.loadOptions(community);
      this.editing.set(rule);
      this.selected.set(new Set(rule?.propertyIds ?? this.activeProperties().map((p) => p.id)));
      this.form.reset({
        name: rule?.name ?? '',
        method: rule?.method ?? 'Coefficient',
        expenseCategoryId: rule?.expenseCategoryId ?? '',
        reason: '',
      });
      this.mode.set('form');
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s’han pogut carregar les finques.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected toggle(id: string, checked: boolean) {
    const next = new Set(this.selected());
    if (checked) next.add(id);
    else next.delete(id);
    this.selected.set(next);
  }

  protected get invalid() {
    return (
      this.form.invalid ||
      !this.form.controls.name.value.trim() ||
      !this.form.controls.reason.value.trim() ||
      this.selected().size === 0
    );
  }

  protected async save() {
    if (this.busy() || this.invalid) return;
    const community = this.communityId();
    const rule = this.editing();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.session.post(
        this.path(community) + (rule ? `/${rule.id}` : ''),
        {
          name: this.form.controls.name.value.trim(),
          method: this.form.controls.method.value,
          expenseCategoryId: this.form.controls.expenseCategoryId.value || null,
          propertyIds: [...this.selected()],
          reason: this.form.controls.reason.value.trim(),
          version: rule?.version ?? 0,
        },
        rule ? 'PUT' : 'POST',
      );
      if (community !== this.communityId()) return;
      this.mode.set('list');
      this.editing.set(null);
      await this.load(community);
      this.message.set($localize`Regla de repartiment desada amb historial.`);
    } catch (error) {
      if (community === this.communityId())
        this.message.set(apiErrorMessage(error, $localize`No s’ha pogut desar la regla. Revisa les dades i els permisos.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected async showHistory(rule: AllocationRule) {
    const community = this.communityId();
    this.busy.set(true);
    this.message.set('');
    try {
      await this.loadOptions(community);
      this.history.set(await this.session.get<RuleRevision[]>(`${this.path(community)}/${rule.id}/history?page=1&pageSize=50`));
      this.previewRule.set(rule);
      this.mode.set('history');
    } catch (error) {
      this.message.set(apiErrorMessage(error, $localize`No s’ha pogut carregar l’historial de la regla.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected openPreview(rule: AllocationRule) {
    this.previewRule.set(rule);
    this.preview.set(null);
    this.previewForm.reset({ amount: '' });
    this.message.set('');
    this.mode.set('preview');
  }

  protected async calculate() {
    const rule = this.previewRule();
    if (!rule || this.previewForm.invalid || this.busy()) return;
    const community = this.communityId();
    this.busy.set(true);
    this.message.set('');
    try {
      const amount = encodeURIComponent(this.previewForm.controls.amount.value);
      const result = await this.session.get<Preview>(`${this.path(community)}/${rule.id}/preview?amount=${amount}`);
      if (community === this.communityId()) this.preview.set(result);
    } catch (error) {
      this.preview.set(null);
      this.message.set(apiErrorMessage(error, $localize`No s’ha pogut calcular el repartiment.`));
    } finally {
      this.busy.set(false);
    }
  }

  protected back() {
    if (this.busy()) return;
    this.mode.set('list');
    this.editing.set(null);
    this.preview.set(null);
  }

  protected methodLabel(method: string) {
    return method === 'Equal' ? $localize`Parts iguals` : $localize`Coeficient`;
  }

  protected propertyNames(ids: string[]) {
    const names = new Map(this.properties().map((p) => [p.id, p.name]));
    return ids.map((id) => names.get(id) ?? id).join(', ');
  }

  protected instant(value: string) {
    return this.clock().formatter.format(new Date(value));
  }
}
