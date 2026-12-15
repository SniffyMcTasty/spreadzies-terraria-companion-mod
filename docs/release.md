# Private builds and publication

Maintain the numeric mod version in build.txt and its notes in [the changelog](../CHANGELOG.md). For the Ubuntu checkout run `.\scripts\release.ps1 -WebHost ubuntu-server` in PowerShell 7.4 or later on the game PC. It reads the private web build inputs over SSH into a temporary directory, checks the local build and runs the browser against the tailnet HTTPS site and the Windows listener. Keep the installed Playwright Chromium version available on the PC. From a prepared pair of sibling checkouts run `.\scripts\release.ps1` (or pass -Web). Install the web dependencies and browser as described there first. This runs portable checks, packages with the installed licensed game and verifies the website and real listener together. It performs no upload.

Keep artifacts private. Packaging checks the embedded tML digest, identity, version and required entries, then records SHA-256 and source revision beside the versioned package. A dirty or unborn revision cannot reproduce local edits. Use a reviewed clean revision for eventual distribution. Installation verifies the destination digest. Keep a known-good private package for rollback with the game closed. Staging profiles under artifacts are disposable.

Push and pull request checks cover portable code only. No Steam credentials, game downloads, release triggers or hosted mod artifacts are configured.

## Private security status

The private Ubuntu service runs separately from the website, its Docker volumes and Caddy. The development signer and HTTPS server share a private operating-system account and host. This is a private test boundary. Production requires separately administered infrastructure and new trust material.

The owner-only directory `~/.local/share/terraria-status-dev` contains a deployed copy of `scripts/dev-status.py`, the signed document, a signing key and a separate HTTPS key and certificate. The server binds only the Tailscale IPv4 address on port 18443. The Windows mod pins the certificate SHA-256 fingerprint and the signing public key. No certificate installation is needed. Keep private files out of both repositories and web mounts.

Run these commands over SSH on the Ubuntu server. Each decision change affects every private client on its next successful check. The timer preserves the current decision.

```bash
cd ~/.local/share/terraria-status-dev
systemctl --user status terraria-status-dev.service terraria-status-refresh.timer
python3 dev-status.py revoke
```

After resolving the incident, run `python3 dev-status.py allow` in the same directory. A new consent flow is required. Stopping the server alone leaves existing signed decisions valid until their deadlines. The signer backdates issue time by five seconds for small host clock differences and signs a 900-second interval. A four-minute user timer runs `python3 dev-status.py refresh`. The mod checks every five minutes and enforces expiration even between checks.

For a new private authority, use an empty mode-0700 directory and Python 3 with cryptography. Run `python3 dev-status.py init --address "$(tailscale ip -4)"` once. Configure the endpoint and both public values in `SecurityWatch.cs`. Run `python3 dev-status.py serve --address "$(tailscale ip -4)"` from that directory as a restarting user service with lingering enabled. Use a separate oneshot user service for refresh, scheduled every four minutes. Back up signing history and keys together. The private certificate lasts one year. Rotate before expiry with a reviewed mod rebuild and updated pins. Preserve monotonic history for the same trust root. A replacement signing authority needs a new audience and history namespace. Never reset history to bypass a rollback rejection.

## Required dependency

Full local builds and loader checks must resolve an enabled, compatible Boss Checklist package from the installed Workshop or local Mods directory. When adding the required reference, verify that isolated packaging can resolve it and report missing or outdated versions before installation. Test absent, disabled, too-old, minimum and newer compatible versions in the licensed loader. Portable listener CI and website tests use synthetic data and do not establish dependency compatibility. Verify the registered entry API in Phase 5.

At eventual publication, verify [Boss Checklist](https://steamcommunity.com/sharedfiles/filedetails/?id=2669644269) is listed as a required Workshop item and test a clean installation with the loader's version check. Keep its package separate.

## Moderation and publication

The tModLoader team raised crash recovery and indicated that a world-session grant with a 24-hour maximum is acceptable. Normal exit, the next session or the deadline ends access, whichever comes first. The mod also enforces independent security decisions and manual revocation. Before public distribution, complete [Phase 1B](architecture.md#phase-1b) acceptance and secure separate publication approval. The public Coming Soon registry card covers only the announcement. Workshop publication and monetization remain separate decisions.

Do not upload even privately, publish packages or create public releases. Silence grants no permission. After moderation clearance and separate publication authorization, recheck the [Workshop terms](https://store.steampowered.com/eula/1281930/) and [tModLoader publishing guidance](https://github.com/tModLoader/tModLoader/wiki/Workshop). Prepare metadata, changelog and versioned files locally. Keep the 512×512 Workshop preview (`icon_workshop.png`) beside `build.txt` in the mod source directory. The [Workshop publisher](https://github.com/tModLoader/tModLoader/wiki/Workshop) uses this file for the listing. The mod uses `icon.png` (80×80) and `icon_small.png` (30×30) in game. Use the installed loader's Workshop publishing interface with the owning Steam session, review visibility, agreements and update target, and confirm manually. Reassess official version-specific staging tools then. No unattended authentication or submission is configured.

The installed 2026.10 loader includes SteamCMDPublishPreparer. Its CI preparation mode consumes an existing published folder and Workshop manifest, stages versioned content and writes publish.vdf for a later submission. It can replace staging files. Consider that step only in an isolated directory after an approved first publication establishes the correct item ID. Neither preparation mode nor SteamCMD submission runs here.
