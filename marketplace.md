# MoBro Actions

Transform your dashboard into a powerful macro pad.  
This plugin provides essential interactive actions, allowing you to launch apps, run scripts, and control your PC
directly from your MoBro device.

---

## Available Actions

- **Launch Application**: Open any tool, game, or utility (`.exe` on Windows; program name, path, AppImage or `.desktop` file
  on Linux).
- **Invoke Script**: Run automation scripts with ease (`.bat`, `.cmd`, `.ps1` on Windows; `.sh`, `.py`, `.ps1` or any
  executable file on Linux).
- **Open URL**: Launch your favorite websites in your default browser.
- **Lock Workstation**: Instantly secure your PC with a single tap.
- **Invoke Webhook**: Send a configurable HTTP request (GET, POST, PUT, PATCH, DELETE) to any webhook URL, with optional body and headers.

---

## Linux

- Programs can be entered by name (e.g. `firefox`) or by path (e.g. `~/Apps/Tool.AppImage`), without arguments. A file has
  to be marked as executable.
- `.desktop` files are started using `gio` (part of GLib) and can be entered by path or by name (e.g.
  `org.gnome.Calculator.desktop`).
- `.py` scripts require Python 3 and `.ps1` scripts require PowerShell (`pwsh`).
- Showing the shell window requires a terminal application. It closes once the script has finished.
- Windows programs and scripts (`.exe`, `.bat`, `.cmd`) cannot be started.

---

## Setup & Usage

1. **Install**: From the MoBro Marketplace.
2. **Configure**: Open the MoBro Dashboard Builder.
3. **Assign**: Add an action to a button or any other widget and provide the required configuration.
4. **Deploy**: Your custom control is ready to use!
