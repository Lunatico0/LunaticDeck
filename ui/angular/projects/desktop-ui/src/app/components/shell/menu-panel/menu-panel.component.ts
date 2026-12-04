import { ChangeDetectionStrategy, Component, EventEmitter, HostListener, Output, inject } from '@angular/core';
import { CdkTrapFocus } from '@angular/cdk/a11y';
import { AppStrings } from '@macro-deck/runtime';
import { LocalizationService, ModalComponent } from '@shared';

/**
 * The narrow window's menu: a modal panel over a scrim. It holds what it is given (the sidebar in
 * panel mode), traps the focus while it is on screen and asks to be closed by Escape, a tap on the
 * scrim, or a link followed inside it. Whoever shows it decides when it is gone.
 */
@Component({
  selector: 'app-menu-panel',
  standalone: true,
  imports: [CdkTrapFocus],
  templateUrl: './menu-panel.component.html',
  changeDetection: ChangeDetectionStrategy.Eager,
  styleUrls: ['./menu-panel.component.scss'],
})
export class MenuPanelComponent {
  private readonly localization = inject(LocalizationService);

  @Output() closed = new EventEmitter<void>();

  protected get label(): string {
    return this.localization.translateKey(AppStrings.Nav.Sections);
  }

  // An open modal (the new profile dialog, say) owns Escape: it closes first and this stays.
  @HostListener('document:keydown.escape')
  protected onEscape(): void {
    if (ModalComponent.openCount() > 0) return;
    this.closed.emit();
  }

  /** A link followed to the page already open fires no navigation, so the click itself closes. */
  protected onPanelClick(event: Event): void {
    if ((event.target as HTMLElement | null)?.closest('a[href]')) this.closed.emit();
  }
}
