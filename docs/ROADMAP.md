# Roadmap

## Phase 0 · tModLoader architectural review

The tModLoader team indicated that world-scoped access is acceptable with a 24-hour backstop for crashes. A new session, normal world exit or the absolute deadline ends the grant, whichever comes first. The independent security controls can end access earlier. Public distribution still requires Phase 1B acceptance and separate authorization.

## Phase 0A · Coming Soon announcement — complete

The shared Cloudflare KV registry publishes `terraria-companion` as `coming_soon` at the intended public site address. [Spreadzies' Projects](https://spreadzies.click/en/projects/) renders an unlinked card with a localized status. Shared navigation lists active sites. Keep this status until an approved launch.

## Phase 1A · Communication, synchronization and development infrastructure

The client builds and installs directly from the checkout. The [loopback bridge](architecture.md) serves immutable snapshots using [protocol 1](protocol.md). The pairing window supports a draggable title bar, an inventory toggle, a corner close button, configurable keys, a cancellable countdown and single-use dashboard reopening. Portable tests and private HTTPS integration cover the real listener with synthetic worlds. Complete live checks for input, changing progression, multiplayer, shutdown and performance.

## Phase 1B · Security hardening, world-scoped authorization and emergency revocation

**Implemented for private development.** Each world session requires fresh consent. A grant survives browser restarts and pauses until its original 24-hour deadline. Startup and world entry discard any previous grant even after a missed exit hook. A separate status service signs short-lived decisions. The mod enforces expiration and revocation independently of browser activity. Tabs share only views for the same grant. Confirm live game transitions, extended pauses, multiplayer disconnects and in-game security notices before acceptance. Production trust, independent hosting and publication approval remain release prerequisites. See the [architecture and acceptance criteria](architecture.md#phase-1b).

## Phase 2 · Game content extraction and synchronization — complete for private development

The [session catalog](architecture.md#item-catalog) captures default vanilla and modded item definitions after pairing. Authenticated [item pages](protocol.md#item-pages) carry namespaced keys, names and base stats. The dashboard reports synchronization and item counts. The Workshop preview and both in-game icons use the same pixel-art avatar as the dashboard. A [rotating tab ticket](protocol.md) lets the paired browser recover after navigation or refresh within the same grant. Live checks with large mod collections and different game languages remain open.

## Subsequent phases

| Phase | Scope |
| --- | --- |
| 3 | Item browsing, filtering and comparison. Investigate reliable armor piece, class variant and set bonus data across mods for Armor Sets |
| 4 | Crafting recipes, ingredient alternatives, relationships and acquisition methods for an interactive crafting tree |
| 5 | Mandatory Boss Checklist integration and progression-aware filtering |
| 6 | Extended game content and additional utilities |
| 7 | Standalone website content and public accessibility on the public origin |
| 8 | Public launch and automated Workshop publication within approved platform rules |
| 9 | Monetization and operational optimization on eligible public pages only |

The game-connected application remains free of advertising, analytics and tracking. Each later phase requires explicit authorization.
