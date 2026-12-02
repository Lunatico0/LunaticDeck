import { provideZonelessChangeDetection } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { By } from '@angular/platform-browser';
import { ActivatedRoute, convertToParamMap, provideRouter } from '@angular/router';
import { Subject } from 'rxjs';
import { AppStrings } from '@macro-deck/runtime';
import { ApiService, ContextMenuItem, LocalizationService, ToastService } from '@shared';
import { IconTileClick } from '../../icon-grid/icon-tile.component';
import { CopyTextModalComponent } from '../../overlay/copy-text-modal/copy-text-modal.component';
import { IconModel, IconPackModel, IconPackService } from '../../../services/icon-pack.service';
import { ShellFileDropService } from '../../../services/shell-file-drop.service';
import { TextClipboardService } from '../../../services/text-clipboard.service';
import { IconPacksPageComponent } from './icon-packs-page.component';

interface SelectionAccess {
  onIconClick(click: IconTileClick): void;
  clearSelection(): void;
  selectedIconIds(): ReadonlySet<string>;
  filteredIcons(): IconModel[];
}

describe('IconPacksPageComponent icon selection', () => {
  let component: SelectionAccess;

  function icon(id: string): IconModel {
    return {
      id,
      packId: 'pack',
      name: id,
      isAnimated: false,
      processingState: 'Ready',
      availableSizes: [128],
    } as IconModel;
  }

  function click(id: string, options: Partial<Omit<IconTileClick, 'icon'>> = {}): IconTileClick {
    return { icon: icon(id), toggle: false, range: false, ...options };
  }

  beforeEach(() => {
    const apiSpy = jasmine.createSpyObj<ApiService>('ApiService', ['getIconPacks', 'onNotification']);
    apiSpy.getIconPacks.and.resolveTo({ packs: [] });
    apiSpy.onNotification.and.callFake(() => new Subject());

    TestBed.configureTestingModule({
      imports: [IconPacksPageComponent],
      providers: [provideZonelessChangeDetection(),
        provideRouter([]), { provide: ApiService, useValue: apiSpy }],
    });
    const fixture = TestBed.createComponent(IconPacksPageComponent);
    component = fixture.componentInstance as unknown as SelectionAccess;
  });

  it('accumulates the selection across repeated Ctrl/Cmd clicks on different icons', () => {
    component.onIconClick(click('a', { toggle: true }));
    component.onIconClick(click('b', { toggle: true }));
    component.onIconClick(click('c', { toggle: true }));

    expect(component.selectedIconIds()).toEqual(new Set(['a', 'b', 'c']));
  });

  it('removes an already-selected icon when Ctrl/Cmd clicking it again', () => {
    component.onIconClick(click('a', { toggle: true }));
    component.onIconClick(click('b', { toggle: true }));
    component.onIconClick(click('a', { toggle: true }));

    expect(component.selectedIconIds()).toEqual(new Set(['b']));
  });

  it('treats a plain click as a toggle while a selection is active', () => {
    component.onIconClick(click('a', { toggle: true }));
    component.onIconClick(click('b'));

    expect(component.selectedIconIds()).toEqual(new Set(['a', 'b']));
  });

  it('replaces the selection on a plain click when nothing is selected', () => {
    component.onIconClick(click('a'));

    expect(component.selectedIconIds()).toEqual(new Set(['a']));
  });

  it('clears the selection', () => {
    component.onIconClick(click('a', { toggle: true }));
    component.clearSelection();

    expect(component.selectedIconIds().size).toBe(0);
  });
});

interface PackImportExportAccess {
  onPacksPicked(input: HTMLInputElement): Promise<void>;
  importFilesInto(pack: IconPackModel, files: File[]): Promise<void>;
  onPackMenuAction(action: string): void;
  exportPack(pack: IconPackModel): Promise<void>;
  packMenu: { set(state: { pack: IconPackModel; x: number; y: number } | null): void };
  packMenuItems(): ContextMenuItem[];
  addPackMenuItems: ContextMenuItem[];
  onAddPackMenuAction(action: string): void;
  packDialogMode(): 'create' | 'edit' | null;
  packInput?: { nativeElement: HTMLInputElement };
}

describe('IconPacksPageComponent pack import/export', () => {
  let fixture: ComponentFixture<IconPacksPageComponent>;
  let component: PackImportExportAccess;
  let iconPacks: IconPackService;

  function pack(id: string, overrides: Partial<IconPackModel> = {}): IconPackModel {
    return {
      id,
      name: id,
      isDefault: false,
      isReadOnly: false,
      sourceType: 'User',
      createdAt: '2026-01-01T00:00:00Z',
      updatedAt: '2026-01-01T00:00:00Z',
      iconCount: 0,
      ownerKind: 'User',
      canDelete: true,
      ...overrides,
    };
  }

  beforeEach(() => {
    const apiSpy = jasmine.createSpyObj<ApiService>('ApiService', ['getIconPacks', 'onNotification']);
    apiSpy.getIconPacks.and.resolveTo({ packs: [] });
    apiSpy.onNotification.and.callFake(() => new Subject());

    TestBed.configureTestingModule({
      imports: [IconPacksPageComponent],
      providers: [provideZonelessChangeDetection(),
        provideRouter([]), { provide: ApiService, useValue: apiSpy }],
    });
    iconPacks = TestBed.inject(IconPackService);
    fixture = TestBed.createComponent(IconPacksPageComponent);
    component = fixture.componentInstance as unknown as PackImportExportAccess;
    fixture.detectChanges();
  });

  it('offers Create pack and Import pack in the add-pack menu', () => {
    const ids = component.addPackMenuItems.map(i => i.id);

    expect(ids).toEqual(['create', 'import']);
  });

  it('opens the create dialog from the add-pack menu', () => {
    component.onAddPackMenuAction('create');

    expect(component.packDialogMode()).toBe('create');
  });

  it('opens the pack file picker from the add-pack menu', () => {
    const input = component.packInput?.nativeElement;
    expect(input).toBeDefined();
    const clickSpy = spyOn(input!, 'click');

    component.onAddPackMenuAction('import');

    expect(clickSpy).toHaveBeenCalled();
  });

  it('accepts all pack formats in the pack file input', () => {
    const element = fixture.nativeElement as HTMLElement;
    const input = element.querySelector<HTMLInputElement>(
      'input[accept=".macroDeckIconPack,.streamDeckIconPack,.tpi,.zip"]'
    );

    expect(input).not.toBeNull();
  });

  it('accepts .tpi, .macroDeckIconPack and the icon containers a path drop accepts, never .app', () => {
    const element = fixture.nativeElement as HTMLElement;
    const input = element.querySelector<HTMLInputElement>('input[multiple]:not([webkitdirectory])');
    const accept = input?.accept ?? '';

    for (const type of ['.ico', '.icns', '.exe', '.dll', '.png', '.lottie', '.json', '.tpi', '.macroDeckIconPack']) {
      expect(accept).toContain(type);
    }
    expect(accept).not.toContain('.app');
  });

  it('forwards picked pack files to importPacks and clears the input', async () => {
    const importSpy = spyOn(iconPacks, 'importPacks').and.resolveTo(true);
    const input = document.createElement('input');
    input.type = 'file';
    const file = new File([1 as unknown as BlobPart], 'x.tpi');
    const transfer = new DataTransfer();
    transfer.items.add(file);
    input.files = transfer.files;

    await component.onPacksPicked(input);

    expect(importSpy).toHaveBeenCalledWith([file]);
    expect(input.value).toBe('');
  });

  it('imports dropped files into the dropped-on pack', async () => {
    const importSpy = spyOn(iconPacks, 'import').and.resolveTo(null);
    const files = [new File([1 as unknown as BlobPart], 'x.macroDeckIconPack')];

    await component.importFilesInto(pack('target-pack'), files);

    expect(importSpy).toHaveBeenCalledWith('target-pack', files);
  });

  it('ignores drops on read-only packs', async () => {
    const importSpy = spyOn(iconPacks, 'import');

    await component.importFilesInto(pack('ro', { isReadOnly: true }), [
      new File([1 as unknown as BlobPart], 'x.zip'),
    ]);

    expect(importSpy).not.toHaveBeenCalled();
  });

  it('offers an enabled export entry even for read-only and default packs', () => {
    component.packMenu.set({ pack: pack('ro', { isReadOnly: true, isDefault: true }), x: 0, y: 0 });

    const exportItem = component.packMenuItems().find(i => i.id === 'export');

    expect(exportItem).toBeDefined();
    expect(exportItem?.disabled).toBeFalsy();
  });

  it('exports the pack from the context menu', () => {
    const exportSpy = spyOn(iconPacks, 'exportPack')
      .and.resolveTo({ ok: true, fileName: 'Pack 1.macroDeckIconPack' });
    component.packMenu.set({ pack: pack('pack-1'), x: 0, y: 0 });

    component.onPackMenuAction('export');

    expect(exportSpy).toHaveBeenCalledWith('pack-1');
  });

  it('confirms a finished export with a toast naming the location', async () => {
    spyOn(iconPacks, 'exportPack')
      .and.resolveTo({ ok: true, fileName: 'Pack 1.macroDeckIconPack', path: '/tmp/Pack 1.macroDeckIconPack' });

    await component.exportPack(pack('pack-1'));

    expect(TestBed.inject(ToastService).toasts()).toEqual([
      jasmine.objectContaining({ detail: 'Saved to /tmp/Pack 1.macroDeckIconPack', variant: 'success' }),
    ]);
  });

  it('stays silent when the user dismisses the save dialog', async () => {
    spyOn(iconPacks, 'exportPack')
      .and.resolveTo({ ok: true, canceled: true, fileName: 'Pack 1.macroDeckIconPack' });

    await component.exportPack(pack('pack-1'));

    expect(TestBed.inject(ToastService).toasts()).toEqual([]);
  });

  it('reports a failed export as an error toast', async () => {
    spyOn(iconPacks, 'exportPack').and.resolveTo({ ok: false, error: 'disk full' });

    await component.exportPack(pack('pack-1'));

    expect(TestBed.inject(ToastService).toasts()).toEqual([
      jasmine.objectContaining({ detail: 'disk full', variant: 'error' }),
    ]);
  });
});

interface PackDeletionAccess {
  packMenuItems(): ContextMenuItem[];
  packMenu: { set(state: { pack: IconPackModel; x: number; y: number } | null): void };
  requestDeletePack(pack: IconPackModel): void;
  packPendingDeletion(): IconPackModel | null;
  confirmDeletePack(): Promise<void>;
  deletePackMessage(pack: IconPackModel): string;
}

describe('IconPacksPageComponent pack deletion and ownership', () => {
  let component: PackDeletionAccess;
  let iconPacks: IconPackService;

  function pack(id: string, overrides: Partial<IconPackModel> = {}): IconPackModel {
    return {
      id,
      name: id,
      isDefault: false,
      isReadOnly: false,
      sourceType: 'User',
      createdAt: '2026-01-01T00:00:00Z',
      updatedAt: '2026-01-01T00:00:00Z',
      iconCount: 0,
      ownerKind: 'User',
      canDelete: true,
      ...overrides,
    };
  }

  beforeEach(() => {
    const apiSpy = jasmine.createSpyObj<ApiService>('ApiService', ['getIconPacks', 'onNotification', 'deleteIconPack']);
    apiSpy.getIconPacks.and.resolveTo({ packs: [] });
    apiSpy.onNotification.and.callFake(() => new Subject());

    TestBed.configureTestingModule({
      imports: [IconPacksPageComponent],
      providers: [provideZonelessChangeDetection(),
        provideRouter([]), { provide: ApiService, useValue: apiSpy }],
    });
    iconPacks = TestBed.inject(IconPackService);
    const fixture = TestBed.createComponent(IconPacksPageComponent);
    component = fixture.componentInstance as unknown as PackDeletionAccess;
    fixture.detectChanges();
  });

  // Counterexample to "hide delete for managed packs": a Store-owned pack must stay directly
  // deletable, with the host routing the removal through the owning provider.
  it('keeps the delete entry enabled for a read-only Store-owned pack and deletes it exactly once on confirm', async () => {
    const deleteSpy = spyOn(iconPacks, 'deletePack').and.resolveTo(true);
    const storePack = pack('store-pack', { ownerKind: 'Store', isReadOnly: true, canDelete: true });
    component.packMenu.set({ pack: storePack, x: 0, y: 0 });

    expect(component.packMenuItems().find(i => i.id === 'delete')?.disabled).toBeFalsy();
    expect(component.packMenuItems().find(i => i.id === 'edit')?.disabled).toBeTrue();
    expect(component.packMenuItems().find(i => i.id === 'import')?.disabled).toBeTrue();

    component.requestDeletePack(storePack);
    expect(component.packPendingDeletion()).toBe(storePack);
    await component.confirmDeletePack();

    expect(deleteSpy).toHaveBeenCalledOnceWith('store-pack');
  });

  it('disables the delete entry and refuses the action for a pack whose owner forbids removal', () => {
    const deleteSpy = spyOn(iconPacks, 'deletePack');
    const forbidden = pack('forbidden-pack', { ownerKind: 'Plugin', canDelete: false });
    component.packMenu.set({ pack: forbidden, x: 0, y: 0 });

    expect(component.packMenuItems().find(i => i.id === 'delete')?.disabled).toBeTrue();

    component.requestDeletePack(forbidden);

    expect(component.packPendingDeletion()).toBeNull();
    expect(deleteSpy).not.toHaveBeenCalled();
  });

  it('obeys canDelete rather than sourceType', () => {
    const storeOwnedDeletable = pack('a', { sourceType: 'ExtensionStore', ownerKind: 'Store', canDelete: true });
    const userStampedForbidden = pack('b', { sourceType: 'User', ownerKind: 'Plugin', canDelete: false });

    component.packMenu.set({ pack: storeOwnedDeletable, x: 0, y: 0 });
    expect(component.packMenuItems().find(i => i.id === 'delete')?.disabled).toBeFalsy();

    component.packMenu.set({ pack: userStampedForbidden, x: 0, y: 0 });
    expect(component.packMenuItems().find(i => i.id === 'delete')?.disabled).toBeTrue();
  });

  // Finding 4: DeleteStorePackMessage exists specifically so a Store-owned pack's confirmation names
  // the Store; this pins that the component actually reaches for it.
  it('uses the store-specific confirmation message for a Store-owned pack', () => {
    const localization = TestBed.inject(LocalizationService);
    const storePack = pack('store-pack', { ownerKind: 'Store', name: 'Neon', iconCount: 3 });
    const expected = localization.translateKey(AppStrings.IconPacks.DeleteStorePackMessage, {
      name: 'Neon',
      count: 3,
    });

    expect(component.deletePackMessage(storePack)).toBe(expected);
  });
});

describe('IconPacksPageComponent source label rendering', () => {
  let fixture: ComponentFixture<IconPacksPageComponent>;

  function pack(id: string, overrides: Partial<IconPackModel> = {}): IconPackModel {
    return {
      id,
      name: id,
      isDefault: false,
      isReadOnly: false,
      sourceType: 'User',
      createdAt: '2026-01-01T00:00:00Z',
      updatedAt: '2026-01-01T00:00:00Z',
      iconCount: 0,
      ownerKind: 'User',
      canDelete: true,
      ...overrides,
    };
  }

  function railRow(name: string): Element {
    const rows = Array.from(
      (fixture.nativeElement as HTMLElement).querySelectorAll<HTMLElement>('shared-rail-item')
    );
    const row = rows.find(r => r.textContent?.includes(name));
    if (!row) {
      throw new Error(`Rail row "${name}" not found`);
    }
    return row;
  }

  beforeEach(async () => {
    const apiSpy = jasmine.createSpyObj<ApiService>('ApiService', ['getIconPacks', 'onNotification']);
    apiSpy.getIconPacks.and.resolveTo({
      packs: [
        pack('store-pack', { ownerKind: 'Store' }),
        pack('user-pack', { ownerKind: 'User' }),
        pack('plugin-pack', { ownerKind: 'Plugin', ownerName: 'Spotify', isReadOnly: true, canDelete: false }),
        pack('included-pack', { ownerKind: 'BuiltIn', isReadOnly: true, canDelete: false }),
      ],
    });
    apiSpy.onNotification.and.callFake(() => new Subject());

    TestBed.configureTestingModule({
      imports: [IconPacksPageComponent],
      providers: [provideZonelessChangeDetection(),
        provideRouter([]), { provide: ApiService, useValue: apiSpy }],
    });
    fixture = TestBed.createComponent(IconPacksPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  });

  // Finding 3: renders the actual template rather than calling the sourceLabel() helper directly, so
  // deleting the @if (sourceLabel(pack); as source) blocks from the template fails this test.
  it('renders a source tag for a Store-owned pack and none for a user-created one', () => {
    const localization = TestBed.inject(LocalizationService);
    const expected = localization.translateKey(AppStrings.IconPacks.SourceStore);

    expect(railRow('store-pack').querySelector('.tag')?.textContent?.trim()).toBe(expected);
    expect(railRow('user-pack').querySelector('.tag')).toBeNull();
  });

  it('marks a plugin-provided pack with the plugin tag and names the plugin in its title', () => {
    const localization = TestBed.inject(LocalizationService);
    const tag = railRow('plugin-pack').querySelector('.tag');

    expect(tag?.textContent?.trim()).toBe(localization.translateKey(AppStrings.IconPacks.SourcePlugin));
    expect(tag?.getAttribute('title'))
      .toBe(localization.translateKey(AppStrings.IconPacks.ManagedByPlugin, { name: 'Spotify' }));
    expect(railRow('plugin-pack').querySelector('.icon-lock')).not.toBeNull();
  });

  it('marks the pack shipped with Macro Deck with the built-in tag and says so in its title', () => {
    const localization = TestBed.inject(LocalizationService);
    const row = railRow(localization.translateKey(AppStrings.IconPacks.IncludedPackName));
    const tag = row.querySelector('.tag');

    expect(tag?.textContent?.trim()).toBe(localization.translateKey(AppStrings.IconPacks.SourceBuiltIn));
    expect(tag?.getAttribute('title')).toBe(localization.translateKey(AppStrings.IconPacks.ManagedByMacroDeck));
    expect(row.querySelector('.icon-lock')).not.toBeNull();
  });
});

describe('IconPacksPageComponent Store link', () => {
  async function render(storePackageId: string | null, packId = 'store-pack'): Promise<ComponentFixture<IconPacksPageComponent>> {
    const apiSpy = jasmine.createSpyObj<ApiService>('ApiService', ['getIconPacks', 'onNotification']);
    apiSpy.getIconPacks.and.resolveTo({
      packs: [
        { id: 'user-pack', name: 'User', isDefault: true, isReadOnly: false, sourceType: 'User', createdAt: '', updatedAt: '', iconCount: 0 },
        { id: 'store-pack', name: 'Store', isDefault: false, isReadOnly: true, sourceType: 'ExtensionStore', createdAt: '', updatedAt: '',
          iconCount: 0, ownerKind: 'Store', storePackageId },
      ],
    });
    apiSpy.onNotification.and.callFake(() => new Subject());
    TestBed.configureTestingModule({
      imports: [IconPacksPageComponent],
      providers: [provideZonelessChangeDetection(),
        provideRouter([]), { provide: ApiService, useValue: apiSpy },
        { provide: ActivatedRoute, useValue: { snapshot: { queryParamMap: convertToParamMap({ pack: packId }) } } }],
    });
    const fixture = TestBed.createComponent(IconPacksPageComponent);
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
    return fixture;
  }

  it('opens the pack named in the address and never offers a Store link', async () => {
    const fixture = await render('com.suchbyte.colorful-generic-icons');

    expect((fixture.nativeElement as HTMLElement).querySelector('.detail-header h2')?.textContent).toContain('Store');
    expect((fixture.nativeElement as HTMLElement).querySelector('.view-in-store')).toBeNull();
  });
});
