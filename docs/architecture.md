# Local connection

## Current private build

The Companion button below the inventory’s accessory slots and the configured companion key toggle the same window. Opening it while unpaired starts the security check, then opens a local listener and shows a private code with its remaining time. Drag the title bar to move the panel, including during the security check. The position stays in memory until the mod reloads and adjusts to fit the current UI scale and screen size. The corner X closes the window even while the check is pending. Closing the window before pairing cancels the code. Expiry closes the window and listener. Open dashboard launches the configured page. The listener checks the exact origin and numeric loopback authority before exchanging the code for a random session bearer. Once paired, the window can be toggled freely. Its Reopen dashboard button mints a short-lived, one-time ticket that restores the existing session. Revoke, configuration changes and mod unload close the listener.

Game hooks publish immutable world snapshots. A session fixes the mod list until reload. The browser polls the world revision every five seconds. The mod repository owns the wire contract. No server receives playthrough data.

Trusted boundaries include the local machine, browser extensions and every script served by the chosen origin. A malicious local process can impersonate a vacant port. Use a dedicated trusted origin, protect its deployment and never enter a code after a bind error. Future advertising requires a separate isolated origin without access to the dashboard.

The listener uses IPv4 TCP directly, avoiding HTTP.sys URL reservations. It accepts eight handlers, a bounded backlog, 8 KiB of ASCII headers, at most 64 fields and five seconds per connection. Duplicate fields and transfer encoding are rejected. There is no filesystem, command or gameplay route. Native software can forge Origin and Host, so every data read also requires the bearer. Revocation stops new reads and cancels pending work. It cannot erase information already displayed. An unused challenge times out after two minutes and the next input update closes the socket.

## Item catalog

After pairing, the game thread reads default samples in ascending type order from tModLoader’s `ContentSamples.ItemsByType`. It skips air, missing samples and deprecated types. Each input update takes at most 256 samples and stops after reaching a 1.5 ms time budget between samples. This also works when gameplay updates are paused. No new items are instantiated and no player inventories, assets or tooltips are inspected.

Only the complete catalog reaches the listener. Each immutable record carries the runtime type, a stable namespaced key, the localized name and selected base stats. The [paged contract](protocol.md#item-pages) keeps serialization on the listener thread. All pages within a grant come from the same snapshot. Reopening a paired dashboard keeps it, while session retirement releases the catalog and rejects late publication. Capture errors leave the world connection available.

## Check the installed client

1. Start the local website. Enable the package in Manage Mods, reload, check the client log for load errors and join a test world. Confirm there is no automatic launch or listener.
2. Select Companion below the accessory slots or press the configured companion key to read the code and select Open dashboard. Check the exact dashboard origin, enter the private overlay code and allow browser access if prompted. Compare the versions, mod count and world values with the game. Toggle the game window and confirm the dashboard still updates. Close all browser tabs and use Reopen dashboard to resume. Open another dashboard tab.
3. Change a progression flag through normal play and check both tabs and the last sync time. Leave the world. Confirm both views clear, then rejoin and pair with a new code. Repeat in multiplayer when available.
4. Revoke in a world. Both tabs should clear within a poll or timeout. Check that Get-NetTCPConnection -LocalPort 18765 -State Listen finds no listener. Pair again and check that disabling the connection, unloading the mod or closing the game also closes the port. Home and help remain usable.
5. Repeat from a restricted HTTPS origin in Chrome and Edge. Test permission denial and recovery in site settings when offered. Compare Firefox separately. The portable harness cannot establish game hook behavior, performance or interactive permission prompts.

## Phase 1B

### World-scoped authorization

Local player entry enables pairing. Load, unload, save-and-quit and multiplayer disconnect retire the previous connection. Each new grant owns a distinct monitor, listener and snapshot store. Their object lifetimes isolate callbacks without exposing world identifiers. The mod owns both authorization and security enforcement. The browser can redeem a player-issued credential and relinquish its own view.

1. **Start closed.** On load or reload, discard all credentials. Give each runtime world entry a fresh generation, even for the same save or multiplayer server. World load alone grants nothing. Require an explicit in-game action and valid independent security status before pairing. Bind the listener, immutable snapshot store, pending requests and credentials to this generation.
2. **Pair and reopen.** A single-use code lasts 120 seconds with the existing attempt limit. Closing an unused challenge cancels it. A paired player can mint a single-use, 60-second reopening ticket in Terraria. Only the latest ticket is valid. Redeem either atomically against the active generation and current security status. Keep the bearer in memory. A paired tab can exchange its [single-use tab ticket](protocol.md) to recover on reload or navigation. Every exchange checks the active generation and preserves the deadline. Reopening cannot create a grant after revocation.
3. **Maintain authorization.** The first successful pairing starts an absolute 24-hour limit for the current world session. Refresh, navigation, closing every tab, browser restart, pausing, temporary network loss, reopening tickets and signed status refreshes never reset the deadline. No browser inactivity timeout applies. A browser that loses its in-memory credential can return through Reopen dashboard.
4. **Revoke atomically.** At the 24-hour deadline or on world exit, unload, multiplayer disconnect, session replacement, manual revoke, disable, security-sensitive configuration change, mod unload, game shutdown, global revocation or invalid/expired security status, invalidate the generation first. Clear all codes, tickets, bearers and snapshots. Close the panel and listener, cancel pending work and reject late callbacks. Reentry and service recovery require fresh in-game consent.
5. **Isolate concurrent operations.** Serialize grant changes with pairing, ticket redemption and request admission. Keep reads attached to the captured generation and snapshot store. Check validity again before writing a response, including a 304. Cancel old sockets and discard queued responses on transition. Never repoint a prior handler or publisher at a new world's data. Bytes already delivered cannot be recalled.

### Crash recovery and absolute expiry

The mod starts with no grant. On mod load, world load and local player entry it tears down the prior listener and cancels any pending security check before allowing a new pairing. If the process terminates abruptly, its listener and in-memory credentials disappear with it. The security service distributes signed policy and holds no player sessions. A restarted client verifies fresh status and requires a new code even on the same world and port. The signed rollback history survives restart and confers no access.

While the process runs, the mod schedules the earlier of the signed status deadline and the original grant deadline, checked against UTC and monotonic elapsed time. The same check guards reads, responses and reopening when a timer callback is delayed. Expiry closes the listener, cancels outstanding work and invalidates the bearer and every pending reopening ticket, even with no tabs open. The next game update displays the timeout notice. Fresh pairing in the same world is allowed.

**Listener decision.** Keep the bounded loopback-only listener open during pairing and the authorized world session. Stopping on tab inactivity would make interrupted tabs depend on another in-game action and let browser activity influence availability. Closing at cancellation, expiry or revocation bounds exposure. Host, origin, credential and security checks still apply to every protected request. The security monitor has its own lifecycle, independent of HTTP traffic.

### Independent signed security status

- Fetch a signed status document from an independently administered service. Keep distribution, signing authority and trust configuration separate from the public site and play application. Embed the verification trust anchor and approved endpoint policy in the mod. Send no game information, session secrets or player identifiers. Web content cannot set the endpoint, trust keys, clock, polling interval or decision.
- Check status before issuing access. Poll approximately every five minutes throughout authorization using a real-time scheduler independent of game ticks, browser tabs and listener activity. Enforce expiry on a separate deadline and at every grant or read, including after sleep. Dispatch notifications inside Terraria on the game thread. A paused UI may defer drawing, never enforcement.
- Verify the cryptographic signature over the defined payload and validate its schema, audience, decision, sequence, issue time and expiry. Require a positive signed lifetime of at most 15 minutes. Enforce the earlier of signed expiry and a monotonic deadline. Fail closed on untrustworthy time. Recheck time after process suspension.
- Persist the highest accepted signed sequence and its signed payload independently of player credentials, including revoked decisions. Reject lower sequences and conflicting content at the same sequence. An identical valid response cannot extend its original deadline or restore a grant. Serialize durable updates before allowing access and fail closed on corrupt state or failed persistence. A delayed earlier response cannot undo a newer revocation. Use [signed metadata freshness and rollback checks](https://theupdateframework.github.io/specification/latest/) as design guidance.
- Missing initial trust, invalid signatures or content, rollback, expiration and an authenticated global stop block pairing and revoke active access immediately. A transport outage can rely only on an already verified, unexpired decision until its original deadline. Never grant a grace period or wait for the next poll after expiry. Enforce a global stop immediately upon receipt. A fresh valid allow decision only permits a new consent flow.
- The [private service](release.md#private-security-status) signs an ASCII payload using ECDSA P-256 and SHA-256. The mod accepts a two-field JSON object containing `payload` and a base64 DER `signature`. The payload is `terraria-companion-dev-v1|sequence|epoch|issued|expires|decision`. Numbers are unsigned decimal, times are Unix seconds, and decisions are `allow` or `stop`. Every emergency stop increments the epoch so an intervening recovery still invalidates an older grant.
- The last verified signed document under `SpreadziesTerrariaCompanion/security-dev-v1.json` in the tModLoader profile records the sequence and exact payload. An exclusive file lock and replacement serialize updates. A corrupt record blocks access. This assumes trusted local storage. The browser has no write path to it.

### Acceptance criteria

Use the actual listener with synthetic worlds, controllable time and a test signing authority, then exercise loader hooks and browser behavior in a private game. Coordinate browser coverage with the website repository.

| Scenario | Required result |
| --- | --- |
| Startup, entering a world, game restart or mod reload | No automatic grant. An explicit action in a loaded world and valid security status are required. |
| Refresh, navigation, new tabs, closing the last tab, restarting the browser or a temporary network outage | The same world remains authorized. The same tab reconnects on refresh and navigation. Reopen works after prolonged inactivity with a newly issued ticket. |
| Long play beyond one hour and pauses spanning several checks | Authorization survives while status is valid and the grant is younger than 24 hours. Poll every five minutes even with zero tabs. |
| Absolute session deadline | With fresh signed status, reopen just before 24 hours. Verify access at 23:59:59, then deny at 24:00:00 with no browser activity and with callbacks delayed. Fresh consent creates a new grant. |
| Missed exit or crash | Enter a new session without the previous exit hook. Restart the listener process on the same port without graceful shutdown. Reject the former bearer and reopening ticket. |
| Pairing and reopening boundaries | Check cancellation, attempt limits, single redemption under contention, supersession and rejection at 120 and 60 seconds respectively. |
| Exit or unload during pairing, after pairing and with an outstanding ticket | Reject the old code, every bearer and all tickets immediately. Repeat for the same save and a different world. Both require new consent. |
| Multiplayer disconnect and reconnect to the same server | Revoke on disconnect and require fresh consent, including during a pending read. |
| Manual revoke, disable, security configuration change, mod unload and shutdown | Stop reads across all tabs, reject retries and pending handshakes, clear secrets and close the listener. |
| Global stop with all tabs closed, including while paused | Enforce the next authenticated revocation immediately, show an independent game notice and deny reopening. |
| Manifest expiry with no tabs and an unavailable service | Access ends at the signed deadline even between polls. Reject absent, malformed, incorrectly signed, future-dated, overlong and expired status. |
| Replay, rollback, restart, clock changes and recovery | Reject older or conflicting status, handle duplicates without extending expiry, preserve rollback protection across restart. A recovered service never restores prior grants. |
| Concurrent pairing, reopening, publication, reads and world replacement | Race blocked requests, queued sockets, delayed security replies and rapid port reuse. No earlier credential or request can return a new world's snapshot. |
| Compromised web client | Client activity cannot change policy, suppress checks or notices, prolong a grant, reauthorize after revocation or select another world. |

### Deployment boundaries

| Origin | Responsibility |
| --- | --- |
| `terraria-companion.spreadzies.click` | Public information and standalone tools |
| `play.terraria-companion.spreadzies.click` | Dedicated future game application, with no ads, analytics or tracking |
| `dev.terraria-companion.spreadzies.click` | Private HTTPS development over Tailscale |
| Independent security service | Signed security decisions fetched directly by the mod |

The production target uses the play origin and the listener rejects the public root. Private builds use the development security authority. Production requires its own reviewed trust configuration. Keep local and private targets explicit. The public root must never receive a ticket or game data.

## Progression dependency

Boss Checklist is mandatory. The supported minimum for the current loader is **2.2.4**. The installed tModLoader 2026.10.3.1 loads this Workshop build alongside the companion. This is a conservative support floor for the documented Terraria 1.4.4 interface. The earliest compatible historical version and the complete data contract still require runtime testing.

Declare `modReferences = BossChecklist@2.2.4` in `build.txt` when enforcing the dependency. The private package currently lacks that declaration. Use tModLoader's [minimum reference version](https://github.com/tModLoader/tModLoader/wiki/Expert-Cross-Mod-Content#minimum-reference-version) and [required mod references](https://github.com/tModLoader/tModLoader/wiki/build.txt).

Phase 5 uses the documented `Mod.Call` message `GetBossInfoDictionary` at or after `PostAddRecipes` so registrations are complete. Use entry keys and source identities, boss/mini-boss/event classifications, intended progression values and supported metadata. Evaluate each registered `downed` predicate on the game thread for the current world and publish only the resulting data. Preserve unknown states if a predicate fails. A predicate supplies the registered defeat condition and its current result, without guaranteeing a human-readable rule. Verify the API version argument and result types with the minimum supported package. See [Boss Checklist's 1.4.4 mod calls](https://github.com/JavidPack/BossChecklist/wiki/%5B1.4.4%5D-Other-Mod-Calls#requesting-boss-data).

Use the common registration API across content mods. Avoid per-mod dependencies, private fields, copied code and reflection. Terraria and tModLoader supply crafting recipes directly. Recipe Browser is outside the dependency set. See [build and Workshop requirements](release.md#required-dependency).
