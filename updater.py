import ctypes
import hashlib
import json
import os
import re
import shutil
import ssl
import tempfile
import threading
import tkinter as tk
from tkinter import filedialog, messagebox
import urllib.error
import urllib.request
import zipfile

try:
    import certifi
except ImportError:
    certifi = None

try:
    import winreg
except ImportError:
    winreg = None

MANIFEST_URL = "https://forever-buster.pages.dev/manifest.json"
APP_NAME = "Forever Buster"
CONFIG_DIR = os.path.join(os.environ.get("APPDATA") or os.path.expanduser("~"), "ForeverBusterUpdater")
CONFIG_PATH = os.path.join(CONFIG_DIR, "config.json")

# Battle.net-inspired dark palette
BG_DARK = "#12151c"
BG_CARD = "#1a1f2b"
BG_INPUT = "#0f1218"
BORDER = "#2a3245"
BNET_BLUE = "#0074e0"
BNET_BLUE_HOVER = "#148eff"
BNET_BLUE_DISABLED = "#1f354d"
BTN_SEC = "#252c3d"
BTN_SEC_HOVER = "#313a50"
TEXT_MAIN = "#f1f5f9"
TEXT_MUTED = "#8b97ad"
GREEN_OK = "#22c55e"
AMBER_WARN = "#f59e0b"
ALLIANCE_BLUE = "#60a5fa"
HORDE_RED = "#f87171"


def load_config() -> dict:
    try:
        with open(CONFIG_PATH, "r", encoding="utf-8") as f:
            return json.load(f)
    except Exception:
        return {}


def save_config(cfg: dict):
    os.makedirs(CONFIG_DIR, exist_ok=True)
    with open(CONFIG_PATH, "w", encoding="utf-8") as f:
        json.dump(cfg, f, indent=2)


def detect_wow_addons_dir() -> str:
    """Try common WoW Forever / Classic / Registry paths for Interface\\AddOns."""
    candidates = []
    if winreg is not None:
        for reg_path in (
            r"SOFTWARE\WOW6432Node\Blizzard Entertainment\World of Warcraft",
            r"SOFTWARE\Blizzard Entertainment\World of Warcraft",
        ):
            try:
                with winreg.OpenKey(winreg.HKEY_LOCAL_MACHINE, reg_path) as key:
                    val, _ = winreg.QueryValueEx(key, "InstallPath")
                    if val:
                        candidates.append(val)
            except OSError:
                pass

    for drive in ("C:", "D:", "E:"):
        candidates.extend([
            os.path.join(drive, os.sep, "Program Files (x86)", "World of Warcraft"),
            os.path.join(drive, os.sep, "Program Files", "World of Warcraft"),
            os.path.join(drive, os.sep, "Games", "World of Warcraft"),
            os.path.join(drive, os.sep, "World of Warcraft"),
        ])

    flavors = ("_forever_", "_classic_era_", "_classic_", "_anniversary_", "_retail_", "")
    for base in candidates:
        if not base or not os.path.isdir(base):
            continue
        for fl in flavors:
            addons = os.path.join(base, fl, "Interface", "AddOns") if fl else os.path.join(base, "Interface", "AddOns")
            if os.path.isdir(addons):
                return addons
    return ""


def read_local_addon_info(addons_dir: str) -> dict:
    """Read Version and X-Build from Interface\\AddOns\\Forever_Buster\\Forever_Buster.toc."""
    if not addons_dir:
        return {"installed": False, "version": None, "build": None}
    toc_path = os.path.join(addons_dir, "Forever_Buster", "Forever_Buster.toc")
    if not os.path.isfile(toc_path):
        return {"installed": False, "version": None, "build": None}
    version = None
    build = None
    with open(toc_path, "r", encoding="utf-8", errors="replace") as f:
        for line in f:
            m_ver = re.match(r"^\s*##\s*Version:\s*(.+?)\s*$", line)
            if m_ver:
                version = m_ver.group(1)
            m_bld = re.match(r"^\s*##\s*X-Build:\s*(.+?)\s*$", line)
            if m_bld:
                build = m_bld.group(1)
    return {"installed": True, "version": version or "1.0.0", "build": build or "0"}


def _urlopen(req, timeout=20):
    """Open an HTTPS request using certifi's CA bundle, falling back to the OS trust store."""
    if certifi is not None:
        ctx = ssl.create_default_context(cafile=certifi.where())
        try:
            return urllib.request.urlopen(req, timeout=timeout, context=ctx)
        except urllib.error.URLError as exc:
            if not isinstance(exc.reason, ssl.SSLError):
                raise
    return urllib.request.urlopen(req, timeout=timeout)


def fetch_manifest(url: str = MANIFEST_URL) -> dict:
    req = urllib.request.Request(url, headers={"User-Agent": "ForeverBusterUpdater/1.0"})
    with _urlopen(req, timeout=20) as resp:
        raw = resp.read().decode("utf-8", errors="replace").strip()
        if not raw:
            return {}
        return json.loads(raw)


def format_changelog(manifest: dict) -> str:
    ch = manifest.get("changelog") or {}
    lines = []
    for key, label in (("alliance", "Alliance"), ("horde", "Horde"), ("other", "Other")):
        sec = ch.get(key) or {}
        added = sec.get("added") or []
        removed = sec.get("removed") or []
        renamed = sec.get("renamed") or []
        if not (added or removed or renamed):
            continue
        lines.append(f"[{label}]")
        if added:
            lines.append("  + Added: " + ", ".join(e.get("name", "?") for e in added))
        if removed:
            lines.append("  - Removed: " + ", ".join(e.get("name", "?") for e in removed))
        if renamed:
            lines.append("  ~ Renamed: " + ", ".join(f"{e.get('old_name', '?')} -> {e.get('new_name', '?')}" for e in renamed))
        lines.append("")
    if not lines:
        return "No list changes recorded in this release."
    return "\n".join(lines).strip()


def install_update(addons_dir: str, manifest: dict, progress_cb=None):
    """Download zip, verify SHA-256, and replace Forever_Buster folder safely."""
    dl_url = manifest.get("download_url")
    expected_sha = (manifest.get("sha256") or "").strip().lower()
    if not dl_url:
        raise ValueError("Manifest is missing download_url.")

    tmp_dir = tempfile.mkdtemp(prefix="fb_updater_")
    try:
        zip_path = os.path.join(tmp_dir, "release.zip")
        req = urllib.request.Request(dl_url, headers={"User-Agent": "ForeverBusterUpdater/1.0"})
        with _urlopen(req, timeout=60) as resp, open(zip_path, "wb") as out:
            total = int(resp.headers.get("Content-Length") or 0)
            downloaded = 0
            while True:
                chunk = resp.read(65536)
                if not chunk:
                    break
                out.write(chunk)
                downloaded += len(chunk)
                if progress_cb and total > 0:
                    progress_cb(min(0.85, (downloaded / total) * 0.85))

        if progress_cb:
            progress_cb(0.90)

        if expected_sha:
            h = hashlib.sha256()
            with open(zip_path, "rb") as f:
                for chunk in iter(lambda: f.read(65536), b""):
                    h.update(chunk)
            actual_sha = h.hexdigest().lower()
            if actual_sha != expected_sha:
                raise ValueError(f"SHA-256 mismatch (expected {expected_sha[:12]}..., got {actual_sha[:12]}...).")

        extract_dir = os.path.join(tmp_dir, "extracted")
        with zipfile.ZipFile(zip_path, "r") as zf:
            zf.extractall(extract_dir)

        src_addon = os.path.join(extract_dir, "Forever_Buster")
        if not os.path.isdir(src_addon):
            if os.path.isfile(os.path.join(extract_dir, "Forever_Buster.toc")):
                src_addon = extract_dir
            else:
                raise ValueError("Zip does not contain a Forever_Buster folder.")

        dest_addon = os.path.join(addons_dir, "Forever_Buster")
        backup_addon = os.path.join(tmp_dir, "backup_Forever_Buster")
        if os.path.exists(dest_addon):
            shutil.move(dest_addon, backup_addon)
        try:
            shutil.copytree(src_addon, dest_addon)
        except Exception:
            if os.path.exists(backup_addon) and not os.path.exists(dest_addon):
                shutil.move(backup_addon, dest_addon)
            raise
        if progress_cb:
            progress_cb(1.0)
    finally:
        shutil.rmtree(tmp_dir, ignore_errors=True)


class FlatButton(tk.Label):
    """Battle.net-style flat button with hover and disabled states."""

    def __init__(self, parent, text, command, primary=False, width=None, font_size=10, bold=True):
        self.primary = primary
        self.command = command
        self._enabled = True
        self.bg_normal = BNET_BLUE if primary else BTN_SEC
        self.bg_hover = BNET_BLUE_HOVER if primary else BTN_SEC_HOVER
        self.bg_disabled = BNET_BLUE_DISABLED if primary else "#1b202d"
        self.fg_normal = "#ffffff" if primary else TEXT_MAIN
        self.fg_disabled = "#64748b"

        super().__init__(
            parent,
            text=text,
            bg=self.bg_normal,
            fg=self.fg_normal,
            font=("Segoe UI", font_size, "bold" if bold else "normal"),
            padx=18,
            pady=9,
            cursor="hand2",
            width=width,
        )
        self.bind("<Enter>", self._on_enter)
        self.bind("<Leave>", self._on_leave)
        self.bind("<Button-1>", self._on_click)

    def _on_enter(self, _):
        if self._enabled:
            self.config(bg=self.bg_hover)

    def _on_leave(self, _):
        self.config(bg=self.bg_normal if self._enabled else self.bg_disabled)

    def _on_click(self, _):
        if self._enabled and self.command:
            self.command()

    def set_enabled(self, enabled: bool):
        self._enabled = enabled
        self.config(
            bg=self.bg_normal if enabled else self.bg_disabled,
            fg=self.fg_normal if enabled else self.fg_disabled,
            cursor="hand2" if enabled else "arrow",
        )


class UpdaterApp:
    def __init__(self, root: tk.Tk):
        self.root = root
        self.root.title("Forever Buster Updater")
        self.root.geometry("720x368")
        self.root.configure(bg=BG_DARK)
        self.root.resizable(False, False)
        self._apply_windows_dark_titlebar()
        self._set_app_icon()

        self.manifest = None
        cfg = load_config()
        initial_dir = cfg.get("addons_dir") or detect_wow_addons_dir()

        self.addons_var = tk.StringVar(value=initial_dir)
        self.local_var = tk.StringVar(value="Checking...")
        self.remote_var = tk.StringVar(value="Checking...")
        self.status_var = tk.StringVar(value="Initializing...")
        self.badge_var = tk.StringVar(value="CHECKING")

        self._build_ui()
        self.check_updates()

    def _apply_windows_dark_titlebar(self):
        try:
            self.root.update_idletasks()
            hwnd = ctypes.windll.user32.GetParent(self.root.winfo_id())
            val = ctypes.c_int(1)
            ctypes.windll.dwmapi.DwmSetWindowAttribute(hwnd, 20, ctypes.byref(val), ctypes.sizeof(val))
        except Exception:
            pass

    def _set_app_icon(self):
        try:
            img = tk.PhotoImage(width=32, height=32)
            img.put(BG_DARK, to=(0, 0, 32, 32))
            img.put(BNET_BLUE, to=(4, 4, 28, 28))
            img.put("#0d1016", to=(8, 8, 24, 24))
            img.put(BNET_BLUE_HOVER, to=(11, 10, 21, 13))
            img.put(BNET_BLUE_HOVER, to=(11, 10, 14, 22))
            img.put(BNET_BLUE_HOVER, to=(11, 15, 19, 18))
            self._icon_img = img
            self.root.iconphoto(True, self._icon_img)
        except Exception:
            pass

    def _build_ui(self):
        # Top Hero Header
        header = tk.Frame(self.root, bg="#0d1016", height=84)
        header.pack(fill=tk.X)
        header.pack_propagate(False)

        accent_bar = tk.Frame(header, bg=BNET_BLUE, width=4)
        accent_bar.pack(side=tk.LEFT, fill=tk.Y)

        title_wrap = tk.Frame(header, bg="#0d1016")
        title_wrap.pack(side=tk.LEFT, padx=20, pady=14)
        tk.Label(
            title_wrap,
            text="FOREVER BUSTER",
            bg="#0d1016",
            fg=TEXT_MAIN,
            font=("Segoe UI", 16, "bold"),
        ).pack(anchor="w")
        tk.Label(
            title_wrap,
            text="WoW Forever EU PvP - Community Blacklist & Scam Protection",
            bg="#0d1016",
            fg=TEXT_MUTED,
            font=("Segoe UI", 9),
        ).pack(anchor="w")

        self.badge_lbl = tk.Label(
            header,
            textvariable=self.badge_var,
            bg="#1f2937",
            fg=TEXT_MUTED,
            font=("Segoe UI", 8, "bold"),
            padx=12,
            pady=5,
        )
        self.badge_lbl.pack(side=tk.RIGHT, padx=22)

        tk.Frame(self.root, bg=BORDER, height=1).pack(fill=tk.X)

        # Main Body
        body = tk.Frame(self.root, bg=BG_DARK)
        body.pack(fill=tk.BOTH, expand=True, padx=22, pady=16)

        # AddOns Path Card
        path_card = tk.Frame(body, bg=BG_CARD, highlightbackground=BORDER, highlightthickness=1)
        path_card.pack(fill=tk.X, pady=(0, 12))
        path_inner = tk.Frame(path_card, bg=BG_CARD)
        path_inner.pack(fill=tk.X, padx=14, pady=10)

        tk.Label(
            path_inner,
            text="WOW ADDONS DIRECTORY",
            bg=BG_CARD,
            fg=TEXT_MUTED,
            font=("Segoe UI", 8, "bold"),
        ).pack(anchor="w", pady=(0, 4))

        path_row = tk.Frame(path_inner, bg=BG_CARD)
        path_row.pack(fill=tk.X)
        entry = tk.Entry(
            path_row,
            textvariable=self.addons_var,
            bg=BG_INPUT,
            fg=TEXT_MAIN,
            insertbackground=TEXT_MAIN,
            relief=tk.FLAT,
            font=("Segoe UI", 9),
            highlightbackground=BORDER,
            highlightthickness=1,
        )
        entry.pack(side=tk.LEFT, fill=tk.X, expand=True, ipady=6, padx=(0, 10))
        FlatButton(path_row, "Browse", self.browse_folder, primary=False, font_size=9).pack(side=tk.RIGHT)

        # Version & Counts Strip
        ver_card = tk.Frame(body, bg=BG_CARD, highlightbackground=BORDER, highlightthickness=1)
        ver_card.pack(fill=tk.X, pady=(0, 12))
        ver_inner = tk.Frame(ver_card, bg=BG_CARD)
        ver_inner.pack(fill=tk.X, padx=14, pady=10)

        tk.Label(ver_inner, textvariable=self.local_var, bg=BG_CARD, fg=TEXT_MAIN, font=("Segoe UI", 9, "bold")).pack(
            side=tk.LEFT
        )
        tk.Label(ver_inner, textvariable=self.remote_var, bg=BG_CARD, fg=TEXT_MUTED, font=("Segoe UI", 9)).pack(
            side=tk.RIGHT
        )

        # Progress Bar
        self.progress_canvas = tk.Canvas(body, height=6, bg=BG_INPUT, highlightthickness=0)
        self.progress_canvas.pack(fill=tk.X, pady=(0, 10))
        self.progress_rect = self.progress_canvas.create_rectangle(0, 0, 0, 6, fill=BNET_BLUE, width=0)

        # Bottom Action Bar (Battle.net style)
        footer = tk.Frame(body, bg=BG_DARK)
        footer.pack(fill=tk.X)

        self.update_btn = FlatButton(footer, "INSTALL", self.run_update, primary=True, width=15, font_size=10)
        self.update_btn.pack(side=tk.LEFT, fill=tk.Y)
        self.update_btn.set_enabled(False)

        self.check_btn = FlatButton(footer, "Check Updates", self.check_updates, primary=False, width=15, font_size=10)
        self.check_btn.pack(side=tk.LEFT, fill=tk.Y, padx=(10, 0))

        self.uninstall_btn = FlatButton(footer, "Uninstall", self.run_uninstall, primary=False, width=15, font_size=10)
        self.uninstall_btn.pack(side=tk.LEFT, fill=tk.Y, padx=(10, 0))
        self.uninstall_btn.set_enabled(False)

        tk.Label(body, textvariable=self.status_var, bg=BG_DARK, fg=TEXT_MUTED, font=("Segoe UI", 9)).pack(
            anchor="w", pady=(10, 0)
        )

    def _set_progress(self, fraction: float):
        w = self.progress_canvas.winfo_width() or 676
        self.progress_canvas.coords(self.progress_rect, 0, 0, int(w * max(0.0, min(1.0, fraction))), 6)

    def browse_folder(self):
        chosen = filedialog.askdirectory(title="Select WoW Interface\\AddOns Folder")
        if chosen:
            self.addons_var.set(chosen)
            save_config({"addons_dir": chosen})
            self.refresh_local()

    def refresh_local(self):
        addons_dir = self.addons_var.get().strip()
        info = read_local_addon_info(addons_dir)
        if info["installed"]:
            self.local_var.set(f"Installed: v{info['version']} (build {info['build']})")
        else:
            self.local_var.set("Installed: Not installed")
        if hasattr(self, "uninstall_btn"):
            self.uninstall_btn.set_enabled(bool(info["installed"]))
        return info

    def check_updates(self):
        local = self.refresh_local()
        self._set_progress(0.0)
        self.remote_var.set("Latest: Checking...")
        self.status_var.set("Checking for updates...")
        self.badge_var.set("CHECKING")
        self.badge_lbl.config(bg="#1f2937", fg=TEXT_MUTED)
        self.update_btn.set_enabled(False)
        self.check_btn.set_enabled(False)

        def _worker():
            try:
                m = fetch_manifest(MANIFEST_URL)
                self.root.after(0, lambda: self._on_manifest(m, local))
            except Exception as e:
                self.root.after(0, lambda err=e: self._on_error(f"Offline / Error: {err}"))

        threading.Thread(target=_worker, daemon=True).start()

    def _on_manifest(self, manifest: dict, local: dict):
        self.check_btn.set_enabled(True)
        self.manifest = manifest
        r_ver = manifest.get("version")
        r_bld = manifest.get("build")
        if not r_ver or not r_bld:
            self.remote_var.set("Latest: No release published yet")
            self.badge_var.set("NO RELEASE")
            self.badge_lbl.config(bg="#1f2937", fg=AMBER_WARN)
            self.status_var.set("Waiting for first release.")
            return

        counts = manifest.get("counts") or {}
        self.remote_var.set(
            f"Latest: v{r_ver} (build {r_bld})  |  {counts.get('total', 0)} flagged"
        )

        if not local["installed"]:
            self.badge_var.set("NOT INSTALLED")
            self.badge_lbl.config(bg="#1e3a8a", fg="#93c5fd")
            self.status_var.set("Ready to install")
            self.update_btn.config(text="INSTALL")
            self.update_btn.set_enabled(True)
        elif str(local["build"]) != str(r_bld) or str(local["version"]) != str(r_ver):
            self.badge_var.set("UPDATE AVAILABLE")
            self.badge_lbl.config(bg="#78350f", fg="#fcd34d")
            self.status_var.set(f"Update v{r_ver} ready")
            self.update_btn.config(text=f"UPDATE  v{r_ver}")
            self.update_btn.set_enabled(True)
        else:
            self.badge_var.set("UP TO DATE")
            self.badge_lbl.config(bg="#14532d", fg="#86efac")
            self.status_var.set("Up to date")
            self.update_btn.config(text="REINSTALL")
            self.update_btn.set_enabled(True)

    def _on_error(self, msg: str):
        self.check_btn.set_enabled(True)
        self.remote_var.set("Latest: Unavailable")
        self.badge_var.set("OFFLINE")
        self.badge_lbl.config(bg="#450a0a", fg="#fca5a5")
        self.status_var.set(msg)

    def run_update(self):
        addons_dir = self.addons_var.get().strip()
        if not addons_dir or not os.path.isdir(addons_dir):
            messagebox.showerror(APP_NAME, "Please select a valid Interface\\AddOns folder first.")
            return
        if not self.manifest or not self.manifest.get("download_url"):
            messagebox.showerror(APP_NAME, "No valid release manifest loaded.")
            return

        save_config({"addons_dir": addons_dir})
        self.update_btn.set_enabled(False)
        self.check_btn.set_enabled(False)
        self.badge_var.set("UPDATING")
        self.badge_lbl.config(bg="#1e3a8a", fg="#93c5fd")
        self.status_var.set("Downloading & verifying...")
        self._set_progress(0.1)

        def _prog(val: float):
            self.root.after(0, lambda v=val: self._set_progress(v))

        def _worker():
            try:
                install_update(addons_dir, self.manifest, progress_cb=_prog)
                self.root.after(0, self._on_installed)
            except Exception as e:
                self.root.after(0, lambda err=e: self._on_install_error(str(err)))

        threading.Thread(target=_worker, daemon=True).start()

    def _on_installed(self):
        self.check_btn.set_enabled(True)
        self._set_progress(1.0)
        local = self.refresh_local()
        self.badge_var.set("UP TO DATE")
        self.badge_lbl.config(bg="#14532d", fg="#86efac")
        self.status_var.set(f"Installed v{local['version']} (build {local['build']})")
        self.update_btn.config(text="REINSTALL")
        self.update_btn.set_enabled(True)
        messagebox.showinfo(APP_NAME, f"Forever Buster v{local['version']} (build {local['build']}) is ready!")

    def _on_install_error(self, err: str):
        self.check_btn.set_enabled(True)
        self.update_btn.set_enabled(True)
        self._set_progress(0.0)
        self.badge_var.set("ERROR")
        self.badge_lbl.config(bg="#450a0a", fg="#fca5a5")
        self.status_var.set(f"Install failed: {err}")
        messagebox.showerror(APP_NAME, f"Install failed:\n{err}")

    def run_uninstall(self):
        addons_dir = self.addons_var.get().strip()
        target = os.path.join(addons_dir, "Forever_Buster") if addons_dir else ""
        if not target or not os.path.isdir(target):
            self.refresh_local()
            return
        if not messagebox.askyesno(
            APP_NAME,
            "Uninstall Forever Buster from your AddOns folder?\n(Your SavedVariables will not be deleted.)",
        ):
            return
        try:
            shutil.rmtree(target)
        except Exception as e:
            messagebox.showerror(APP_NAME, f"Uninstall failed:\n{e}")
            return
        self._set_progress(0.0)
        local = self.refresh_local()
        if self.manifest and self.manifest.get("version"):
            self._on_manifest(self.manifest, local)
        else:
            self.badge_var.set("NOT INSTALLED")
            self.badge_lbl.config(bg="#1e3a8a", fg="#93c5fd")
            self.status_var.set("Uninstalled")
            self.update_btn.config(text="INSTALL")
        messagebox.showinfo(APP_NAME, "Forever Buster has been uninstalled.")


if __name__ == "__main__":
    root = tk.Tk()
    UpdaterApp(root)
    root.mainloop()
