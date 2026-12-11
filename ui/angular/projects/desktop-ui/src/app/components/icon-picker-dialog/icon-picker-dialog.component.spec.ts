import { EventEmitter, WritableSignal, provideZonelessChangeDetection, signal } from '@angular/core';
import { ComponentFixture, TestBed } from '@angular/core/testing';
import { Subject } from 'rxjs';

import { IconImportBatchState } from '@macro-deck/runtime';
import { ApiService, IconImageService } from '@shared';
import { IconImportBatchModel, IconModel, IconPackModel, IconPackService } from '../../services/icon-pack.service';
import { InstalledApp, InstalledAppsService } from '../../services/installed-apps.service';
import { ShellFileDropService } from '../../services/shell-file-drop.service';
import { IconPickerDialogComponent } from './icon-picker-dialog.component';

interface DialogAccess {
  readonly selectedPackId: () => string | null;
  readonly searchQuery: WritableSignal<string>;
  readonly icons: () => IconModel[];
  readonly canImport: () => boolean;
  readonly importBusy: () => boolean;
  iconPicked: EventEmitter<IconModel>;
  onIconClick(icon: IconModel): void;
  onPackChange(packId: string | null): void;
  onFilesDropped(files: File[]): Promise<void>;
  onPathsDropped(paths: string[]): Promise<void>;
}

describe('IconPickerDialogComponent', () => {
  let fixture: ComponentFixture<IconPickerDialogComponent>;
  let component: DialogAccess;
  let packs: WritableSignal<IconPackModel[]>;
  let activeBatches: WritableSignal<ReadonlyMap<string, IconImportBatchModel>>;
  let iconsByPack: Map<string, WritableSignal<IconModel[]>>;
  let importSpy: jasmine.Spy;
  let importFromPathSpy: jasmine.Spy;
  let listAppsSpy: jasmine.Spy;
  let importAppSpy: jasmine.Spy;

  const apps: InstalledApp[] = [
    { id: 'app-1', name: 'Spotify', fileName: 'Spotify.exe' },
    { id: 'app-2', name: 'Discord', fileName: 'Discord.exe' },
  ];

  function pack(id: string, name: string, overrides: Partial<IconPackModel> = {}): IconPackModel {
    return {
      id,
      name,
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

  function icon(id: string, packId: string, name: string, overrides: Partial<IconModel> = {}): IconModel {
    return {
      id,
      packId,
      name,
      isAnimated: false,
      processingState: 'Ready',
      availableSizes: [128],
      ...overrides,
    };
  }

  function batch(id: string, packId: string, state: IconImportBatchState): IconImportBatchModel {
    return { id, packId, state, processed: 0, failed: 0 };
  }

  function iconsSignal(packId: string): WritableSignal<IconModel[]> {
    let existing = iconsByPack.get(packId);
    if (!existing) {
      existing = signal<IconModel[]>([]);
      iconsByPack.set(packId, existing);
    }
    return existing;
  }

  function setIcons(packId: string, icons: IconModel[]): void {
    iconsSignal(packId).set(icons);
  }

  async function settle(): Promise<void> {
    fixture.detectChanges();
    await fixture.whenStable();
    fixture.detectChanges();
  }

  function findButtonOrNull(label: string): HTMLButtonElement | null {
    const buttons = Array.from(
      fixture.nativeElement.querySelectorAll('shared-button button')
    ) as HTMLButtonElement[];
    return buttons.find(b => b.textContent?.trim() === label) ?? null;
  }

  function findButton(label: string): HTMLButtonElement {
    const button = findButtonOrNull(label);
    if (!button) {
      throw new Error(`Button "${label}" not found`);
    }
    return button;
  }

  function tabButton(id: string): HTMLButtonElement {
    return fixture.nativeElement.querySelector(`[role="tab"][data-tab="${id}"]`) as HTMLButtonElement;
  }

  async function selectTab(id: string): Promise<void> {
    tabButton(id).click();
    await settle();
  }

  function appCards(): HTMLButtonElement[] {
    return Array.from(fixture.nativeElement.querySelectorAll('.app-card')) as HTMLButtonElement[];
  }

  function useShell(bridge: object | null): void {
    if (bridge) {
      (window as { macroDeckShell?: unknown }).macroDeckShell = bridge;
    } else {
      delete (window as { macroDeckShell?: unknown }).macroDeckShell;
    }
  }

  let restoreFromPathSpy: jasmine.Spy;
  let importPacksSpy: jasmine.Spy;
  let loadPacksSpy: jasmine.Spy;

  beforeEach(() => {
    // The directive reads ShellFileDropService.supported once, at construction - which happens when
    // TestBed.createComponent() builds the view, before any test body runs. So the bridge has to be
    // in place before that call, not inside the individual test that drives a drop through it.
    useShell({ onFileDrop: () => Promise.resolve(() => undefined) });

    packs = signal<IconPackModel[]>([]);
    activeBatches = signal<ReadonlyMap<string, IconImportBatchModel>>(new Map());
    iconsByPack = new Map();
    importSpy = jasmine.createSpy('import').and.resolveTo(null);
    importFromPathSpy = jasmine.createSpy('importFromPath').and.resolveTo(null);
    restoreFromPathSpy = jasmine.createSpy('restoreFromPath').and.resolveTo(null);
    importPacksSpy = jasmine.createSpy('importPacks').and.resolveTo(false);
    loadPacksSpy = jasmine.createSpy('loadPacks').and.resolveTo(undefined);
    listAppsSpy = jasmine.createSpy('list').and.resolveTo(apps);
    importAppSpy = jasmine.createSpy('importIcon').and.resolveTo('icon-9');

    const iconPacksStub = {
      packs,
      isLoading: signal(false),
      loadError: signal<string | null>(null),
      activeBatches,
      loadPacks: loadPacksSpy,
      iconsFor: (packId: string) => iconsSignal(packId).asReadonly(),
      import: importSpy,
      importFromPath: importFromPathSpy,
      restoreFromPath: restoreFromPathSpy,
      importPacks: importPacksSpy,
      dismissBatch: jasmine.createSpy('dismissBatch'),
    };

    const apiSpy = jasmine.createSpyObj<ApiService>('ApiService', ['onNotification']);
    apiSpy.onNotification.and.callFake(() => new Subject());
    Object.defineProperty(apiSpy, 'connectionStateSignal', { value: signal('disconnected') });

    TestBed.configureTestingModule({
      imports: [IconPickerDialogComponent],
      providers: [
        provideZonelessChangeDetection(),
        { provide: IconPackService, useValue: iconPacksStub },
        { provide: IconImageService, useValue: { getIconUrl: () => 'http://host/icon.webp' } },
        { provide: ApiService, useValue: apiSpy },
        {
          provide: InstalledAppsService,
          useValue: { list: listAppsSpy, importIcon: importAppSpy, iconUrl: (id: string) => `http://host/apps/${id}/icon` },
        },
      ],
    });

    fixture = TestBed.createComponent(IconPickerDialogComponent);
    component = fixture.componentInstance as unknown as DialogAccess;
  });

  afterEach(() => useShell(null));

  it('auto-selects the pack marked isDefault, not merely the first', async () => {
    packs.set([pack('a', 'Pack A'), pack('b', 'Pack B', { isDefault: true })]);
    await settle();

    expect(component.selectedPackId()).toBe('b');
  });

  it('picks the default pack when another pack arrived by event before the pack list loaded', async () => {
    let finishLoad!: () => void;
    loadPacksSpy.and.returnValue(new Promise<void>(resolve => finishLoad = resolve));
    fixture = TestBed.createComponent(IconPickerDialogComponent);
    component = fixture.componentInstance as unknown as DialogAccess;

    packs.set([pack('included', 'Included', { isReadOnly: true })]);
    await settle();
    packs.set([
      pack('imported', 'Imported Icons', { isDefault: true }),
      pack('included', 'Included', { isReadOnly: true })
    ]);
    finishLoad();
    await settle();

    expect(component.selectedPackId()).toBe('imported');
  });

  it('falls back to packs[0] when none is default', async () => {
    packs.set([pack('a', 'Pack A'), pack('b', 'Pack B')]);
    await settle();

    expect(component.selectedPackId()).toBe('a');
  });

  it('re-selects when the currently selected pack disappears from packs()', async () => {
    packs.set([pack('a', 'Pack A'), pack('b', 'Pack B', { isDefault: true })]);
    await settle();
    expect(component.selectedPackId()).toBe('b');

    packs.set([pack('a', 'Pack A')]);
    await settle();

    expect(component.selectedPackId()).toBe('a');
  });

  it('keeps icons that are still processing in the grid, but does not let them be picked', async () => {
    packs.set([pack('a', 'Pack A')]);
    const pending = icon('pending-1', 'a', 'pending icon', { processingState: 'Pending' });
    setIcons('a', [pending, icon('ready-1', 'a', 'ready icon')]);
    await settle();

    expect(component.icons().map(i => i.id)).toEqual(['pending-1', 'ready-1']);

    component.onIconClick(pending);
    fixture.detectChanges();

    expect(findButton('Use this icon').disabled).toBeTrue();
  });

  it('narrows the icon list by search, case-insensitively', async () => {
    packs.set([pack('a', 'Pack A')]);
    setIcons('a', [icon('1', 'a', 'Home'), icon('2', 'a', 'Office')]);
    await settle();

    component.searchQuery.set('OFF');
    fixture.detectChanges();

    expect(component.icons().map(i => i.id)).toEqual(['2']);
  });

  describe('searching the included pack in Spanish and English', () => {
    async function withIncluded(): Promise<void> {
      packs.set([pack('inc', 'Included', { isReadOnly: true })]);
      setIcons('inc', [
        icon('1', 'inc', 'headphones'),
        icon('2', 'inc', 'speaker'),
        icon('3', 'inc', 'mic'),
        icon('4', 'inc', 'battery-charging'),
      ]);
      await settle();
    }

    function search(query: string): string[] {
      component.searchQuery.set(query);
      fixture.detectChanges();
      return component.icons().map(i => i.name);
    }

    it('finds headphones by its name and by the Spanish word', async () => {
      await withIncluded();

      expect(search('headphones')).toEqual(['headphones']);
      expect(search('auriculares')).toEqual(['headphones']);
    });

    it('finds the speaker by "parlante" and "altavoz"', async () => {
      await withIncluded();

      expect(search('parlante')).toEqual(['speaker']);
      expect(search('altavoz')).toEqual(['speaker']);
    });

    it('ignores case and accents in the query', async () => {
      await withIncluded();

      expect(search('MicrÓfono')).toEqual(['mic']);
      expect(search('BATERÍA')).toEqual(['battery-charging']);
    });

    it('finds an icon by a Lucide English tag', async () => {
      await withIncluded();

      expect(search('production')).toEqual(['speaker']);
      expect(search('music')).toEqual(['headphones', 'speaker']);
    });

    it('does not apply the dictionary to a pack the user can edit', async () => {
      packs.set([pack('mine', 'Mine')]);
      setIcons('mine', [icon('1', 'mine', 'headphones')]);
      await settle();

      expect(search('auriculares')).toEqual([]);
      expect(search('head')).toEqual(['headphones']);
    });
  });

  it('requires an explicit confirm before emitting the picked icon', async () => {
    packs.set([pack('a', 'Pack A')]);
    const readyIcon = icon('1', 'a', 'Home');
    setIcons('a', [readyIcon]);
    await settle();

    let picked: IconModel | null = null;
    component.iconPicked.subscribe(i => (picked = i));

    component.onIconClick(readyIcon);
    fixture.detectChanges();
    expect(picked).toBeNull();

    const confirmButton = findButton('Use this icon');
    expect(confirmButton.disabled).toBeFalse();
    confirmButton.click();
    await new Promise(resolve => setTimeout(resolve, 200));

    expect(picked!).toEqual(readyIcon);
  });

  it('clears the pending selection when the pack changes, disabling the confirm button again', async () => {
    packs.set([pack('a', 'Pack A'), pack('b', 'Pack B')]);
    setIcons('a', [icon('1', 'a', 'Home')]);
    await settle();

    component.onIconClick(component.icons()[0]);
    fixture.detectChanges();
    expect(findButton('Use this icon').disabled).toBeFalse();

    component.onPackChange('b');
    fixture.detectChanges();

    expect(findButton('Use this icon').disabled).toBeTrue();
  });

  it('offers no import control for a read-only pack', async () => {
    packs.set([pack('ro', 'Read-only', { isReadOnly: true })]);
    await settle();
    await selectTab('file');

    expect(component.canImport()).toBeFalse();
    expect(findButtonOrNull('Import icons…')).toBeNull();
  });

  it('imports the picked files into the selected writable pack', async () => {
    packs.set([pack('a', 'Pack A')]);
    await settle();
    await selectTab('file');

    expect(findButtonOrNull('Import icons…')).not.toBeNull();

    const input = fixture.nativeElement.querySelector('input[type="file"]') as HTMLInputElement;
    expect(input).not.toBeNull();
    const file = new File(['icon'], 'icon.png');
    const transfer = new DataTransfer();
    transfer.items.add(file);
    input.files = transfer.files;
    input.dispatchEvent(new Event('change'));
    await fixture.whenStable();

    expect(importSpy).toHaveBeenCalledWith('a', [file]);
  });

  it('imports files dropped on the grid into the selected pack', async () => {
    packs.set([pack('a', 'Pack A')]);
    await settle();

    const file = new File(['icon'], 'icon.png');
    await component.onFilesDropped([file]);

    expect(importSpy).toHaveBeenCalledWith('a', [file]);
  });

  it('imports every path dropped inside the desktop shell as one batch', async () => {
    packs.set([pack('a', 'Pack A')]);
    await settle();

    await component.onPathsDropped(['/icons/one.png', '/icons/two.png']);

    expect(importFromPathSpy.calls.allArgs()).toEqual([
      ['a', ['/icons/one.png', '/icons/two.png']],
    ]);
  });

  it('leaks no icon-pack archive into a real shell drop on the grid', async () => {
    packs.set([pack('a', 'Pack A')]);
    await settle();
    await selectTab('file');

    const grid = fixture.nativeElement.querySelector('.drop-zone') as HTMLElement;
    spyOn(document, 'elementFromPoint').and.returnValue(grid);

    TestBed.inject(ShellFileDropService).handleEvent({
      kind: 'drop',
      x: 1,
      y: 1,
      paths: [
        { path: '/d/Neon.macroDeckIconPack', directory: false },
        { path: '/d/logo.png', directory: false },
      ],
    });
    await fixture.whenStable();

    expect(importFromPathSpy).toHaveBeenCalledTimes(1);
    expect(importFromPathSpy).toHaveBeenCalledWith('a', ['/d/logo.png']);
    expect(restoreFromPathSpy).not.toHaveBeenCalled();
    expect(importPacksSpy).not.toHaveBeenCalled();
  });

  it('ignores drops on a read-only pack', async () => {
    packs.set([pack('ro', 'Read-only', { isReadOnly: true })]);
    await settle();

    await component.onFilesDropped([new File(['icon'], 'icon.png')]);
    await component.onPathsDropped(['/icons/one.png']);

    expect(importSpy).not.toHaveBeenCalled();
    expect(importFromPathSpy).not.toHaveBeenCalled();
  });

  it('stays busy while the host is still processing a batch for the selected pack', async () => {
    packs.set([pack('a', 'Pack A')]);
    await settle();
    await selectTab('file');
    expect(component.importBusy()).toBeFalse();

    activeBatches.set(new Map([['batch-1', batch('batch-1', 'a', 'Processing')]]));
    fixture.detectChanges();

    expect(component.importBusy()).toBeTrue();
    expect(findButton('Import icons…').disabled).toBeTrue();
  });

  it('is not busy for a finished batch, nor for a batch on another pack', async () => {
    packs.set([pack('a', 'Pack A')]);
    await settle();

    activeBatches.set(new Map([['batch-1', batch('batch-1', 'a', 'Completed')]]));
    fixture.detectChanges();
    expect(component.importBusy()).toBeFalse();

    activeBatches.set(new Map([['batch-2', batch('batch-2', 'other', 'Processing')]]));
    fixture.detectChanges();
    expect(component.importBusy()).toBeFalse();
  });

  describe('header', () => {
    it('titles the dialog with the target and names the state in a subtitle', async () => {
      fixture.componentRef.setInput('targetName', 'Play');
      fixture.componentRef.setInput('stateName', 'On');
      await settle();

      expect(fixture.nativeElement.querySelector('.modal-title').textContent.trim()).toBe('Icon for Play');
      expect(fixture.nativeElement.querySelector('.subtitle').textContent.trim()).toBe('State On');
    });

    it('shows no subtitle when no state is given', async () => {
      fixture.componentRef.setInput('targetName', 'Play');
      await settle();

      expect(fixture.nativeElement.querySelector('.subtitle')).toBeNull();
    });
  });

  describe('tabs', () => {
    function tabs(): HTMLButtonElement[] {
      return Array.from(fixture.nativeElement.querySelectorAll('[role="tab"]')) as HTMLButtonElement[];
    }

    function press(el: HTMLElement, key: string): void {
      el.dispatchEvent(new KeyboardEvent('keydown', { key, bubbles: true }));
    }

    it('offers Lunatic set, Windows apps and File in a tablist, with the first one selected', async () => {
      await settle();

      expect(fixture.nativeElement.querySelector('[role="tablist"]')).not.toBeNull();
      expect(tabs().map(t => t.textContent?.trim())).toEqual(['Lunatic set', 'Windows apps', 'File']);
      expect(tabs().map(t => t.getAttribute('aria-selected'))).toEqual(['true', 'false', 'false']);
      expect(fixture.nativeElement.querySelectorAll('[role="tabpanel"]').length).toBe(1);
    });

    it('switches panel when a tab is clicked', async () => {
      await settle();
      await selectTab('apps');

      expect(tabButton('apps').getAttribute('aria-selected')).toBe('true');
      expect(tabButton('lunatic').getAttribute('aria-selected')).toBe('false');
      expect(fixture.nativeElement.querySelector('.apps-help')).not.toBeNull();
    });

    it('moves with the arrow keys, wrapping around, and jumps with Home and End', async () => {
      await settle();

      press(tabButton('lunatic'), 'ArrowRight');
      await settle();
      expect(tabButton('apps').getAttribute('aria-selected')).toBe('true');

      press(tabButton('apps'), 'ArrowRight');
      await settle();
      expect(tabButton('file').getAttribute('aria-selected')).toBe('true');

      press(tabButton('file'), 'ArrowRight');
      await settle();
      expect(tabButton('lunatic').getAttribute('aria-selected')).toBe('true');

      press(tabButton('lunatic'), 'ArrowLeft');
      await settle();
      expect(tabButton('file').getAttribute('aria-selected')).toBe('true');

      press(tabButton('file'), 'Home');
      await settle();
      expect(tabButton('lunatic').getAttribute('aria-selected')).toBe('true');

      press(tabButton('lunatic'), 'End');
      await settle();
      expect(tabButton('file').getAttribute('aria-selected')).toBe('true');
    });

    it('keeps only the selected tab in the tab order', async () => {
      await settle();

      expect(tabs().map(t => t.tabIndex)).toEqual([0, -1, -1]);
    });

    it('shows the drop zone only under the File tab', async () => {
      packs.set([pack('a', 'Pack A')]);
      await settle();
      const zone = (): HTMLElement | null => fixture.nativeElement.querySelector('.drop-zone');

      await selectTab('lunatic');
      expect(zone()).withContext('lunatic').toBeNull();
      await selectTab('apps');
      expect(zone()).withContext('apps').toBeNull();
      await selectTab('file');
      expect(zone()).withContext('file').not.toBeNull();
      expect(zone()!.textContent).toContain('Or drop a .ico, .svg or .png file here');
    });

    it('hides the drop zone under the File tab when the selected pack is read-only', async () => {
      packs.set([pack('ro', 'Read-only', { isReadOnly: true })]);
      await settle();

      await selectTab('file');

      expect(fixture.nativeElement.querySelector('.drop-zone')).toBeNull();
    });

    it('shows the grid of the included pack on the Lunatic tab, not the pack picked on the File tab', async () => {
      packs.set([pack('user', 'Imported', { isDefault: true }), pack('lucide', 'Lucide', { isReadOnly: true })]);
      setIcons('user', [icon('u1', 'user', 'mine')]);
      setIcons('lucide', [icon('l1', 'lucide', 'home')]);
      await settle();

      expect(component.icons().map(i => i.id)).toEqual(['l1']);

      await selectTab('file');
      expect(component.icons().map(i => i.id)).toEqual(['u1']);
    });
  });

  describe('confirm button', () => {
    it('is disabled with no choice on every tab', async () => {
      await settle();
      for (const id of ['lunatic', 'apps', 'file']) {
        await selectTab(id);
        expect(findButton('Use this icon').disabled).withContext(id).toBeTrue();
      }
    });
  });

  describe('Windows apps tab', () => {
    it('does not read the app list until the tab is opened', async () => {
      await settle();

      expect(listAppsSpy).not.toHaveBeenCalled();

      await selectTab('apps');

      expect(listAppsSpy).toHaveBeenCalledTimes(1);
    });

    it('shows the help text and a card with the name and the file name of every app', async () => {
      await settle();
      await selectTab('apps');
      await settle();

      expect(fixture.nativeElement.querySelector('.apps-help').textContent.trim())
        .toBe('Apps installed on this PC. We take the icon from the executable.');
      expect(appCards().length).toBe(2);
      expect(appCards()[0].querySelector('.app-name')!.textContent!.trim()).toBe('Spotify');
      expect(appCards()[0].querySelector('.app-file')!.textContent!.trim()).toBe('Spotify.exe');
      expect(appCards()[0].querySelector('img')!.getAttribute('src')).toBe('http://host/apps/app-1/icon');
    });

    it('shows a loading state while the list is read', async () => {
      listAppsSpy.and.returnValue(new Promise(() => undefined));
      await settle();
      await selectTab('apps');

      expect(fixture.nativeElement.querySelector('.apps-loading').textContent.trim()).toBe('Reading installed apps');
      expect(appCards().length).toBe(0);
    });

    it('shows an empty state when the PC has no apps', async () => {
      listAppsSpy.and.resolveTo([]);
      await settle();
      await selectTab('apps');
      await settle();

      expect(fixture.nativeElement.querySelector('.apps-empty').textContent.trim()).toBe('No installed apps found.');
    });

    it('shows an error with Retry, and Retry reads the list again', async () => {
      listAppsSpy.and.rejectWith(new Error('boom'));
      await settle();
      await selectTab('apps');
      await settle();

      expect(fixture.nativeElement.querySelector('.apps-error').textContent)
        .toContain('Could not read the app list. Try again.');

      listAppsSpy.and.resolveTo(apps);
      findButton('Retry').click();
      await settle();

      expect(listAppsSpy).toHaveBeenCalledTimes(2);
      expect(fixture.nativeElement.querySelector('.apps-error')).toBeNull();
      expect(appCards().length).toBe(2);
    });

    it('marks the chosen card and enables the confirm button', async () => {
      await settle();
      await selectTab('apps');
      await settle();

      appCards()[1].click();
      await settle();

      expect(appCards()[1].getAttribute('aria-pressed')).toBe('true');
      expect(appCards()[0].getAttribute('aria-pressed')).toBe('false');
      expect(findButton('Use this icon').disabled).toBeFalse();
    });

    it('imports the chosen app on confirm and emits the returned iconId', async () => {
      await settle();
      await selectTab('apps');
      await settle();

      const picked: IconModel[] = [];
      component.iconPicked.subscribe(i => picked.push(i));

      appCards()[0].click();
      await settle();
      findButton('Use this icon').click();
      await new Promise(resolve => setTimeout(resolve, 200));

      expect(importAppSpy).toHaveBeenCalledOnceWith('app-1');
      expect(picked.map(i => i.id)).toEqual(['icon-9']);
    });

    it('keeps the dialog open with a message when the import fails, and emits nothing', async () => {
      importAppSpy.and.rejectWith(new Error('boom'));
      await settle();
      await selectTab('apps');
      await settle();

      const picked: IconModel[] = [];
      component.iconPicked.subscribe(i => picked.push(i));

      appCards()[0].click();
      await settle();
      findButton('Use this icon').click();
      await new Promise(resolve => setTimeout(resolve, 200));
      await settle();

      expect(picked).toEqual([]);
      expect(fixture.nativeElement.querySelector('.apps-import-error').textContent)
        .toContain('Could not import the icon of Spotify. Try again.');
    });

    it('clears the chosen app when the tab changes', async () => {
      await settle();
      await selectTab('apps');
      await settle();
      appCards()[0].click();
      await settle();

      await selectTab('lunatic');
      await selectTab('apps');
      await settle();

      expect(findButton('Use this icon').disabled).toBeTrue();
    });
  });
});
