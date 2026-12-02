import { Injectable, computed, signal } from '@angular/core';
import { GetConnectSessionResponse } from '@macro-deck/runtime';

// LunaticDeck has no accounts. The Store UI still reads this service, so it stays as a signed-out
// stand-in until the Store is removed; delete it together with the Store.
@Injectable({ providedIn: 'root' })
export class ConnectAccountService {
  readonly session = signal<GetConnectSessionResponse | null>(null);
  readonly isSignedIn = computed(() => false);
}
