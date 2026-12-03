// Run with: node --test lunatic/scripts/make-android-manifest.test.mjs
// Every rule here mirrors the phone side, so a manifest this script writes is one the app accepts:
// UpdateManifest.kt, SemVer.kt, UpdateUrlPolicy.kt, Sha256.kt and the caps in Updater.kt.

import assert from 'node:assert/strict';
import { mkdtempSync, writeFileSync, readFileSync, rmSync } from 'node:fs';
import { tmpdir } from 'node:os';
import { join } from 'node:path';
import { test } from 'node:test';
import { createHash } from 'node:crypto';

import {
  MAX_APK_BYTES,
  MAX_MANIFEST_BYTES,
  androidApkUrl,
  buildAndroidManifest,
  isAllowedUrl,
  isPlainVersion,
  writeAndroidManifest,
} from './make-android-manifest.mjs';

const HASH = 'a'.repeat(64);
const URL = 'https://github.com/Lunatico0/LunaticDeck/releases/download/v1.2.3/app-release.apk';

test('writes exactly the three fields the phone reads', () => {
  const text = buildAndroidManifest({ version: '1.2.3', url: URL, sha256: HASH });
  assert.deepEqual(JSON.parse(text), { version: '1.2.3', url: URL, sha256: HASH });
});

test('output is one flat object with string values only', () => {
  const parsed = JSON.parse(buildAndroidManifest({ version: '1.2.3', url: URL, sha256: HASH }));
  for (const value of Object.values(parsed)) {
    assert.equal(typeof value, 'string');
  }
});

test('lowercases the hash like UpdateManifest.parse does', () => {
  const text = buildAndroidManifest({ version: '1.2.3', url: URL, sha256: 'AB'.repeat(32) });
  assert.equal(JSON.parse(text).sha256, 'ab'.repeat(32));
});

test('accepts only plain major.minor.patch versions', () => {
  for (const ok of ['0.1.0', '1.2.3', '10.0.999999999']) {
    assert.equal(isPlainVersion(ok), true, ok);
  }
  for (const bad of ['1.2', '1.2.3.4', '01.2.3', '1.2.3-beta.1', 'v1.2.3', '1.2.3 ', '', '1234567890.0.0']) {
    assert.equal(isPlainVersion(bad), false, bad);
  }
});

test('refuses a beta version, which SemVer.kt would drop', () => {
  assert.throws(() => buildAndroidManifest({ version: '1.2.3-beta.1', url: URL, sha256: HASH }), /version/);
});

test('allows only https GitHub hosts on the default port without user info', () => {
  assert.equal(isAllowedUrl(URL), true);
  assert.equal(isAllowedUrl('https://objects.githubusercontent.com/x.apk'), true);
  assert.equal(isAllowedUrl('https://release-assets.githubusercontent.com/x.apk'), true);
  assert.equal(isAllowedUrl('https://github.com:443/x.apk'), true);
  assert.equal(isAllowedUrl('http://github.com/x.apk'), false);
  assert.equal(isAllowedUrl('https://user@github.com/x.apk'), false);
  assert.equal(isAllowedUrl('https://github.com:8443/x.apk'), false);
  assert.equal(isAllowedUrl('https://example.com/x.apk'), false);
  assert.equal(isAllowedUrl('https://github.com.evil.com/x.apk'), false);
  assert.equal(isAllowedUrl('github.com/x.apk'), false);
  assert.equal(isAllowedUrl(''), false);
});

test('refuses a url outside the policy', () => {
  assert.throws(() => buildAndroidManifest({ version: '1.2.3', url: 'https://example.com/a.apk', sha256: HASH }), /url/);
});

test('refuses a hash that is not 64 hex characters', () => {
  assert.throws(() => buildAndroidManifest({ version: '1.2.3', url: URL, sha256: 'a'.repeat(63) }), /sha256/);
  assert.throws(() => buildAndroidManifest({ version: '1.2.3', url: URL, sha256: 'g'.repeat(64) }), /sha256/);
});

test('builds the release asset url under the version tag', () => {
  assert.equal(
    androidApkUrl('Lunatico0/LunaticDeck', '1.2.3', 'app-release.apk'),
    'https://github.com/Lunatico0/LunaticDeck/releases/download/v1.2.3/app-release.apk',
  );
});

test('the manifest stays under the 16 KB cap', () => {
  const text = buildAndroidManifest({ version: '1.2.3', url: URL, sha256: HASH });
  assert.ok(Buffer.byteLength(text) < MAX_MANIFEST_BYTES);
  assert.equal(MAX_MANIFEST_BYTES, 16 * 1024);
  assert.equal(MAX_APK_BYTES, 64 * 1024 * 1024);
});

test('hashes the APK file and writes the manifest', () => {
  const dir = mkdtempSync(join(tmpdir(), 'android-manifest-'));
  try {
    const apk = join(dir, 'app-release.apk');
    const out = join(dir, 'android.json');
    writeFileSync(apk, 'fake apk bytes');
    const expected = createHash('sha256').update('fake apk bytes').digest('hex');
    writeAndroidManifest({ apkPath: apk, version: '1.2.3', url: URL, outFile: out });
    assert.deepEqual(JSON.parse(readFileSync(out, 'utf8')), { version: '1.2.3', url: URL, sha256: expected });
  } finally {
    rmSync(dir, { recursive: true, force: true });
  }
});
