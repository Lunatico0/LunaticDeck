import { ChangeDetectionStrategy, Component, EventEmitter, Output, ViewChild, computed, inject, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { AppStrings } from '@macro-deck/runtime';
import { ButtonComponent, InputComponent, LocalizationService, ModalComponent, ProfileService, TranslatePipe, dismissModal } from '@shared';

let nextId = 0;

/**
 * Asks for a name and creates a profile with it. Closes (`closed`) when the profile exists or the
 * user backs out; a failure keeps it open with the reason in text, so the name can be fixed.
 */
@Component({
  selector: 'app-new-profile-dialog',
  standalone: true,
  imports: [FormsModule, ModalComponent, ButtonComponent, InputComponent, TranslatePipe],
  changeDetection: ChangeDetectionStrategy.OnPush,
  templateUrl: './new-profile-dialog.component.html',
  styleUrls: ['./new-profile-dialog.component.scss'],
})
export class NewProfileDialogComponent {
  private readonly profiles = inject(ProfileService);
  private readonly localization = inject(LocalizationService);

  @Output() closed = new EventEmitter<void>();

  @ViewChild(ModalComponent) private modal?: ModalComponent;

  protected readonly inputId = `new-profile-name-${nextId++}`;
  protected readonly errorId = `${this.inputId}-error`;

  protected readonly name = signal('');
  protected readonly creating = signal(false);
  protected readonly error = signal<string | null>(null);

  private readonly trimmed = computed(() => this.name().trim());
  protected readonly canSubmit = computed(() => this.trimmed().length > 0 && !this.creating());

  private finished = false;

  protected async submit(): Promise<void> {
    if (!this.canSubmit()) {
      return;
    }
    // Set before the first await, so a second submit in the same tick finds it already taken.
    this.creating.set(true);
    this.error.set(null);

    const result = await this.profiles.createProfile(this.trimmed());
    this.creating.set(false);

    if (!result.success) {
      this.error.set(result.error?.message || this.localization.translateKey(AppStrings.Nav.NewProfileFailed));
      return;
    }
    this.finish();
  }

  protected cancel(): void {
    this.finish();
  }

  private finish(): void {
    if (this.finished) {
      return;
    }
    this.finished = true;
    dismissModal(this.modal, () => this.closed.emit());
  }
}
