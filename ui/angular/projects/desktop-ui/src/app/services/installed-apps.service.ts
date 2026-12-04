import { Injectable, inject } from '@angular/core';

import { ApiService } from '@shared';

export interface InstalledApp {
  id: string;
  name: string;
  fileName: string;
}

// Reads the Windows apps the host found on this PC, through the api client so requests carry its auth.
@Injectable({ providedIn: 'root' })
export class InstalledAppsService {
  private readonly api = inject(ApiService);

  list(): Promise<InstalledApp[]> {
    return this.api.getInstalledApps();
  }

  iconUrl(id: string): string {
    return this.api.getInstalledAppIconUrl(id);
  }

  async importIcon(id: string): Promise<string> {
    const body = await this.api.importInstalledAppIcon(id);
    if (!body?.iconId) {
      throw new Error('installed-apps import answered without an iconId');
    }
    return body.iconId;
  }
}
