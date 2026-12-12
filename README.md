# Forever Buster Updater

Desktop updater and installer for the **Forever Buster** World of Warcraft addon (`Interface\AddOns\Forever_Buster`).

## What It Does
- **Auto-detects your WoW AddOns folder** from Windows Registry and common installation paths, or lets you browse and save a custom folder.
- **Checks installed vs. latest release** (`Version` and `X-Build` from `Forever_Buster.toc`) and displays current flagged entry counts.
- **Installs and updates safely**: downloads the release archive, verifies its SHA-256 checksum, backs up the existing addon folder before replacing it, and restores the backup if anything fails.
- **Clean uninstall**: removes `Forever_Buster` from `Interface\AddOns` without deleting your `SavedVariables`.

## How It Is Built
- Written in **C#** ([ForeverBusterUpdater.cs](ForeverBusterUpdater.cs)) targeting **.NET Framework 4.x** (compiled with `csc.exe` via [build.bat](build.bat)).
- Legacy Python implementation is kept in [updater.py](updater.py) / [Forever_Buster_Updater.spec](Forever_Buster_Updater.spec).
- Packaged into `Forever_Buster_Updater_Setup.exe` using **Inno Setup** ([Forever_Buster_Updater.iss](Forever_Buster_Updater.iss)).
- Built and released automatically via **GitHub Actions** ([.github/workflows/release.yml](.github/workflows/release.yml)).

## Code Signing Policy

Free code signing provided by [SignPath.io](https://signpath.io/), certificate by [SignPath Foundation](https://signpath.org/).

> **Status:** Code signing application with SignPath Foundation is currently pending review. Current `v1.0.0` binaries are unsigned until approval is completed.

### What Is Signed
- Official release binaries built by GitHub Actions:
  - `Forever_Buster_Updater.exe`
  - `Forever_Buster_Updater_Setup.exe`
- Unsigned artifacts include local development builds and pull request builds.

### Build & Release Process
1. Official releases are built exclusively via **GitHub Actions** using [.github/workflows/release.yml](.github/workflows/release.yml) from this public repository (`CeiCode/Forever_Updater_PvP_EU`).
2. SignPath verifies build provenance against the public repository before signing inside its Hardware Security Module (HSM).
3. Signing requests are reviewed and approved by the project maintainer.

### Maintainer Roles
- **Author, Reviewer & Approver:** [CeiCode](https://github.com/CeiCode)
- Multi-Factor Authentication (MFA) is enforced on the maintainer's GitHub and SignPath accounts.
