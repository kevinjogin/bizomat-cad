# Original installer backup, 6 Dec 2026

The 0.14.0 installer as CI built and released it. Kept unchanged. Never replace or delete these files; a later backup
goes in a new dated folder. It is the installer that Download for SOLIDWORKS on bizomat.ai/cad gives, once placed on
the work Machine of the Fly app bizomat (bizomat-site, `.github/workflows/cad-installer.yml`).

| Item | Value |
|---|---|
| File | `BIZOMAT-CAD-Automation-0.14.0-x64-UNSIGNED.msi` |
| Size | 1310720 bytes |
| SHA-256 | `21d62d466c32b8be75a6b9aaae77f89f1027ee5040a58d878ea8889c7ba13cdd` |
| Version | 0.14.0 (`solidworks/Directory.Build.props`) |
| Built from | merge commit `80b238c` (#28), job `installer` in `.github/workflows/solidworks.yml`, run by hand on main |
| Signed | No. CI has no signing certificate, and the name says UNSIGNED |
| Where it came from | GitHub release `bridge-v0.14.0` (pre-release, private), asset id 841203190 |
| Retrieved | 2026-12-11, through the GitHub API (`/repos/kevinjogin/bizomat-cad/releases/assets/841203190`) |

Checks made when it was retrieved:

- SHA-256 equals the released `.sha256` file (kept here as released:
  `sha256sum -c BIZOMAT-CAD-Automation-0.14.0-x64-UNSIGNED.msi.sha256`) and GitHub's digest for the asset.
- `release.json` is the release record from the same release, kept as released.
