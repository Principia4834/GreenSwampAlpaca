# Green Swamp Alpaca Server

### Control your telescope mount from any computer, with the astronomy software you already use.

[![License: GPL v3](https://img.shields.io/badge/License-GPLv3-blue.svg)](https://www.gnu.org/licenses/gpl-3.0)
[![.NET 10](https://img.shields.io/badge/.NET-10-512BD4)](https://dotnet.microsoft.com/download)
[![ASCOM Alpaca](https://img.shields.io/badge/ASCOM-Alpaca-00A4EF)](https://ascom-standards.org/)
[![Windows | Linux | macOS](https://img.shields.io/badge/platform-Windows%20%7C%20Linux%20%7C%20macOS-lightgrey)](https://github.com/Principia4834/GreenSwampAlpaca/releases)

#### Prebuilt installers and distribution packages for macOS (Intel and Apple Silicon), Linux (amd64, RPi arm and arm64) and Windows (x64 and x86).
**[⬇ More information here](https://principia4834.github.io/GreenSwampAlpaca/)**

**[⬇ Download the latest release](https://github.com/Principia4834/GreenSwampAlpaca/releases/latest)** · **[🚀 Quick Start](GreenSwamp.Alpaca.Server/docs/QUICK-START.md)** · [📖 User Guide](https://github.com/Principia4834/GreenSwampAlpaca/wiki) · [🗂 All releases](https://github.com/Principia4834/GreenSwampAlpaca/releases)

![The Control page: live coordinates, GoTo and Slew, hand controller and mount information](GreenSwamp.Alpaca.Server/docs/images/user-guide/mount-control-overview.png)

---

## What it does for you

Green Swamp Alpaca Server sits between your **SkyWatcher mount** and your **astronomy software**. It talks to the mount, and your planetarium, imaging and guiding programs talk to it using [ASCOM Alpaca](https://ascom-standards.org), the open standard for astronomy equipment on a network. There is no COM-port juggling and no driver to install on the computers running your software.

- 🔭 **One mount, many programs.** Cartes du Ciel, N.I.N.A., Sequence Generator Pro, PHD2 and other Alpaca programs can find the server automatically and share the mount at the same time.
- 🌐 **Run it where the mount is.** Put the server on a small computer in the observatory, even a Raspberry Pi, and control everything from a laptop in the warm.
- 🖥️ **Control it from a web browser.** Move the mount, watch live position and status, change settings and read the log from any device on your network. Nothing extra to install.
- 🧪 **Practise on a cloudy night.** A built-in simulator behaves like a real mount, so you can learn the controls or test your software without any hardware.

## Works on your computer

| | |
| --- | --- |
| **Windows** | 10 and 11, x64 and x86, MSI installer |
| **Linux** | x64, arm64 and arm, DEB package, including Raspberry Pi 4 and later |
| **macOS** | Intel and Apple silicon, macOS 15 or later, signed and notarized DMG |

The server runs on any of these, and you can use it from a browser on any other Windows, macOS or Linux computer, tablet or phone that can reach it. Run it as a background service that starts with the computer, or start it yourself when you need it.

## Works with your mounts

- **SkyWatcher and Orion mounts** over USB, serial, EQ Direct cable or SkyWatcher Wi-Fi: EQ8, EQ6-R Pro, NEQ6, HEQ5, EQ5, AZ-EQ6, AZ-EQ5, AZ-GTi, Star Discovery, HDX110, Wave and more.
- **German equatorial, polar or fork, and alt-azimuth** mounts, with a meridian flip for German equatorial mounts.
- **More than one mount at a time.** Each telescope is its own Alpaca device with its own settings, and you can mix real mounts and simulators on one server.

## Features

- **GoTo and slewing** in RA/Dec or Alt/Az, with sync and a hand controller panel.
- **Tracking** at sidereal, lunar, solar and King rates, with custom rate offsets.
- **Pulse guiding** for PHD2 and other autoguiders.
- **Park, Home and AutoHome**, with several named park positions.
- **Safety limits** for tracking past the meridian and for the horizon.
- **Live charts and a 3D telescope view** showing what the mount is doing.
- **Mount Status and Mount Configuration pages** that show the controller, gearing and settings in plain terms.
- **Settings Explorer** for every setting, with a simple *Add Telescope* wizard to get started.
- **Alpaca discovery**, several simultaneous clients, and optional password protection.
- **Voice announcements** and a live log monitor.

![The 3D telescope view](GreenSwamp.Alpaca.Server/docs/images/user-guide/telescope-3d-view.png)

## Get started in ten minutes

1. **[Download the installer](https://github.com/Principia4834/GreenSwampAlpaca/releases/latest)** for your computer.
2. Install it and open `http://localhost:31416` in a browser.
3. Connect to the built-in simulator and slew somewhere.
4. Point your astronomy software at the server, then add your real mount when you are ready.

The **[Quick Start](GreenSwamp.Alpaca.Server/docs/QUICK-START.md)** walks through each step, and the [User Guide](https://github.com/Principia4834/GreenSwampAlpaca/wiki) covers everything else.

> **A word of caution.** In its standard settings the server accepts connections from your network and password protection is off, so anyone who can reach it could move your mount. Use it only on a network you trust, never expose it to the internet, and supervise your first moves with a real mount. The User Guide explains how to switch on authentication.

## Documentation

- [Quick Start](GreenSwamp.Alpaca.Server/docs/QUICK-START.md)
- [User Guide](GreenSwamp.Alpaca.Server/docs/USER-GUIDE.md), also available [on the wiki](https://github.com/Principia4834/GreenSwampAlpaca/wiki) as one page per section
- [Releases and installers](https://github.com/Principia4834/GreenSwampAlpaca/releases)
- PDF copies: [Quick Start (PDF)](https://principia4834.github.io/GreenSwampAlpaca/Quick-Start.pdf) and [User Guide (PDF)](https://principia4834.github.io/GreenSwampAlpaca/User-Guide.pdf)
- [Project website](https://principia4834.github.io/GreenSwampAlpaca/)

## Licence

Green Swamp Alpaca Server is free software, released under the [GNU General Public License v3](LICENSE.txt).

---

<details>
<summary><strong>Installing and launching, platform by platform</strong></summary>


## Installing and launching, platform by platform

### Windows Start menu

The MSI installer adds a **GreenSwamp Alpaca Server** folder to the Start menu with two shortcuts:

- **GreenSwamp Alpaca Server** launches the server application. Use this when the server is not already running as a service.
- **GreenSwamp Alpaca Server - Management UI** opens `http://localhost:31416` in the default browser. It does not start the server.

With automatic service startup selected, the installer starts the service during installation and configures it to start on future boots. If manual startup is selected, start **GreenSwamp Alpaca Server** in Windows Services before opening the management UI.

### Linux and Raspberry Pi application menu

The DEB installer adds **main menu > Astronomy > GreenSwamp Alpaca Server** on desktops that support XDG menu merging, including Raspberry Pi OS Bookworm's labwc desktop. It installs a menu fragment under `/etc/xdg/menus/applications-merged/` without replacing system or personal menu layouts. Menu ordering remains controlled by the desktop and personal customisations; other desktops may also list the launcher under Science.

The launcher opens `http://localhost:31416` in the default browser; it does not start the server. After installation, reboot to start the enabled service, or start `greenswamp-alpaca.service` manually before using the launcher.

### macOS Applications folder

Open the DMG and drag the entire **GreenSwamp Alpaca Server** folder to **Applications**. Keep the application and **Configure Background Startup** together. Open the installed folder and launch **GreenSwamp Alpaca Server**, then browse to `http://localhost:31416`. There is no application menu entry on macOS.

The DMG does not automatically enable a background service. Launch the application manually after restarting your Mac, or use the optional helper below.

#### Optional background startup with launchd

The bundled helper configures a per-user **LaunchAgent** using **launchd**, the macOS service manager analogous to systemd. No administrator privileges are required. The server starts at login, is restarted if it exits, and stops at logout. This is not a system-wide LaunchDaemon and does not start before login.

1. Close any manually running GreenSwamp Alpaca Server instance.
2. In **Applications > GreenSwamp Alpaca Server**, double-click **Configure Background Startup**. It opens Terminal with **Enable**, **Disable**, **Status** and **Cancel** options.
3. Select **Enable**, read the actions and warnings, then type **ENABLE** to accept. Pressing Return without acceptance cancels without changes.
4. The helper generates and validates `~/Library/LaunchAgents/com.greenswamp.alpaca.server.plist`, enables and starts the agent, and checks the management UI at the default port 31416. It refuses to enable an already loaded agent, a detected running server, or an occupied default port rather than stopping unidentified processes.
5. Open `http://localhost:31416` yourself; background service mode does not launch a browser. Do not launch a second instance from Applications while the agent is running.

Use **Status** to display launchd information and check the default management address. Use **Disable** and type **DISABLE** to stop the background server and prevent future automatic startup. Disabling interrupts connected clients but keeps the app, plist, settings and logs. To enable it again, rerun the helper and choose **Enable**.

The helper must be run from the installed folder under `/Applications` or your personal `~/Applications`, not from the DMG. Do not move or rename that folder while startup is enabled. During upgrades, disable startup before replacing the folder, then enable it using the new helper. If macOS blocks the downloaded helper, review the warning and use **System Settings > Privacy & Security > Open Anyway** only if you trust the release; do not disable Gatekeeper globally.

Service settings use `~/GreenSwampServer`, with version subfolders, and application logs use `~/GreenSwampServer/Logs`. These settings differ from interactive mode; the helper warns but does not migrate or overwrite existing settings. Launch output and errors are appended to `~/Library/Logs/GreenSwampAlpaca/launchd.out.log` and `launchd.err.log`.

If startup fails, the helper reports an error rather than claiming success. Once registration has occurred, the agent remains enabled until you choose **Disable**. Check **Status** and the launch logs; if you configured a different port, open that address instead of the default used by the helper's checks.

</details>
