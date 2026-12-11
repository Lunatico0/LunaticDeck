import { NgTemplateOutlet } from '@angular/common';
import {
  ChangeDetectionStrategy, Component, ElementRef, EventEmitter, Input, Output, ViewChild, computed, effect, inject, signal
} from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AppStrings } from '@macro-deck/runtime';
import { ButtonComponent, ButtonGroupComponent, InputComponent, LocalizationService, ModalComponent, TranslatePipe, dismissModal } from '@shared';
import { IconModel, IconPackService, isTerminalBatchState } from '../../services/icon-pack.service';
import { InstalledApp, InstalledAppsService } from '../../services/installed-apps.service';
import { SelectComponent, SelectOption } from '../forms/select/select.component';
import { EmptyStateComponent } from '../feedback/empty-state/empty-state.component';
import { IconGridComponent } from '../icon-grid/icon-grid.component';
import { ImportProgressComponent } from '../import-progress/import-progress.component';
import { FileDropDirective } from '../file-drop/file-drop.directive';
import { IconDropTargetDirective } from '../icon-drop/icon-drop-target.directive';
import { INCLUDED_ICON_SEARCH_TERMS } from './included-icon-search-terms';

export type IconPickerTab = 'lunatic' | 'apps' | 'file';
type AppsState = 'idle' | 'loading' | 'ready' | 'error';

// Lowercase without accents, so "Micrófono" and "microfono" match alike.
function foldForSearch(text: string): string {
  return text.normalize('NFD').replace(/\p{M}/gu, '').toLowerCase();
}

@Component({
  selector: 'shared-icon-picker-dialog',
  standalone: true,
  imports: [FormsModule, ModalComponent, SelectComponent, InputComponent, ButtonComponent, ButtonGroupComponent,
    EmptyStateComponent, IconGridComponent, ImportProgressComponent, FileDropDirective,
    IconDropTargetDirective, TranslatePipe, NgTemplateOutlet],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './icon-picker-dialog.component.html',
  styleUrls: ['./icon-picker-dialog.component.scss']
})
export class IconPickerDialogComponent {
  protected readonly iconPacks = inject(IconPackService);
  protected readonly installedApps = inject(InstalledAppsService);
  private readonly localization = inject(LocalizationService);
  private readonly host = inject<ElementRef<HTMLElement>>(ElementRef);

  // What the icon is for: "Icon for {targetName}", with "State {stateName}" under it.
  @Input() targetName = '';
  @Input() stateName = '';
  @Output() iconPicked = new EventEmitter<IconModel>();
  @Output() closed = new EventEmitter<void>();

  @ViewChild(ModalComponent) private modal?: ModalComponent;
  @ViewChild('fileInput') private fileInput?: ElementRef<HTMLInputElement>;

  protected readonly selectedPackId = signal<string | null>(null);
  protected readonly searchQuery = signal('');
  protected readonly selectedIcon = signal<IconModel | null>(null);
  protected readonly importing = signal(false);

  protected readonly activeTab = signal<IconPickerTab>('lunatic');
  protected readonly appsState = signal<AppsState>('idle');
  protected readonly apps = signal<InstalledApp[]>([]);
  protected readonly selectedApp = signal<InstalledApp | null>(null);
  protected readonly appImportError = signal<string | null>(null);
  protected readonly confirming = signal(false);

  protected readonly tabs: { id: IconPickerTab; label: () => string }[] = [
    { id: 'lunatic', label: () => this.localization.translateKey(AppStrings.IconPicker.TabLunatic) },
    { id: 'apps', label: () => this.localization.translateKey(AppStrings.IconPicker.TabApps) },
    { id: 'file', label: () => this.localization.translateKey(AppStrings.IconPicker.TabFile) },
  ];

  protected readonly packOptions = computed<SelectOption[]>(() =>
    this.iconPacks.packs().map(pack => ({ value: pack.id, label: pack.name })));

  protected readonly selectedPack = computed(() =>
    this.iconPacks.packs().find(p => p.id === this.selectedPackId()) ?? null);

  protected readonly canImport = computed(() => this.selectedPack()?.isReadOnly === false);

  protected readonly importBusy = computed(() => this.importing()
    || [...this.iconPacks.activeBatches().values()]
      .some(b => b.packId === this.selectedPackId() && !isTerminalBatchState(b.state)));

  // The Lunatic tab shows the included (read-only) pack; the File tab shows the pack picked in its select.
  protected readonly activePackId = computed(() => this.activeTab() === 'lunatic'
    ? this.iconPacks.packs().find(p => p.isReadOnly)?.id ?? this.selectedPackId()
    : this.selectedPackId());

  protected readonly canConfirm = computed(() => !this.confirming() && (this.activeTab() === 'apps'
    ? this.selectedApp() !== null
    : this.selectedIcon() !== null));

  protected readonly emptyMessage = computed(() => this.localization.translateKey(
    this.iconPacks.packs().find(p => p.id === this.activePackId())?.isReadOnly === false
      ? AppStrings.IconPacks.Picker.EmptyImportable
      : AppStrings.IconPacks.Picker.EmptyReadOnly,
  ));

  protected readonly dropZoneText = computed(() =>
    this.localization.translateKey(AppStrings.IconPicker.DropZone));
  protected readonly tabsLabel = computed(() =>
    this.localization.translateKey(AppStrings.IconPicker.TabsLabel));
  protected readonly appsHelp = computed(() =>
    this.localization.translateKey(AppStrings.IconPicker.AppsHelp));
  protected readonly appsLoading = computed(() =>
    this.localization.translateKey(AppStrings.IconPicker.AppsLoading));
  protected readonly appsError = computed(() =>
    this.localization.translateKey(AppStrings.IconPicker.AppsError));
  protected readonly appsEmpty = computed(() =>
    this.localization.translateKey(AppStrings.IconPicker.AppsEmpty));
  protected readonly appsRetry = computed(() =>
    this.localization.translateKey(AppStrings.IconPicker.AppsRetry));
  protected readonly searchPlaceholder = computed(() =>
    this.localization.translateKey(AppStrings.IconPacks.Picker.SearchPlaceholder));
  protected readonly noIconsHeading = computed(() =>
    this.localization.translateKey(AppStrings.IconPacks.Picker.NoIconsHeading));
  protected readonly importIconsLabel = computed(() =>
    this.localization.translateKey(AppStrings.IconPacks.Picker.ImportIcons));
  protected readonly importingLabel = computed(() =>
    this.localization.translateKey(AppStrings.IconPacks.Picker.ImportingIcons));
  protected readonly useIconLabel = computed(() =>
    this.localization.translateKey(AppStrings.IconPicker.UseThisIcon));

  protected readonly icons = computed(() => {
    const packId = this.activePackId();
    if (!packId) {
      return [];
    }

    const icons = this.iconPacks.iconsFor(packId)();
    const query = foldForSearch(this.searchQuery().trim());
    if (!query) {
      return icons;
    }

    // Only the included pack has search terms (English tags and Spanish words), looked up by icon name.
    const withTerms = this.iconPacks.packs().find(p => p.id === packId)?.isReadOnly === true;
    return icons.filter(i => foldForSearch(i.name).includes(query)
      || (withTerms && foldForSearch(INCLUDED_ICON_SEARCH_TERMS[i.name] ?? '').includes(query)));
  });

  private readonly packsLoaded = signal(false);

  constructor() {
    void this.iconPacks.loadPacks().finally(() => this.packsLoaded.set(true));

    effect(() => {
      // A pack event can land before the list loads; choosing then would skip the default pack for good.
      if (!this.packsLoaded()) {
        return;
      }

      const packs = this.iconPacks.packs();
      const selected = this.selectedPackId();
      if (packs.length > 0 && (!selected || !packs.some(p => p.id === selected))) {
        this.selectedPackId.set(packs.find(p => p.isDefault)?.id ?? packs[0].id);
      }
    });
  }

  protected get heading(): string {
    return this.targetName
      ? this.localization.translateKey(AppStrings.IconPicker.Title, { name: this.targetName })
      : this.localization.translateKey(AppStrings.IconPacks.Picker.Heading);
  }

  protected get subtitle(): string {
    return this.localization.translateKey(AppStrings.IconPicker.StateSubtitle, { state: this.stateName });
  }

  protected selectTab(tab: IconPickerTab): void {
    if (this.activeTab() === tab) {
      return;
    }

    this.activeTab.set(tab);
    this.selectedIcon.set(null);
    this.selectedApp.set(null);
    this.appImportError.set(null);

    if (tab === 'apps' && this.appsState() === 'idle') {
      void this.loadApps();
    }
  }

  protected onTabKeydown(event: KeyboardEvent, index: number): void {
    const last = this.tabs.length - 1;
    const target = event.key === 'ArrowRight' ? (index === last ? 0 : index + 1)
      : event.key === 'ArrowLeft' ? (index === 0 ? last : index - 1)
      : event.key === 'Home' ? 0
      : event.key === 'End' ? last
      : null;
    if (target === null) {
      return;
    }

    event.preventDefault();
    const id = this.tabs[target].id;
    this.selectTab(id);
    this.host.nativeElement.querySelector<HTMLElement>(`[role="tab"][data-tab="${id}"]`)?.focus();
  }

  protected async loadApps(): Promise<void> {
    this.appsState.set('loading');
    try {
      this.apps.set(await this.installedApps.list());
      this.appsState.set('ready');
    } catch {
      this.appsState.set('error');
    }
  }

  protected onAppClick(app: InstalledApp): void {
    this.selectedApp.set(app);
    this.appImportError.set(null);
  }

  protected onPackChange(packId: string | null): void {
    this.selectedPackId.set(packId);
    this.selectedIcon.set(null);
  }

  protected onIconClick(icon: IconModel): void {
    if (icon.processingState === 'Ready') {
      this.selectedIcon.set(icon);
    }
  }

  protected async pick(): Promise<void> {
    if (this.activeTab() === 'apps') {
      await this.pickApp();
      return;
    }

    const icon = this.selectedIcon();
    if (icon) {
      dismissModal(this.modal, () => this.iconPicked.emit(icon));
    }
  }

  // The host reads the icon out of the executable and answers with the id of the imported icon.
  private async pickApp(): Promise<void> {
    const app = this.selectedApp();
    if (!app) {
      return;
    }

    this.confirming.set(true);
    this.appImportError.set(null);
    try {
      const iconId = await this.installedApps.importIcon(app.id);
      const icon: IconModel = {
        id: iconId, packId: '', name: app.name, isAnimated: false, processingState: 'Ready', availableSizes: [128],
      };
      dismissModal(this.modal, () => this.iconPicked.emit(icon));
    } catch {
      this.appImportError.set(this.localization.translateKey(AppStrings.IconPicker.AppImportError, { name: app.name }));
    } finally {
      this.confirming.set(false);
    }
  }

  protected onCancel(): void {
    dismissModal(this.modal, () => this.closed.emit());
  }

  protected pickFiles(): void {
    this.fileInput?.nativeElement.click();
  }

  protected async onImportFiles(event: Event): Promise<void> {
    const input = event.target as HTMLInputElement;
    const files = Array.from(input.files ?? []);
    input.value = '';
    await this.onFilesDropped(files);
  }

  protected async onFilesDropped(files: File[]): Promise<void> {
    const packId = this.selectedPackId();
    if (files.length === 0 || !packId || !this.canImport()) {
      return;
    }

    this.importing.set(true);
    try {
      await this.iconPacks.import(packId, files);
    } finally {
      this.importing.set(false);
    }
  }

  protected async onPathsDropped(paths: string[]): Promise<void> {
    const packId = this.selectedPackId();
    if (paths.length === 0 || !packId || !this.canImport()) {
      return;
    }

    this.importing.set(true);
    try {
      await this.iconPacks.importFromPath(packId, paths);
    } finally {
      this.importing.set(false);
    }
  }
}
