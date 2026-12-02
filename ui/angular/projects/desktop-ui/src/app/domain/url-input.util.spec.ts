import { isValidUrl, normalizeHttpsUrl } from './url-input.util';

describe('URL input helpers', () => {
  it('adds https to a URL with no protocol', () => {
    expect(normalizeHttpsUrl('example.com/docs')).toBe('https://example.com/docs');
    expect(normalizeHttpsUrl('localhost:8193')).toBe('https://localhost:8193');
  });

  it('keeps an explicit protocol and template expression unchanged', () => {
    expect(normalizeHttpsUrl('http://localhost:8193')).toBe('http://localhost:8193');
    expect(normalizeHttpsUrl('{{ vars.website }}')).toBe('{{ vars.website }}');
  });

  it('turns a protocol-relative URL into an HTTPS URL', () => {
    expect(normalizeHttpsUrl('//example.com')).toBe('https://example.com');
  });

  it('rejects HTTP(S) URLs with only one slash after the protocol', () => {
    expect(isValidUrl('https:/example.com')).toBeFalse();
    expect(isValidUrl('http:/localhost:8193')).toBeFalse();
  });

  it('accepts correctly formed HTTP(S) URLs', () => {
    expect(isValidUrl('https://example.com/docs')).toBeTrue();
    expect(isValidUrl('http://localhost:8193')).toBeTrue();
  });
});
