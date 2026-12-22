# BIZOMAT on your laptop

`cloudflare.ps1` works on Cloudflare from your own computer: it publishes the SOLIDWORKS installer on bizomat.ai, shows
what exists and who answers, and deploys the Workers named in the repositories' wrangler files. GitHub stays the home of
the code. Fly.io is no longer used (22 Dec 2026), so `bizomat.ps1` and the moves from Fly are gone.

## Once

1. Install Git for Windows (https://git-scm.com/download/win) and Node.js 22 LTS, 22.19 or newer (https://nodejs.org),
   then open a new, normal PowerShell window (not "Run as administrator").
2. Make the folder. The script looks for the two repositories under these names, next to itself:
   ```powershell
   mkdir C:\BIZOMAT
   cd C:\BIZOMAT
   git clone --config core.autocrlf=false https://github.com/kevinjogin/bizomat-cad.git CADOS
   git clone --config core.autocrlf=false https://github.com/kevinjogin/bizomat-site.git gocore-website
   Copy-Item CADOS\tools\laptop\cloudflare.ps1 .
   ```
   If the folder already holds clones of the archived `jogkev-creator` repositories, move those aside first.
3. Sign in to Cloudflare (opens a browser once): `cd gocore-website; npm ci; npx wrangler login; cd ..`
4. Check: `powershell -ExecutionPolicy Bypass -File .\cloudflare.ps1 check`

If your sign-in can see more than one Cloudflare account, set `$env:CLOUDFLARE_ACCOUNT_ID = '<the account ID>'` in that
window first. To type `.\cloudflare.ps1 ...` directly, allow your own scripts once:
`Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`.

## Commands

| Command | Does |
| --- | --- |
| `publish installer -File <msi>` | The installer, its checksum and the release record on bizomat.ai/downloads/cad/ (R2) |
| `check`, `status` | What is ready and who answers now (read only) |
| `deploy mcp`, `deploy tasks`, `deploy website` | A Worker from GitHub's `main`, after the repository's own checks |
| `secrets website` | The website Worker's secrets, typed at hidden prompts |

**Before using a deploy command:** they use the Worker names `bizomat-mcp`, `bizomat-tasks` and `bizomat`. Production runs
in `kevos-solidworks-mcp`, `kevos-systems` and `kevos-resources`, which they do not touch. `publish installer` writes the
release record to the bucket `bizomat-mcp-data` when it exists; the live server reads `kevos-solidworks-data`. Bring the
names in step first.

A deploy refuses anything that is not exactly GitHub's `main`, shows the commit, asks you to type `yes`, checks the result
and records it in `deploy-log.csv`. `-DryRun` stops before the change. To go back: `npx wrangler rollback` in the folder of
that Worker.

## Keep in mind

- The laptop holds the Cloudflare sign-in. Keep it encrypted (BitLocker) and locked when you step away. For a lost laptop,
  remove its session in the Cloudflare dashboard.
- Never keep code only on the laptop: everything goes through GitHub first.
