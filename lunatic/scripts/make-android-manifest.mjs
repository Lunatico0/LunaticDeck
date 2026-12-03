#!/usr/bin/env node
// Writes android.json, the update manifest the phone reads from the latest release:
// {"version":"x.y.z","url":"https://...apk","sha256":"hex"}.
//
// Every check mirrors the app, so a manifest this writes is never one the phone drops:
//   version: SemVer.kt (plain major.minor.patch; the leading "v" the app tolerates is not written)
//   url:     UpdateUrlPolicy.kt (https, GitHub hosts, default port, no user info)
//   sha256:  Sha256.kt (64 hex characters, written lowercase as UpdateManifest.parse stores it)
//   caps:    Updater.kt (16 KB manifest, 64 MB APK)
//
// Usage: make-android-manifest.mjs <apkPath> <version> <url> <outFile>
//   version: the APK's own versionName. Any other value makes the phone offer the same update forever.

import { createHash } from 'node:crypto';
import { readFileSync, statSync, writeFileSync } from 'node:fs';
import { pathToFileURL } from 'node:url';

export const MAX_MANIFEST_BYTES = 16 * 1024;
export const MAX_APK_BYTES = 64 * 1024 * 1024;

const ALLOWED_HOSTS = new Set([
  'github.com',
  'objects.githubusercontent.com',
  'release-assets.githubusercontent.com',
]);
const PLAIN_VERSION = /^(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})\.(0|[1-9][0-9]{0,8})$/;
const SHA256_HEX = /^[0-9a-fA-F]{64}$/;

export function isPlainVersion(version) {
  return typeof version === 'string' && PLAIN_VERSION.test(version);
}

export function isAllowedUrl(url) {
  if (typeof url !== 'string' || url === '') return false;
  let parsed;
  try {
    parsed = new URL(url);
  } catch {
    return false;
  }
  if (parsed.protocol !== 'https:') return false;
  if (parsed.username !== '' || parsed.password !== '') return false;
  // WHATWG URL drops the default port, so any port left here is not 443.
  if (parsed.port !== '') return false;
  return ALLOWED_HOSTS.has(parsed.hostname.toLowerCase());
}

export function androidApkUrl(repository, version, fileName) {
  return `https://github.com/${repository}/releases/download/v${version}/${encodeURIComponent(fileName)}`;
}

export function buildAndroidManifest({ version, url, sha256 }) {
  if (!isPlainVersion(version)) {
    throw new Error(`version "${version}" is not plain major.minor.patch; the phone would ignore it`);
  }
  if (!isAllowedUrl(url)) {
    throw new Error(`url "${url}" is outside the phone's download policy`);
  }
  if (typeof sha256 !== 'string' || !SHA256_HEX.test(sha256)) {
    throw new Error('sha256 must be 64 hex characters');
  }
  const text = `${JSON.stringify({ version, url, sha256: sha256.toLowerCase() })}\n`;
  if (Buffer.byteLength(text) > MAX_MANIFEST_BYTES) {
    throw new Error(`android.json is larger than ${MAX_MANIFEST_BYTES} bytes`);
  }
  return text;
}

export function writeAndroidManifest({ apkPath, version, url, outFile }) {
  const size = statSync(apkPath).size;
  if (size > MAX_APK_BYTES) {
    throw new Error(`the APK is ${size} bytes; the phone refuses anything over ${MAX_APK_BYTES}`);
  }
  const sha256 = createHash('sha256').update(readFileSync(apkPath)).digest('hex');
  writeFileSync(outFile, buildAndroidManifest({ version, url, sha256 }));
  return sha256;
}

function main(argv) {
  const [apkPath, version, url, outFile] = argv;
  if (!apkPath || !version || !url || !outFile) {
    console.error('usage: make-android-manifest.mjs <apkPath> <version> <url> <outFile>');
    process.exit(1);
  }
  try {
    const sha256 = writeAndroidManifest({ apkPath, version, url, outFile });
    console.log(`Wrote ${outFile} (${version}, sha256 ${sha256})`);
  } catch (error) {
    console.error(`error: ${error.message}`);
    process.exit(1);
  }
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
  main(process.argv.slice(2));
}
