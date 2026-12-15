# Protocol 1

[The schema](../protocol/v1.json) in this repository owns all JSON response shapes. Each named definition is a complete response. The website carries a generated copy for independent builds. Run `npm run contract -- --sync` there after an approved change and review the diff. Cross-checks compare both parsed schemas. The mod suite validates serialized responses, replacing the live session value before writing fixtures.

One request per TCP connection to `http://127.0.0.1:<port>`. Require HTTP/1.1, the exact numeric Host including port, the selected Origin and no body, query, cookies for authentication or redirects. Send no credentials to other addresses. JSON is UTF-8 and non-cacheable.

| Route | Request | Result |
| --- | --- | --- |
| POST /api/v1/pair | Authorization header with Pair and 12 uppercase hex digits, or Resume and a one-use 64-digit hex ticket, separated by a space | pair, containing a separate 256-bit session |
| POST /api/v1/tab | Authorization header with Bearer and the session, or Refresh and the current tab ticket | tab, containing the current session and a new single-use 256-bit ticket |
| GET /api/v1/status | Authorization header with Bearer, a space and the session | status, including all loaded mods and runtime versions |
| GET /api/v1/world | Same bearer, optionally If-None-Match with the quoted last revision | world and ETag, or empty 304 if unchanged |
| GET /api/v1/items/{page} | Same bearer, zero-based decimal page without leading zeroes | items from the current grant, or empty 204 during capture |
| OPTIONS on those paths | Requested method for that path and only Authorization or If-None-Match header names | Empty 204 and exact CORS grants |

A cryptographically random 48-bit code lasts 120 seconds, permits five failed attempts and is consumed atomically. Closing the unpaired panel cancels the code immediately. Reopen the panel after expiry or lockout for a fresh code. Closing or reopening a paired panel leaves its session active until the first applicable boundary, including world exit, session replacement, revocation, security failure or 24 hours from successful initial pairing. Reopening never extends that limit. After a crash or timeout, clients must obtain a new code in Terraria.

The optional Resume authorization scheme returns the existing pair response and bearer. Only the in-game Reopen dashboard button can mint a Resume ticket. Each ticket is valid for 60 seconds, supersedes the previous one and is consumed atomically. It cannot authorize data reads. A denied origin or Host never reaches redemption. The browser removes the fragment before loading other page scripts. The session bearer never appears in a URL. Use a dedicated trusted origin serving the dashboard directly. Redirects can carry URL fragments to their destination. Browser extensions and local software inspecting launcher arguments are inside the trust boundary.

A paired dashboard can enroll for same-tab recovery through `POST /api/v1/tab` with its bearer. Store only the port and returned tab ticket in tab-scoped session storage. Treat the ticket as a secret. A Refresh exchange consumes it under the grant lock and issues its replacement. A copy cannot be redeemed twice or used as a bearer. The listener retains up to 64 outstanding tickets per grant, evicting the oldest at capacity. These tickets remain separate from the in-game Resume ticket and cannot extend the grant. Disconnect tab clears the local copy. In-game revocation invalidates all copies.

The [world lifecycle](architecture.md#phase-1b) invalidates every code, ticket and bearer when the player leaves, including same-world reconnects. Each authorization creates a new listener and snapshot store. Revocation closes the listener and cancels pending requests. Client code must tolerate a closed listener or rejected request on exit. Null means no world. Revisions start at one, advance on changed values including unload, and are local to one connection. Read status once per pairing and poll world every five seconds, including after 304. Game hooks sample every 60 updates while active. Pauses and background browser throttling can delay updates.

## Item pages

The optional items endpoint extends protocol 1 without changing existing response shapes. Start with page 0. Each response includes protocol, page, total and up to 256 items. Pages are full except for the last one. An empty catalog has a single empty page. The maximum is 131,072 entries. A missing page returns 404. A 404 on the first page also allows older clients to keep serving world data. A capture failure returns 503 with the existing invalid error shape.

Keys use `Terraria/InternalName` or `ModName/InternalName` from the type registry. Numeric types are ordered and local to this game load. Names use the game language at capture and are bounded to 512 UTF-16 code units. Stats retain the default sample’s raw values, including rarity, max stack, copper value, consumable, material and accessory flags, defense, damage, damage class identifier, crit, use time, mana and tool powers. They exclude character modifiers and prefixes. Pages stay fixed until the grant ends. World revisions are independent.

## Compatibility and errors

Errors contain only protocol and error. Invalid framing or method gives 400 invalid, unknown protocol 400 unsupported, unexpected origin or host and disallowed preflight 403 forbidden, unknown route 404 missing, bad credentials 401 unauthorized and exhausted attempts 429 limited. Broken or timed-out connections may close silently. Browsers can hide a rejected preflight behind a network error.

Product versions advance independently. Keep v1 fields and meanings stable. Closed schemas reject additions. Introduce a new path and protocol number for changed shapes, retaining v1 during migration where feasible. Report incompatible versions and require a compatible build before retrying.
