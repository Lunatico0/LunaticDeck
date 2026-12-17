# ADR 0116: Multiple integrations per plugin

Status: Accepted

## Context

A plugin process hosted exactly one integration, registered under the plugin's own id. A plugin that
wraps a family of related services (a lighting bridge and its entertainment stream, say) had to ship one
package per integration or multiplex everything behind one id, and the host could not tell which part of
the plugin an action, a variable or a configuration belonged to.

Letting a plugin name the integrations it hosts also lets it name an id it does not own. A plugin that
claims a reserved legacy id (`app.macro-deck.*`) would inherit the saved actions, variables and
configuration that older profiles keep under it, so the id a plugin may claim is a trust decision, not a
naming convenience. The payloads that carry an integration id come from the plugin connection and are
untrusted.

## Decision

**The manifest declares the integrations, and the ids are signed.** `integrations` lists each integration
with its own id (see the [manifest reference](../../docs/src/content/docs/reference/manifest.md#integrations)).
Each id is covered by the artifact signature as an `i\t<integrationId>` line of the `macro-deck-plugin/1`
digest, sorted and absent when the manifest declares none, so every signature issued before the field
existed still verifies ([ADR 0029](0029-plugin-packaging-installation-and-supervision.md)). Omitted or
empty means one implicit integration whose id is the plugin id, as before.

**The host negotiates at session creation.** The plugin declares its integrations in the handshake and the
host answers with one result per declared id, accepted or rejected with a reason, and stores the accepted
list in the session registry. The host grants the `integrations.multiple` feature
(`HostApiFeatures.MultipleIntegrations`, part of `HostApiFeatures.All`); a session without it, or one that
declares no list, keeps its single implicit integration. The rejection reasons are the constants of
`IntegrationNegotiationReasons`:

| Reason | Meaning |
| --- | --- |
| `accepted` | Registered under the declared id. |
| `id_not_allowed` | Malformed, or neither the plugin id nor under it (and not a legacy id the plugin may claim). |
| `conflicts_with_built_in` | A built-in integration already owns the id. |
| `duplicate` | The same id appears more than once in the request. |
| `not_trusted` | A reserved legacy id needs a plugin whose active version the host admitted as trusted. |
| `development_plugin` | A reserved legacy id is never granted to a plugin that registered itself. |
| `not_in_manifest` | The installed manifest lists its integrations and this id is not among them. |

**Two ownership rules decide which id a plugin may claim.**

- **R1, the id is the plugin's.** The plugin id itself, or a dotted child of it, is owned outright
  (`MacroDeckId.IsOwnedBy`, whole segments compared ordinally).
- **R2, a legacy id needs all three conditions.** A reserved legacy id belongs to no plugin id, so only a
  plugin whose *active* version carries the `Trusted` verdict (an older trusted install does not vouch for
  an unsigned update), whose id starts with the first-party prefix `com.codebypittana.lunaticdeck.` (the older `io.github.lunatico0.lunaticdeck.` stays reserved too), and
  that the host launched itself (`Managed` origin) may claim one. The first condition that fails names the
  rejection. A fixed allowlist of ids was considered and dropped: it would be a second list to keep in
  step with the signed artifact, where the prefix and the verdict already come from it.

**The first-party prefix is reserved.** R2 only means something if nobody else can hold the prefix, so the
installer refuses a package whose id starts with it unless its signature is trusted: an unsigned one fails
with `UnsignedNotPermitted`, whatever consent, developer mode or test build was given. A failed
verification keeps failing under its own existing error.

**One adapter per accepted integration.** The registrar registers a separate adapter for each accepted
id, so the host, the UI and saved profiles see distinct integrations. Capability kinds keyed by plugin
rather than by integration (icons, localization, battery, widget types, layouts, devices, folder views,
screen savers, video streams) stay on the implicit integration whatever id the declaration names.

**Calls from the plugin to the host are routed by a validated integration id.** A host call may carry an
`integrationId`. Absent, or equal to the plugin id, it is the implicit integration. Any other value is
taken only when the plugin's current session holds `integrations.multiple` and the host accepted that id
at session creation; otherwise the call fails with `INVALID_PAYLOAD`. The error text does not echo the id,
so a plugin cannot use it to probe what the host knows.

**A plugin migration may only answer for its own integrations (MD2).** A migration answers over the
connection, so the integration id in a result is untrusted. The host wraps each plugin migration and drops,
with a warning, any action or configuration result that names an integration not registered for that same
plugin, and any action result with an empty `ActionId` (the stored block would otherwise be resolved from
its combined type string, which can name another integration than the one checked). A dropped action
becomes the placeholder for an action with no equivalent, and a dropped configuration entry is not created.

## Consequences

- A plugin can host several integrations from one package, and the host treats each as its own
  integration. A host that predates the field ignores it and treats the plugin as a single integration.
- Claiming a legacy id is tied to the signature chain, so a plugin cannot take over a built-in
  integration's saved data by declaring its id.
- "Trusted" today chains to Macro Deck's signing root. Until LunaticDeck has its own signing authority
  (stage 8), no first-party plugin can be Trusted, so LunaticDeck's own integrations stay built in.
- Deferred to stage 8: integration-level hosting in the SDK, the test fixture, first-party UI, analyzers
  for the new surface, and extracting the built-in integrations into plugins.
- Known gaps, accepted for now:
  - Offline mode restores only the implicit integration.
  - Child snapshots are deleted only when the plugin is uninstalled.
  - `ForgetAsync` clears variables of the plugin id only, not of its other integrations.
  - Variable history windows are keyed by plugin, not by integration.
  - The installer's Inspect preview does not warn that a package will be refused for the reserved prefix.
  - Unsigned plugins already installed under the prefix before this change keep running.

## References

- [ADR 0029](0029-plugin-packaging-installation-and-supervision.md),
  [ADR 0107](0107-built-in-integrations-are-built-as-extractable-plugins.md),
  [ADR 0112](0112-a-trusted-plugin-id-stays-with-its-publisher.md)
- `PluginIntegrationNegotiator`, `FirstPartyPluginIds`, `RemotePluginIntegrationRegistrar`,
  `PluginCallbackRouter.TryResolveIntegration`, `MigrationActionRegistry`
