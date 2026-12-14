# Protocol 1

[The schema](../protocol/v1.json) in this repository owns all JSON response shapes. Each named definition is a complete response. The website carries a generated copy for independent builds. Run `npm run contract -- --sync` there after an approved change and review the diff. Cross-checks compare both parsed schemas. The mod suite validates serialized responses, replacing the live session value before writing fixtures.

One request per TCP connection to `http://127.0.0.1:<port>`. Require HTTP/1.1, the exact numeric Host including port, the selected Origin and no body, query, cookies for authentication or redirects. Send no credentials to other addresses. JSON is UTF-8 and non-cacheable.

| Route | Request | Result |
| --- | --- | --- |
| POST /api/v1/pair | Authorization header with Pair and 12 uppercase hex digits, or Resume and a one-use 64-digit hex ticket, separated by a space | pair, containing a separate 256-bit session |
| GET /api/v1/status | Authorization header with Bearer, a space and the session | status, including all loaded mods and runtime versions |
| GET /api/v1/world | Same bearer, optionally If-None-Match with the quoted last revision | world and ETag, or empty 304 if unchanged |
| OPTIONS on those paths | Requested method for that path and only Authorization or If-None-Match header names | Empty 204 and exact CORS grants |

A cryptographically random 48-bit code lasts 120 seconds, permits five failed attempts and is consumed atomically. Closing the unpaired panel cancels the code immediately. Reopen the panel after expiry or lockout for a fresh code. Closing or reopening a paired panel leaves its session active until the first applicable boundary, including world exit, session replacement, revocation, security failure or 24 hours from successful initial pairing. Reopening never extends that limit. After a crash or timeout, clients must obtain a new code in Terraria.

The optional Resume authorization scheme returns the existing pair response and bearer. Only the in-game Reopen dashboard button can mint a ticket. Each ticket is valid for 60 seconds, supersedes the previous one and is consumed atomically. It cannot authorize data reads. A denied origin or Host never reaches redemption. The browser removes the fragment before loading other page scripts. The session bearer never appears in a URL. Use a dedicated trusted origin serving the dashboard directly. Redirects can carry URL fragments to their destination. Browser extensions and local software inspecting launcher arguments are inside the trust boundary.

The [world lifecycle](architecture.md#phase-1b) invalidates every code, ticket and bearer when the player leaves, including same-world reconnects. Each authorization creates a new listener and snapshot store. Revocation closes the listener and cancels pending requests. Client code must tolerate a closed listener or rejected request on exit. Null means no world. Revisions start at one, advance on changed values including unload, and are local to one connection. Read status once per pairing and poll world every five seconds, including after 304. Game hooks sample every 60 updates while active. Pauses and background browser throttling can delay updates.

Errors contain only protocol and error. Invalid framing or method gives 400 invalid, unknown protocol 400 unsupported, unexpected origin or host and disallowed preflight 403 forbidden, unknown route 404 missing, bad credentials 401 unauthorized and exhausted attempts 429 limited. Broken or timed-out connections may close silently. Browsers can hide a rejected preflight behind a network error.

Product versions advance independently. Keep v1 fields and meanings stable. Closed schemas reject additions. Introduce a new path and protocol number for changed shapes, retaining v1 during migration where feasible. Report incompatible versions and require a compatible build before retrying.
