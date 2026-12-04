/** What the host could say about the plugin packages published in the releases. */
export type PluginPackagesStatus = 'ok' | 'empty' | 'unavailable';

/** Why the host refused to install a package (HTTP 400). A missing package is a 404. */
export type PluginPackageInstallError = 'download' | 'checksum';

export interface PluginPackage {
  id: string;
  name: string;
  description: string;
  /** Names of the integrations the package brings. */
  includes: string[];
  version: string;
}

export interface GetPluginPackagesResponse {
  status: PluginPackagesStatus;
  packages: PluginPackage[];
}
