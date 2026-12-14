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
import { FormControl, ReactiveFormsModule } from '@angular/forms';
import { NgIcon, provideIcons } from '@ng-icons/core';
import { lucidePencil, lucidePlus } from '@ng-icons/lucide';
import { UI_IMPORTS } from './shared/ui-imports';
import { ZardCheckboxComponent } from './shared/checkbox';
import { ZardTabsImports } from './shared/tabs';
import { SessionService } from './session.service';

interface Item {
  id: string;
  groupId: string | null;
  name: string;
  version: number;
  active: boolean;
}
interface Copy {
  name: string;
  description?: string;
  templateId?: string;
  version?: number;
}
interface Snapshot {
  items: Item[];
  existing: Copy[];
}
interface Line {
  copy: Copy;
  group: string;
  selected: FormControl<boolean>;
  name: FormControl<string>;
  linked: boolean;
}
const key = (name: string) => name.trim().toUpperCase();

@Component({
  selector: 'app-category-catalog',
  templateUrl: './category-catalog.html',
  imports: [ReactiveFormsModule, NgIcon, ZardCheckboxComponent, ...ZardTabsImports, ...UI_IMPORTS],
  providers: [provideIcons({ lucidePlus, lucidePencil })],
})
export class CategoryCatalog implements OnInit {
  readonly communityId = input<string>();
  readonly closed = output<void>();
  readonly imported = output<{ created: number; skipped: number }>();
  private readonly api = inject(SessionService);
  private readonly destroy = inject(DestroyRef);
  private readonly globalPath = '/api/category-templates';
  private get localPath() {
    return '/api/communities/' + this.communityId() + '/expense-categories';
  }
  protected readonly busy = signal(false);
  protected readonly error = signal('');
  protected readonly ready = signal(false);
  protected readonly snapshot = signal<Snapshot>({ items: [], existing: [] });
  protected readonly tab = signal(0);
  protected readonly groups = computed(() =>
    this.snapshot()
      .items.filter((i) => !i.groupId)
      .map((group) => ({
        ...group,
        items: this.snapshot().items.filter((i) => i.groupId === group.id),
      })),
  );
  protected readonly editing = signal<Partial<Item> | null>(null);
  protected readonly name = new FormControl('', { nonNullable: true });
  protected readonly active = new FormControl(true, { nonNullable: true });
  protected readonly title = computed(() => {
    const item = this.editing();
    if (item?.groupId) return item.id ? $localize`Edita la plantilla` : $localize`Nova plantilla`;
    if (item) return item.id ? $localize`Edita el grup` : $localize`Nou grup`;
    return this.communityId()
      ? $localize`Importa categories`
      : $localize`Catàleg global de categories`;
  });
  protected readonly templates = signal<Line[]>([]);
  protected readonly fileRows = signal<Line[]>([]);
  protected readonly rows = computed(() => (this.tab() === 0 ? this.templates() : this.fileRows()));
  protected readonly sections = computed(() =>
    Array.from(new Set(this.rows().map((r) => r.group))).map((group) => ({
      group,
      lines: this.rows().filter((r) => r.group === group),
    })),
  );
  private existing = new Set<string>();
  async ngOnInit() {
    await this.load();
  }
  private async load() {
    this.busy.set(true);
    this.error.set('');
    try {
      const data = await this.api.get<Snapshot>(
        this.communityId() ? this.localPath + '/templates' : this.globalPath,
      );
      this.snapshot.set(data);
      this.existing = new Set(data.existing.map((c) => key(c.name)));
      this.templates.set(
        this.groups().flatMap((g) =>
          g.items.map((t) =>
            this.line({ name: t.name, templateId: t.id, version: t.version }, g.name),
          ),
        ),
      );
      this.ready.set(true);
    } catch {
      this.error.set($localize`No s’ha pogut carregar el catàleg.`);
    } finally {
      this.busy.set(false);
    }
  }
  private line(copy: Copy, group: string): Line {
    const linked =
      !!copy.templateId && this.snapshot().existing.some((c) => c.templateId === copy.templateId);
    const selected = new FormControl(false, { nonNullable: true });
    if (linked) selected.disable();
    return {
      copy,
      group,
      selected,
      linked,
      name: new FormControl(copy.name, { nonNullable: true }),
    };
  }
  protected edit(item: Partial<Item>) {
    this.name.reset(item.name ?? '');
    this.active.reset(item.active ?? true);
    this.editing.set(item);
    this.error.set('');
  }
  protected back() {
    this.editing.set(null);
    this.error.set('');
  }
  protected async save() {
    const item = this.editing();
    const name = this.name.value.trim();
    if (!item || this.busy() || !name) return;
    this.busy.set(true);
    this.error.set('');
    try {
      await this.api.post(this.globalPath, {
        id: item.id ?? null,
        version: item.version ?? 0,
        groupId: item.groupId ?? null,
        name,
        active: this.active.value,
      });
      this.back();
      await this.load();
    } catch {
      this.error.set(
        $localize`No s’ha pogut desar. Comprova si el nom ja existeix o si el catàleg ha canviat.`,
      );
    } finally {
      this.busy.set(false);
    }
  }
  protected exists(line: Line) {
    return line.linked || this.existing.has(key(line.name.value));
  }
  protected toggle(lines: Line[]) {
    const available = lines.filter((l) => !this.exists(l));
    const select = available.some((l) => !l.selected.value);
    for (const l of lines) l.selected.setValue(select && !this.exists(l));
  }
  protected get selection() {
    const seen = new Set(this.existing);
    const copies: Copy[] = [];
    let skipped = 0;
    let invalid = false;
    for (const line of this.rows()) {
      if (!line.selected.value) continue;
      const name = line.name.value.trim();
      if (!name || name.length > 100) {
        invalid = true;
        continue;
      }
      if (line.linked || seen.has(key(name))) {
        skipped++;
        continue;
      }
      seen.add(key(name));
      copies.push({ ...line.copy, name });
    }
    return { copies, skipped, invalid };
  }
  protected async preview(input: HTMLInputElement) {
    const file = input.files?.[0];
    if (!file || this.busy()) return;
    this.fileRows.set([]);
    this.error.set('');
    this.busy.set(true);
    const payload = new FormData();
    payload.append('file', file);
    try {
      const rows = await this.api.post<Copy[]>(this.localPath + '/preview', payload);
      this.fileRows.set(rows.map((c) => this.line(c, $localize`Categories del fitxer`)));
    } catch {
      this.error.set(
        $localize`Revisa el format, les capçaleres i els noms. Cal un únic full sense fórmules i un màxim de 200 categories.`,
      );
    } finally {
      this.busy.set(false);
      input.value = '';
    }
  }
  protected async submit() {
    const { copies, invalid, skipped } = this.selection;
    if (this.busy() || invalid || !copies.length || copies.length > 200) return;
    this.busy.set(true);
    this.error.set('');
    try {
      const result = await this.api.post<{ created: number; skipped: number }>(
        this.localPath + '/import',
        copies,
      );
      if (!this.destroy.destroyed)
        this.imported.emit({ created: result.created, skipped: skipped + result.skipped });
    } catch {
      this.error.set(
        $localize`No s’ha pogut confirmar la importació. Torna a obrir el catàleg per comprovar les categories disponibles.`,
      );
    } finally {
      this.busy.set(false);
    }
  }
}
