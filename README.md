# Forever Buster Updater

Desktop updater and installer for the **Forever Buster** World of Warcraft addon (`Interface\AddOns\Forever_Buster`).

## What It Does
- **Auto-detects your WoW AddOns folder** from Windows Registry and common installation paths, or lets you browse and save a custom folder.
- **Checks installed vs. latest release** (`Version` and `X-Build` from `Forever_Buster.toc`) and displays current flagged entry counts.
- **Installs and updates safely**: downloads the release archive, verifies its SHA-256 checksum, backs up the existing addon folder before replacing it, and restores the backup if anything fails.
- **Clean uninstall**: removes `Forever_Buster` from `Interface\AddOns` without deleting your `SavedVariables`.

## How It Is Built
- Written in **Python** using the built-in **Tkinter** GUI framework and **certifi** for HTTPS verification.
- Packaged into a Windows executable with **PyInstaller** (`Forever_Buster_Updater.spec`).
- Bundled into `Forever_Buster_Updater_Setup.exe` using **Inno Setup** (`Forever_Buster_Updater.iss`).
