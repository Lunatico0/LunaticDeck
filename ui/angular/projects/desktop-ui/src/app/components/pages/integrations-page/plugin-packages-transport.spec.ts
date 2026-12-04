import { provideZonelessChangeDetection } from '@angular/core';
import { TestBed } from '@angular/core/testing';
import { TransportError } from '@macro-deck/runtime';
import { ApiService } from '../../../shared/transport/api.service';
import { HOST_URL_RESOLVER } from '../../../shared/transport/host-url';

describe('ApiService plugin packages', () => {
  function configure(): ApiService {
    TestBed.configureTestingModule({
      providers: [
        provideZonelessChangeDetection(),
        { provide: HOST_URL_RESOLVER, useValue: async () => null },
      ],
    });
    return TestBed.inject(ApiService);
  }

  it('reads the list from the plugin packages route', async () => {
    const api = configure();
    const fetchSpy = spyOn(window, 'fetch').and.resolveTo(
      new Response(JSON.stringify({ status: 'empty', packages: [] }), { status: 200 }));

    const result = await api.getPluginPackages();

    const [url, init] = fetchSpy.calls.mostRecent().args;
    expect(url as string).toContain('/api/plugin-packages');
    expect((init as RequestInit).method).toBe('GET');
    expect(result.status).toBe('empty');
  });

  it('posts the install to the package route with the id encoded', async () => {
    const api = configure();
    const fetchSpy = spyOn(window, 'fetch').and.resolveTo(
      new Response(JSON.stringify({ success: true, activated: true, rolledBack: false, warnings: [] }), { status: 200 }));

    await api.installPluginPackage('lunatic/audio pack');

    const [url, init] = fetchSpy.calls.mostRecent().args;
    expect(url as string).toContain('/api/plugin-packages/lunatic%2Faudio%20pack/install');
    expect((init as RequestInit).method).toBe('POST');
  });

  for (const reason of ['download', 'checksum']) {
    it(`keeps the ${reason} reason the host gives on a 400`, async () => {
      const api = configure();
      spyOn(window, 'fetch').and.resolveTo(new Response(JSON.stringify({ error: reason }), { status: 400 }));

      const failure = await api.installPluginPackage('lunatic.streaming').catch((error: unknown) => error);

      expect(failure).toBeInstanceOf(TransportError);
      expect((failure as TransportError).status).toBe(400);
      expect((failure as TransportError).code).toBe(reason);
    });
  }

  it('fails with the status when the package does not exist', async () => {
    const api = configure();
    spyOn(window, 'fetch').and.resolveTo(new Response('', { status: 404, statusText: 'Not Found' }));

    const failure = await api.installPluginPackage('missing').catch((error: unknown) => error);

    expect(failure).toBeInstanceOf(TransportError);
    expect((failure as TransportError).status).toBe(404);
  });
});
