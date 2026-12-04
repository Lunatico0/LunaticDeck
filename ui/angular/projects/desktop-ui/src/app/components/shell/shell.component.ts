import { AfterViewInit, Component, DestroyRef, ElementRef, ViewChild, computed, effect, inject, signal, ChangeDetectionStrategy } from '@angular/core';
import { ModalComponent, ProfileService } from '@shared';

import { NavigationEnd, Router, RouterOutlet } from '@angular/router';
import { toSignal } from '@angular/core/rxjs-interop';
import { filter, map } from 'rxjs';
import {
  NavigationService,
  PostUpdateChangelogService,
  SIDEBAR_COLLAPSED_WIDTH,
  SettingsModalService,
  SidebarNavItem,
  UpdateModalService,
  isWorkspaceConstrained,
} from '../../services';
import { MenuBarComponent } from './menu-bar/menu-bar.component';
import { MenuPanelComponent } from './menu-panel/menu-panel.component';
import { NarrowMenuService } from './narrow-menu.service';
import { StatusbarComponent } from './statusbar/statusbar.component';
import { SidebarComponent, SidebarProfile } from './sidebar/sidebar.component';
import { UpdateModalComponent } from './update-modal/update-modal.component';
import { WhatsNewModalComponent } from './whats-new-modal/whats-new-modal.component';
import { GitHubStarPromptModalComponent } from './github-star-prompt-modal/github-star-prompt-modal.component';
import { GitHubStarPromptService } from '../../services/github-star-prompt.service';
import { MigrationOfferService } from '../../services/migration-offer.service';
import { MigrationWizardService } from '../../services/migration-wizard.service';
import { OnboardingService } from '../../services/onboarding.service';
import { ConnectionPanelComponent } from './connection-panel/connection-panel.component';
import { NotificationPanelComponent } from './notification-panel/notification-panel.component';
import { FooterBarComponent } from './footer-bar/footer-bar.component';

@Component({
  selector: 'app-shell',
  standalone: true,
  imports: [
    RouterOutlet,
    StatusbarComponent,
    SidebarComponent,
    MenuBarComponent,
    MenuPanelComponent,
    UpdateModalComponent,
    WhatsNewModalComponent,
    GitHubStarPromptModalComponent,
    ConnectionPanelComponent,
    NotificationPanelComponent,
    FooterBarComponent,
  ],
  templateUrl: './shell.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./shell.component.scss']
})
export class ShellComponent implements AfterViewInit {
  protected readonly navService = inject(NavigationService);
  protected readonly narrowMenu = inject(NarrowMenuService);
  private readonly router = inject(Router);
  protected readonly profileService = inject(ProfileService);
  protected readonly settingsModal = inject(SettingsModalService);
  protected readonly updateModal = inject(UpdateModalService);
  protected readonly postUpdateChangelog = inject(PostUpdateChangelogService);
  private readonly githubStarPrompt = inject(GitHubStarPromptService);
  private readonly onboarding = inject(OnboardingService);
  private readonly migrationOffer = inject(MigrationOfferService);
  private readonly migrationWizard = inject(MigrationWizardService);

  private readonly githubStarPromptShown = signal(false);

  private readonly shellIdle = computed(() =>
    this.postUpdateChangelog.settled()
    && !this.postUpdateChangelog.isOpen()
    && !this.updateModal.isOpen()
    && !this.settingsModal.isSettingsRoute()
    && this.onboarding.state() === 'done'
    && !this.migrationOffer.pending()
    && !this.migrationWizard.isOpen()
    && ModalComponent.openCount() === 0);

  protected readonly githubStarPromptVisible = computed(() =>
    this.githubStarPrompt.pending()
    && (this.githubStarPromptShown()
      || this.shellIdle()));

  protected readonly collapsedSidebarWidthCss = `${SIDEBAR_COLLAPSED_WIDTH}px`;

  // The full sidebar+main row: its width does not depend on the sidebar's own collapsed state,
  // so measuring it (rather than .shell-main) cannot feed back into itself.
  @ViewChild('shellContent') private shellContent?: ElementRef<HTMLElement>;

  private resizeObserver: ResizeObserver | null = null;

  constructor() {
    inject(DestroyRef).onDestroy(() => this.resizeObserver?.disconnect());
    void this.postUpdateChangelog.load();
    effect(() => this.githubStarPromptShown.set(this.githubStarPromptVisible()));
  }

  protected readonly activeNavAction = computed(() => {
    if (this.navService.isNotificationPanelOpen()) return 'open-notifications';
    return null;
  });

  private readonly url = toSignal(
    this.router.events.pipe(
      filter((event): event is NavigationEnd => event instanceof NavigationEnd),
      map(event => event.urlAfterRedirects),
    ),
    { initialValue: this.router.url },
  );

  /** The narrow bar's Notifications: the very item the sidebar lists, so badge and action are shared. */
  protected readonly notificationsItem = computed<SidebarNavItem | null>(() =>
    this.navService.bottomNavItems().find(item => item.id === 'notifications') ?? null);

  /** Label of the nav item whose route is the page now, for the narrow bar. Empty when none is. */
  protected readonly sectionLabel = computed(() => {
    this.url();
    const items = [
      ...this.navService.mainNavGroups().flatMap(group => group.items),
      ...this.navService.bottomNavItems(),
    ];
    const current = items.find(item => item.route && this.router.isActive(item.route, {
      paths: 'subset', queryParams: 'ignored', fragment: 'ignored', matrixParams: 'ignored',
    }));
    return current?.label ?? '';
  });

  /** In a narrow window there is no fixed sidebar to collapse, so the status bar toggle opens the menu panel. */
  onStatusbarToggleSidebar(): void {
    if (this.narrowMenu.isNarrow()) {
      this.narrowMenu.open();
      return;
    }
    this.navService.toggleSidebar();
  }

  /** An action picked in the narrow menu runs, and the menu is done: it must not sit over its result. */
  onPanelAction(action: string): void {
    this.onNavAction(action);
    this.narrowMenu.close();
  }

  onNavAction(action: string): void {
    if (action === 'open-notifications') {
      this.navService.toggleNotificationPanel();
    }
  }

  protected readonly sidebarProfiles = computed<SidebarProfile[]>(() =>
    this.profileService.sortedProfiles().map(profile => ({ id: profile.id, name: profile.name })));

  onProfileSelected(id: string): void {
    this.profileService.selectProfile(id);
  }

  ngAfterViewInit(): void {
    const element = this.shellContent?.nativeElement;
    if (!element) return;

    this.resizeObserver = new ResizeObserver(entries => {
      const width = entries[0]?.contentRect.width ?? element.getBoundingClientRect().width;
      const rootFontSizePx = parseFloat(getComputedStyle(document.documentElement).fontSize);
      this.navService.setSpaceConstrained(isWorkspaceConstrained(width, rootFontSizePx));
    });
    this.resizeObserver.observe(element);
  }
}
