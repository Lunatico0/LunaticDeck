import { AppStrings, BackupOperationStage, BackupTrigger, GetBackupStatusResponse } from '@macro-deck/runtime';
import { LocalizationService } from '@shared';

export const BACKUP_CANCEL_KEY_PREFIX = 'backup:';

const ACTIVE_STAGES: ReadonlySet<BackupOperationStage> = new Set<BackupOperationStage>([
  'Preparing',
  'CreatingSnapshot',
  'Encrypting',
  'Saving',
  'Validating',
  'Restoring',
]);

export function isActiveBackupStage(stage: BackupOperationStage): boolean {
  return ACTIVE_STAGES.has(stage);
}

export function isTerminalBackupStage(stage: BackupOperationStage): boolean {
  return stage === 'Completed' || stage === 'Failed';
}

export function backupPercent(operation: GetBackupStatusResponse | null | undefined): number | null {
  if (!operation) {
    return null;
  }
  if (operation.percentComplete !== undefined && operation.percentComplete !== null) {
    return clampPercent(operation.percentComplete);
  }
  if (operation.bytesProcessed != null && operation.totalBytes) {
    return clampPercent((operation.bytesProcessed / operation.totalBytes) * 100);
  }
  return null;
}

export function backupEta(operation: GetBackupStatusResponse | null | undefined,
  localization: LocalizationService): string | null {
  return operation && isActiveBackupStage(operation.stage) ? formatEta(operation.etaSeconds, localization) : null;
}

export function isActiveBackupFor(operation: GetBackupStatusResponse | null | undefined,
  trigger: BackupTrigger): operation is GetBackupStatusResponse {
  return !!operation && operation.kind === 'Create' && operation.trigger === trigger
    && isActiveBackupStage(operation.stage);
}


function clampPercent(value: number): number {
  return Math.min(100, Math.max(0, Math.round(value)));
}

function formatEta(etaSeconds: number | null | undefined, localization: LocalizationService): string | null {
  if (etaSeconds === null || etaSeconds === undefined || etaSeconds < 0 || !Number.isFinite(etaSeconds)) {
    return null;
  }

  if (etaSeconds < 60) {
    return localization.translateKey(AppStrings.Store.EtaSecondsLeft,
      { count: Math.max(1, Math.round(etaSeconds)) });
  }

  return localization.translateKey(AppStrings.Store.EtaMinutesLeft, { count: Math.round(etaSeconds / 60) });
}
