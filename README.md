# BIZOMAT – CAD

BIZOMAT CAD Automation: the SOLIDWORKS MCP server, the CAD automation engine, the BIZOMAT CAD add-in for SOLIDWORKS,
the Companion and the Windows installer. AI apps (Claude, ChatGPT and other MCP clients) call its `sw_` tools; the
server checks each sketch and feature with its own CAD kernel and sends the work to SOLIDWORKS on the person's own
computer, where the add-in builds native SOLIDWORKS features. It runs on **Cloudflare**.

Formerly CADOS by KEVOS; the code keeps OpenSketch as its internal name (the `opensketch` package, `OPENSKETCH_*`
settings, the add-in's COM ids and file names). The BIZOMAT website and Project Management are in a separate
repository, [`kevinjogin/bizomat-site`](https://github.com/kevinjogin/bizomat-site). How the
two work together: [docs/SITE-CAD-INTEGRATION.md](docs/SITE-CAD-INTEGRATION.md).

- Repository: `kevinjogin/bizomat-cad` (private). Default branch `main`.
- Production: the Cloudflare Worker `kevos-solidworks-mcp` and its container, deployed with wrangler (section 9).
- Public address: <https://bizomat.ai/cad> (through the website's Worker). Old host kept for programs:
  `cados.kevos.com`.
- Versions on `main` (9 Nov 2026): server 0.8.0 (`pyproject.toml`), add-in and installer 0.13.0
  (`solidworks/Directory.Build.props`).
- Project instructions for AI coding agents: [CLAUDE.md](CLAUDE.md). The earlier product README (what the AI can do,
  install and use): [docs/README-cad-guide.md](docs/README-cad-guide.md).

## Contents

1. [Product purpose](#1-product-purpose)
2. [Architecture](#2-architecture)
3. [How the Site and CAD communicate](#3-how-the-site-and-cad-communicate)
4. [Folder structure](#4-folder-structure)
5. [Dependencies](#5-dependencies)
6. [Local setup](#6-local-setup)
7. [Environment variables and secrets](#7-environment-variables-and-secrets)
8. [Testing](#8-testing)
9. [Deployment](#9-deployment)
10. [The add-in, the installer and releases](#10-the-add-in-the-installer-and-releases)
11. [GitHub Actions](#11-github-actions)
12. [Recovery and maintenance](#12-recovery-and-maintenance)
13. [Repository history](#13-repository-history)
14. [Security rules](#14-security-rules)

## 1. Product purpose

- **SOLIDWORKS MCP server** (`opensketch/mcp_server.py`, `sw_tools.py`): one MCP server with 34 tools at `/mcp` (and
  the older `/solidworks/mcp`), signed in with OAuth (`mcpauth.py`): sketches, features, assemblies, drawings,
  exports, previews, measurements, the self test.
- **CAD automation engine**: the feature registry (`opensketch/features/`), the build123d/OpenCascade kernel
  (`geometry.py`, `assembly.py`, `inspection.py`, `measure.py`, `preview.py`, `importer.py`) and the sketch solver
  (`opensketch/solver/`, JavaScript). Every feature is checked and its result predicted before SOLIDWORKS sees it.
- **Device bridge** (`swbridge.py`, `devicebridge.py`): the link that paired Windows computers poll over outgoing HTTPS
  (`/v2/device/*`, signed both ways), with every command recorded in `bridge.sqlite`.
- **Accounts and pages**: sign-in, Sign in with BIZOMAT, Google sign-in, invites, the owner's Admin page, the signed-in app (Home, CAD
  Assistant, SOLIDWORKS, Tools, History, Settings) and the public product pages under `/cad`.
- **Status in BIZOMAT ERP** (`erpstatus.py`): each account's computers, recent jobs and AI assistants, reported to
  BIZOMAT ERP in a background thread when the BIZOMAT client secret is set (only accounts whose email is proven).
- **BIZOMAT CAD for Windows** (`solidworks/`): the SOLIDWORKS add-in (C#, .NET Framework 4.8, COM `ISwAddin`), the
  Companion tray app (`KEVOS.Companion.exe`) that holds the signed link and hands commands to the add-in over a
  local named pipe, and `OpenSketchSW.exe`.
- **Windows installer** (`installer/`): one WiX 5 MSI, "BIZOMAT CAD Automation for SOLIDWORKS", that installs the
  add-in and the Companion; its build, development signing and release.

## 2. Architecture

```
AI app (Claude, ChatGPT, ...) --MCP over https--> /mcp  (bizomat.ai/cad)                 
                                                    |
  Cloudflare Worker, one container ---------------------------------------------------------------
  |  python -m opensketch --supervise   :8080 (listens on ::, reached only through the Worker)
  |    MCP tools -> feature checks (kernel, solver) -> command queue (swbridge / devicebridge)
  |    /data, copied to an R2 bucket: accounts, OAuth grants, keys, bridge.sqlite, uploads
  ------------------------------------------------------------------------------------------------
                                                    ^
                     outgoing https long poll       |  signed commands and results
                                                    |
  Windows computer: KEVOS Companion (tray, paired) --named pipe--> BIZOMAT CAD add-in inside SOLIDWORKS
```

- **One process, supervised.** The image's CMD is `python -m opensketch --host :: --port 8080 --no-browser
  --supervise`: `supervisor.py` restarts the server after 120 s without a health answer.
- **CAD work** runs in worker processes (`cadworker.py`), at most `OPENSKETCH_CAD_LANES` at once, or in threads with
  `OPENSKETCH_CAD_WORKERS=0`.
- **SOLIDWORKS is the master copy.** The server keeps no SOLIDWORKS document; reads export a STEP of the bodies that
  changed.
- **Contracts:** the feature format (`docs/DOCUMENT.md`) between the AI, the kernel and the add-in; the bridge
  protocol (`docs/BRIDGE-PROTOCOL.md`) between the server, the Companion and the add-in. Change the document first.
- **Not production:** `windows/` (running the server on one Windows PC).

## 3. How the Site and CAD communicate

In short (the full contract, with a change checklist: [docs/SITE-CAD-INTEGRATION.md](docs/SITE-CAD-INTEGRATION.md)):

- Cloudflare routes send CAD's requests on bizomat.ai to this server's Worker, which hands them to the container on
  port 8080.
- Its public address is `OPENSKETCH_PUBLIC_URL = https://bizomat.ai/cad`. `opensketch/canonical.py` takes the `/cad`
  prefix off and writes it back into links, redirects and cookies; the OAuth issuer is `https://bizomat.ai/cad`.
- The root paths it keeps on bizomat.ai (`/mcp`, `/solidworks/mcp`, `/oauth/...`, `/v2/...`, `/healthz`, the OAuth
  `/.well-known/` documents) are listed in the site's `CAD_PATHS` and in `canonical.py` (`KEEP_PREFIXES`). Never
  change the MCP endpoints, OAuth paths or the device API without the site repository: AI apps and paired computers
  depend on them.
- The two apps share no database, queue or secret. The footer text and brand follow the website's
  `src/config/platform.ts` and `shared/brand/` (`opensketch/brand.py` repeats them).
- The site repository holds a pinned, read-only copy of one commit of this repository (`apps/cad`, commit `e669cc6`).
  Change CAD only here.

## 4. Folder structure

| Path | What |
| --- | --- |
| `opensketch/` | The server: `server.py` (app, routes), `mcp_server.py`, `sw_tools.py`, `sw_selftest.py` (MCP), `swbridge.py`, `devicebridge.py` (computers), `auth.py`, `accounts.py`, `oauth.py`, `mcpauth.py` (sign-in), `canonical.py` (the `/cad` prefix), `site.py`, `app_pages.py`, `brand.py` (pages), the kernel modules, `features/`, `solver/`, `cadworker.py`, `supervisor.py`, `persist.py`, `store.py`, `static/` |
| `tests/` | Python tests (`pytest`), including the stand-in Companion `bridge_fakes.py` and the slow end-to-end tests |
| `solidworks/` | BIZOMAT CAD for Windows: `src/Addin` (the SOLIDWORKS add-in), `src/Companion`, `src/App` (`OpenSketchSW.exe`), `src/Core`, `src/Shared`; `tests/`; `package/` (manual package, launcher macro); `build.sh`; `Directory.Build.props` (the version) |
| `installer/` | The MSI: `KEVOS-Bridge.wxs` (WiX 5), `build.ps1`, `sign-development.ps1`, `signing/` (the public development certificate and its notes) |
| `backups/installer/` | Released installers kept as they were: `original/2026-11-07` (0.13.0, the released MSI) and `development-signed/`. Never overwritten |
| `docs/` | The feature format, the bridge protocol, add-in architecture, install, build, signing, security, versions, release notes, test report, troubleshooting; the integration contract; the earlier README |
| `windows/` | Running the server on one Windows PC: `setup.ps1`, `start.ps1`, `update-addin.ps1`, `connect-claude.ps1` |
| `tools/laptop/` | The owner's laptop tools: `cloudflare.ps1` (publishing installers, Cloudflare deploys and status) |
| `cloudflare/mcp/` | The Cloudflare Worker and Container that run CAD (section 9) |
| `.github/workflows/`, `.github/scripts/` | CI, the add-in and installer builds, releases (section 11); `image-smoke.sh`, `test-install.ps1`, `test-upgrade.ps1` |
| `Dockerfile` | The production image (Python 3.12, with the add-in built in a .NET 8 stage) |
| `pyproject.toml`, `requirements.txt`, `requirements-dev.txt`, `package.json` | Python package and pinned dependencies (with hashes); the solver's Node package |

## 5. Dependencies

- **Python 3.12** with the pinned packages in `requirements.txt` (the image) and `requirements-dev.txt` (tests),
  installed with hashes. Main libraries: FastAPI/Starlette, the MCP SDK, build123d and OpenCascade (OCP), uvicorn.
- **Node.js 20 or newer** for the sketch solver (`npm test`); Node 22 for `cloudflare/mcp`.
- **.NET 8 SDK** to build and test the add-in and Companion (`bash solidworks/build.sh test`, on Linux or Windows; the
  targets are .NET Framework 4.8 with the SOLIDWORKS 2022 interop embedded).
- **Windows with WiX 5** to build the MSI (`installer/build.ps1`; CI does it on `windows-latest`). SignTool from the
  Windows SDK for signing.
- **Docker** for the production image; `wrangler` (pinned in `cloudflare/mcp`) for deploys and operations.
- **On each user's computer:** Windows x64 and SOLIDWORKS (built against the 2022 interop).
- **External services:** Cloudflare (Workers, Containers and R2: hosting), BIZOMAT sign-in and BIZOMAT ERP's CAD status on bizomat.ai (optional), Google sign-in (optional), Cloudflare R2 for public installer downloads
  (`bizomat-downloads`, published from the laptop), Cloudflare DNS for the old hosts.

## 6. Local setup

```bash
git clone https://github.com/kevinjogin/bizomat-cad.git
cd bizomat-cad
python3.12 -m venv .venv && . .venv/bin/activate
pip install -r requirements-dev.txt && pip install --no-deps -e .
npm ci
python -m opensketch --no-browser      # http://127.0.0.1:8000
```

There is no server password. Until the first account exists the server is open only to this machine; a public server
(`OPENSKETCH_PUBLIC_URL` set, or any outside request) shows only the setup page, where the first person to create an
account becomes the owner.

The production image:

```bash
docker build -t bizomat-cad .
docker run -p 8080:8080 -e OPENSKETCH_PUBLIC_URL=http://localhost:8080 -v bizomat-cad-data:/data bizomat-cad
```

The add-in and Companion: `bash solidworks/build.sh test` (.NET 8 SDK). The MSI, on Windows: `installer/build.ps1`
(steps and options in [docs/KEVOS-BUILD.md](docs/KEVOS-BUILD.md)). The Windows PC server: [windows/README.md](windows/README.md).

## 7. Environment variables and secrets

Values are never in the repository. Production secrets are Worker secrets (`npx wrangler secret list
--name kevos-solidworks-mcp` shows names only).

**Server settings** (`vars` in `cloudflare/mcp/wrangler.jsonc`, Worker secrets, or the environment of a local run)

| Name | Meaning |
| --- | --- |
| `OPENSKETCH_DATA` | Data folder: accounts, OAuth grants, keys, `bridge.sqlite`, uploads (`/data` in the container) |
| `OPENSKETCH_PUBLIC_URL` | The public address: `https://bizomat.ai/cad` in production |
| `OPENSKETCH_REDIRECT_HOSTS` | Old hosts that keep working for programs and send pages to the public address |
| `OPENSKETCH_ALIAS_HOSTS`, `OPENSKETCH_MCP_URL` | Other addresses of the same server; the connector address shown to people |
| `OPENSKETCH_REQUIRE_SIGNIN` | Treat the server as public (setup page first) even without a public address |
| `OPENSKETCH_ACCESS_CODE` | Optional early access code (secret) |
| `GOOGLE_CLIENT_ID`, `GOOGLE_CLIENT_SECRET` | Optional Google sign-in (secret; callback `https://bizomat.ai/cad/auth/google/callback`) |
| `BIZOMAT_ID_CLIENT_SECRET` | Optional Sign in with BIZOMAT and the status report to BIZOMAT ERP (secret, at least 32 characters; its SHA-256 is in the BIZOMAT side's `BIZOMAT_ID_CLIENTS`; callback `https://bizomat.ai/cad/auth/bizomat/callback`; the owner's steps: [docs/SITE-CAD-INTEGRATION.md](docs/SITE-CAD-INTEGRATION.md), section 8). `BIZOMAT_ID_CLIENT_ID` (default `cad`) and `BIZOMAT_ID_URL` (default `https://bizomat.ai/company`) are for a test server |
| `OPENSKETCH_KEY_SECRET` | Optional key for the secrets the server stores (secret; else a random key in the data folder) |
| `OPENSKETCH_MCP_TOKEN`, `OPENSKETCH_PASSWORD` | Legacy: the seed of an old owner's private address. No server password is used |
| `OPENSKETCH_INSTALLER_URL`, `OPENSKETCH_ADDIN_URL`, `OPENSKETCH_SW_ZIP` | Where the installer, the add-in update and the manual package come from |
| `OPENSKETCH_CAD_WORKERS`, `OPENSKETCH_CAD_LANES`, `OPENSKETCH_CAD_LIMIT`, `OPENSKETCH_WORKER_MAX_MB`, `OPENSKETCH_JOB_ROOM_MB`, `OPENSKETCH_BUILT_CACHE_MB` | CAD worker processes and memory limits |
| `OPENSKETCH_MIN_FREE_MB`, `OPENSKETCH_DISK_RESERVE_MB` | Disk space guards |
| `OPENSKETCH_BOOT_SECONDS`, `OPENSKETCH_HANG_SECONDS` | The supervisor's start and hang limits |
| `OPENSKETCH_CLIENT_IP_HEADER` | The header that carries the visitor's address behind a trusted proxy |
| `OPENSKETCH_MAX_TESTERS` | Limit on early access accounts |
| `OPENSKETCH_PERSIST_URL`, `OPENSKETCH_PERSIST_SECONDS`, `OPENSKETCH_PERSIST_EMPTY_OK` | Copying the data folder to an object store (set by the Cloudflare Worker) |
| `OPENSKETCH_VERSION` | Set at build time (`--build-arg`); reported by `/healthz` |

**GitHub Actions (Settings > Secrets and variables > Actions)**

| Name | Used by |
| --- | --- |
| `KEVOS_SIGN_PFX_BASE64`, `KEVOS_SIGN_PASSWORD` | `solidworks.yml`, optional: a code-signing certificate (.pfx, base64) and its password. Without them the MSI is built unsigned |

**On the Windows development computer**: `KEVOS_SIGN_THUMBPRINT` (the certificate in the Windows certificate store
that `installer/build.ps1` signs with). The private key never leaves that store.

## 8. Testing

```bash
pytest -q                          # Python tests (needs node for the sketch solver)
pytest -q -m slow                  # the slow end-to-end tests (the C# Companion and add-in link need the .NET 8 SDK)
npm test                           # the sketch solver
bash solidworks/build.sh test      # the add-in and Companion (.NET 8 SDK)
cd cloudflare/mcp && npm ci && npm run check   # the Cloudflare Worker
```

On Windows: `installer-test.yml` builds the MSI, signs it with a throwaway certificate and installs and removes it
(`.github/scripts/test-install.ps1`). The checklist for a real SOLIDWORKS computer is in
[docs/KEVOS-TEST-REPORT.md](docs/KEVOS-TEST-REPORT.md), section 4.

## 9. Deployment

**Production runs on Cloudflare.** The Worker `kevos-solidworks-mcp` stands in front of one Cloudflare Container built
from this repository's `Dockerfile`; the container's data folder is kept in the R2 bucket `kevos-solidworks-data`
(`cloudflare/mcp`, [its README](cloudflare/mcp/README.md)). It is deployed with wrangler. **No workflow here deploys:** a
merge to `main` does not reach production by itself.

The earlier Fly.io app `cados` was deleted (owner, 22 Dec 2026), and its configuration, deploy workflows, scripts and
data-move tools were removed from this repository. They are in the git history before that date.

**Before the next deploy from this folder:** `cloudflare/mcp/wrangler.jsonc` still has the planned names (`bizomat-mcp`,
`bizomat-mcp-data`), not the live ones. Deploying it as it is makes a second, empty server and leaves production as it
was. Bring its names, routes and addresses in step with the live Worker first.

A built image can be checked before a deploy with `bash .github/scripts/image-smoke.sh <image> <version>` (Docker): the
version, MCP refusing a request without a token, the OAuth metadata, the product page, the installer download behind
sign-in, an old host's redirect and the add-in package.

## 10. The add-in, the installer and releases

- **Version:** `solidworks/Directory.Build.props` (0.13.0 on `main`). Bump it whenever the add-in learns a command;
  the server tells people when their add-in is too old (`swbridge.addin_too_old`).
- **Build:** `solidworks.yml` builds and tests the add-in on Linux and keeps the package as an artifact; its
  `installer` job builds the MSI on Windows (`installer/build.ps1`) as `BIZOMAT-CAD-Automation-<version>-x64.msi`,
  the stable `BIZOMAT-CAD-Automation-x64.msi` and the 0.12 name `CADOS-for-SOLIDWORKS-x64.msi`, each with a
  `.sha256` file and `release.json`. The UpgradeCode never changes, so a new MSI upgrades CADOS for SOLIDWORKS and
  KEVOS Bridge installs.
- **Signing:** with the repository secrets `KEVOS_SIGN_PFX_BASE64` and `KEVOS_SIGN_PASSWORD` the MSI and the three
  own binaries are signed in CI; without them it is unsigned. Development signing runs on the Windows development
  computer with a self-signed `CN=BIZOMAT Development` certificate from its certificate store
  (`installer/sign-development.ps1`, [docs/BIZOMAT-DEV-SIGNING.md](docs/BIZOMAT-DEV-SIGNING.md)). Only the public
  certificate (`installer/signing/BIZOMAT-Development.cer`) is in the repository.
- **Releases:** a push to `main` that changes `solidworks/`, `installer/` or the workflow publishes a new version once,
  as the releases `addin-v<version>` (the add-in package) and `bridge-v<version>` (the installer; a pre-release while it
  is unsigned); a build of a version already published publishes nothing, so bump `<Version>` for a new release. Since
  4 Dec 2026 (releases here are immutable, so each version is published once under its own tag and never replaced: deleting and recreating the floating `addin-latest` and `bridge-latest` failed on
  26 Nov 2026). `bridge-latest` stays at 0.13.1; `addin-latest` is gone. Both were copied from CADOS. The release files of `jogkev-creator/CADOS` stay there;
  the 0.13.0 MSI it released is also in `backups/installer/original/2026-11-07` (same SHA-256).
- **Public downloads:** `tools/laptop/cloudflare.ps1 publish installer -File <msi>` copies the MSI, its checksum and
  the release record to bizomat.ai downloads (R2 bucket `bizomat-downloads`). Signed-in people download through
  `/cad/download/solidworks`.
- **Backups:** `backups/installer/` keeps every released and development-signed MSI as it was. Never overwrite or
  delete them.

## 11. GitHub Actions

| Workflow | Starts on | Does |
| --- | --- | --- |
| `tests.yml` Tests | pull request, push (not docs only), by hand | `pytest` (main and slow), `npm test`, the Cloudflare Worker's check |
| `solidworks.yml` SOLIDWORKS add-in | push of `solidworks/`, `installer/` or itself (any branch), tags, pull request, by hand | Add-in build and tests; the MSI on Windows; releases on `main` and on tags |
| `installer-test.yml` Installer test | pull request and push (not `main`) touching the installer, by hand | Builds, test-signs, installs and removes the MSI on Windows |
| `live-tls.yml` Live TLS | daily 07:41 Sydney (its schedule was switched off in GitHub when checked on 22 Dec 2026), by hand | Checks the certificates of the public addresses (read-only) |

**Ruleset for main** (`.github/rulesets/main.json`, kept in step with `tests.yml` by `tests/test_ruleset.py`): a
pull request is required, with the four `tests.yml` checks passing (pytest main and worker processes, npm test, the
Cloudflare Worker; reported by GitHub Actions only); force pushes and deleting `main` are blocked; nobody bypasses it.
No approval is required, because GitHub does not let an account approve its own pull request. `tests.yml` runs on every
pull request, docs-only ones included, so the required checks always report. The owner applies it (it needs admin
access) from a checkout of `main`:
`gh api -X POST repos/kevinjogin/bizomat-cad/rulesets --input .github/rulesets/main.json` (or Settings > Rules >
Rulesets > New ruleset > Import a ruleset, with the same file). To change it later: `gh api -X PUT
repos/kevinjogin/bizomat-cad/rulesets/<id> --input .github/rulesets/main.json` (`gh api
repos/kevinjogin/bizomat-cad/rulesets` lists the id). To check it: `gh api repos/kevinjogin/bizomat-cad/rules/branches/main
--jq '.[].type'` lists `deletion`, `non_fast_forward`, `pull_request` and `required_status_checks`.

Windows jobs count double against GitHub Free's monthly minutes for private repositories. When the minutes run out
every job fails at once with a billing message (seen on 7-8 Nov 2026).

## 12. Recovery and maintenance

- **A bad release:** `npx wrangler rollback --name kevos-solidworks-mcp` (in `cloudflare/mcp`) returns the Worker to its
  earlier version; the container's image is part of a deploy, so deploy the earlier commit to return the server too.
- **Data:** the R2 bucket `kevos-solidworks-data` holds accounts, OAuth grants, the bridge signing key and
  `bridge.sqlite`. Copy it before risky work. Losing the bridge signing key means every computer must pair again.
- **Logs and state:** `npx wrangler tail kevos-solidworks-mcp`, or the Worker's page in the Cloudflare dashboard.
- **Owner password:** there is no reset page. The owner resets other people on Admin, and their own password with
  `python -m opensketch --reset-password EMAIL` in the server's data folder.
- **A stuck server:** the supervisor restarts it after 120 s without a health answer.
- **Troubleshooting:** [docs/KEVOS-TROUBLESHOOTING.md](docs/KEVOS-TROUBLESHOOTING.md); security notes:
  [docs/KEVOS-SECURITY.md](docs/KEVOS-SECURITY.md), [SECURITY.md](SECURITY.md).
- **Dependencies:** Python pins with hashes in `requirements*.txt`; review Dependabot pull requests with the tests.

## 13. Repository history

This repository was created on 9 Nov 2026 from the source of the then live CAD server:

- **`main` and every other branch and tag** are `jogkev-creator/CADOS` exactly as it was on 9 Nov 2026 (formerly
  `jogkev-creator/opensketchyz`): 9 branches, the tags `addin-latest` and `bridge-latest`, the full history with the
  same commit ids. `main` continues it with the move's own commits. The site's pin (`e669cc6`) is a commit here.
- **`archive/bizomat-repo/*`**: the CAD part of `jogkev-creator/bizomat` (8-9 Nov 2026, never deployed), with
  `apps/cad` as the repository root and the installer backups kept. Each commit keeps its author, date and message,
  with an `Archived-From:` line naming the original commit. `archive/bizomat-repo/main` has the 0.14.0 rename and the
  TLS 1.2 fix; `archive/bizomat-repo/claude/vigilant-johnson-g8ecmi` (the newest, 9 Nov 2026) adds the drafting
  intelligence engine and tools, add-in 0.15, the task pane Connect fix and the Pack and Go test copies. Review and
  test before merging: it changes the add-in, the installer names and the MCP tools.
- The old repositories (`jogkev-creator/CADOS`, `jogkev-creator/bizomat`, `jogkev-creator/gocore-website`) were not
  changed or deleted.

## 14. Security rules

- Never commit `.env` files, Cloudflare tokens, signing certificates with private keys (`.pfx`, `.p12`,
  `.pvk`, private `.pem`/`.key`), passwords, the data folder, databases, uploads or personal data. `.gitignore`
  covers the usual names; check `git diff --cached --stat` before every commit.
- History was scanned with gitleaks on 9 Nov 2026: no secret. The only findings are fake keys in a test, listed with
  the reason in `.gitleaksignore`. Run `gitleaks git . --redact` before pushing anything unusual.
- The tests check that the signing scripts never export a private key and that the repository holds none.
- Report a security problem as [SECURITY.md](SECURITY.md) says; never in a public place.
- License: AGPL-3.0-only ([LICENSE](LICENSE)).
