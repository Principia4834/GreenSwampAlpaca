# Green Swamp Alpaca Server — User Guide

**2026-11-29 17:03**

---

## Table of Contents

- [Green Swamp Alpaca Server — User Guide](#green-swamp-alpaca-server--user-guide)
  - [Table of Contents](#table-of-contents)
  - [1. Overview](#1-overview)
    - [Where to start](#where-to-start)
    - [What the application does](#what-the-application-does)
    - [How the pieces fit together](#how-the-pieces-fit-together)
    - [Before moving a physical mount](#before-moving-a-physical-mount)
    - [More in depth](#more-in-depth)
      - [ASCOM and Alpaca](#ascom-and-alpaca)
      - [Real mounts and the simulator](#real-mounts-and-the-simulator)
      - [Several mounts at once](#several-mounts-at-once)
  - [2. System Requirements](#2-system-requirements)
    - [Server computer](#server-computer)
    - [What else you need](#what-else-you-need)
    - [Network ports](#network-ports)
    - [Supported mounts](#supported-mounts)
    - [Astronomy software (Alpaca clients)](#astronomy-software-alpaca-clients)
    - [Browser](#browser)
  - [3. Installation](#3-installation)
    - [3.1 Choose and download the package](#31-choose-and-download-the-package)
    - [3.2 Choose how the server will run](#32-choose-how-the-server-will-run)
    - [3.3 Windows (MSI)](#33-windows-msi)
    - [3.4 Linux (DEB)](#34-linux-deb)
    - [3.5 macOS (DMG)](#35-macos-dmg)
    - [3.6 Updates, backups and overrides](#36-updates-backups-and-overrides)
  - [4. Getting Started](#4-getting-started)
    - [4.1 First launch](#41-first-launch)
    - [4.2 Default port and URL](#42-default-port-and-url)
    - [4.3 Try the simulator](#43-try-the-simulator)
    - [4.4 Connecting an ASCOM client](#44-connecting-an-ascom-client)
    - [4.5 Connecting a real mount](#45-connecting-a-real-mount)
  - [5. Navigating the User Interface](#5-navigating-the-user-interface)
    - [5.1 Navigation Menu](#51-navigation-menu)
    - [5.2 Help and Information](#52-help-and-information)
    - [5.3 Display Preferences](#53-display-preferences)
  - [6. Setting Up and Operating a Mount](#6-setting-up-and-operating-a-mount)
    - [6.1 Adding a Telescope Device](#61-adding-a-telescope-device)
    - [6.2 Home](#62-home)
      - [How to shut down](#how-to-shut-down)
    - [6.3 Control](#63-control)
      - [Tabs and header](#tabs-and-header)
      - [Bottom bar](#bottom-bar)
      - [Two kinds of connection](#two-kinds-of-connection)
      - [6.3.1 Coordinate bar](#631-coordinate-bar)
      - [6.3.2 Status bar](#632-status-bar)
      - [6.3.3 GoTo \& Slew panel](#633-goto--slew-panel)
        - [Accept Coordinates dialog](#accept-coordinates-dialog)
        - [Park position manager](#park-position-manager)
        - [Flip Side of Pier dialog](#flip-side-of-pier-dialog)
        - [ReSync dialog](#resync-dialog)
        - [AutoHome dialog](#autohome-dialog)
      - [6.3.4 Hand Controller panel](#634-hand-controller-panel)
        - [HC Settings – Axis Settings](#hc-settings--axis-settings)
        - [HC Settings – Pulse Guide Rates](#hc-settings--pulse-guide-rates)
      - [6.3.5 Mount Info panel](#635-mount-info-panel)
    - [6.4 Axis Chart](#64-axis-chart)
    - [6.5 Pulse Chart](#65-pulse-chart)
    - [6.6 3D Telescope View](#66-3d-telescope-view)
      - [Options](#options)
  - [7. Monitoring and Configuration Pages](#7-monitoring-and-configuration-pages)
    - [7.1 Mount Status](#71-mount-status)
    - [7.2 Mount Configuration](#72-mount-configuration)
    - [7.3 Monitor](#73-monitor)
    - [7.4 Check Settings](#74-check-settings)
    - [7.5 Settings Explorer](#75-settings-explorer)
  - [8. Settings Explorer In Depth](#8-settings-explorer-in-depth)
    - [8.1 Tree Structure](#81-tree-structure)
    - [8.2 Dirty-State Tracking and Saving](#82-dirty-state-tracking-and-saving)
    - [8.3 Observatory Settings](#83-observatory-settings)
      - [GPS and Cartes du Ciel location sources](#gps-and-cartes-du-ciel-location-sources)
    - [8.4 Server Configuration](#84-server-configuration)
      - [Alpaca Settings](#alpaca-settings)
      - [User Interface and Security](#user-interface-and-security)
    - [8.5 Logging Settings](#85-logging-settings)
    - [8.6 Telescope Device Settings](#86-telescope-device-settings)
      - [Understanding the device editors](#understanding-the-device-editors)
      - [Mount Configuration fields](#mount-configuration-fields)
      - [Observatory Configuration fields](#observatory-configuration-fields)
      - [Tracking \& Guiding fields](#tracking--guiding-fields)
      - [Home, limits and safety](#home-limits-and-safety)
      - [Voice and advanced leaves](#voice-and-advanced-leaves)
    - [8.7 Removing a Device](#87-removing-a-device)
    - [8.8 Device Settings Groups](#88-device-settings-groups)
  - [9. Mount Type Configuration Detail](#9-mount-type-configuration-detail)
    - [9.1 German Equatorial Mount (GEM)](#91-german-equatorial-mount-gem)
    - [9.2 Polar / Fork Equatorial Mount](#92-polar--fork-equatorial-mount)
    - [9.3 Alt-Azimuth Mount](#93-alt-azimuth-mount)
  - [10. SkyWatcher Driver Configuration](#10-skywatcher-driver-configuration)
  - [11. Simulator Mode](#11-simulator-mode)
  - [12. Settings Files and Persistence](#12-settings-files-and-persistence)
  - [13. ASCOM Client Compatibility](#13-ascom-client-compatibility)
  - [14. Troubleshooting](#14-troubleshooting)
    - [The browser does not open automatically on startup](#the-browser-does-not-open-automatically-on-startup)
    - [An ASCOM client cannot find the server via discovery](#an-ascom-client-cannot-find-the-server-via-discovery)
    - [A SkyWatcher mount does not connect](#a-skywatcher-mount-does-not-connect)
    - [Settings appear to have been reset or lost](#settings-appear-to-have-been-reset-or-lost)
    - [The Status page shows stale or zero position data](#the-status-page-shows-stale-or-zero-position-data)
    - [A setting change has no effect](#a-setting-change-has-no-effect)
    - [A chart or 3D window does not open](#a-chart-or-3d-window-does-not-open)
    - [A chart is empty or disconnected](#a-chart-is-empty-or-disconnected)
    - [The 3D model is missing or looks wrong](#the-3d-model-is-missing-or-looks-wrong)
  - [Appendix A — Glossary](#appendix-a--glossary)
    - [A.1 Terms](#a1-terms)
    - [A.2 Mount types](#a2-mount-types)
  - [Appendix B — File and Directory Locations](#appendix-b--file-and-directory-locations)
    - [B.1 Application Binaries](#b1-application-binaries)
      - [Windows (MSI installer)](#windows-msi-installer)
      - [Linux (.deb package)](#linux-deb-package)
    - [B.2 User Configuration Files](#b2-user-configuration-files)
    - [B.3 Log and Monitor Files](#b3-log-and-monitor-files)

---

## 1. Overview

**Green Swamp Alpaca Server** lets the astronomy software you already use control your telescope mount, whether that is a real SkyWatcher mount or a built-in simulator.

### Where to start

If you are new to the application, follow this path. Each step points to the part of the guide that covers it.

1. Check that your computer and mount are supported: [System Requirements](#2-system-requirements).
2. Install the server: [Installation](#3-installation).
3. Open the web pages and try the built-in simulator: [Try the simulator](#43-try-the-simulator).
4. Connect your planetarium or imaging software: [Connecting an ASCOM client](#44-connecting-an-ascom-client).
5. When you are ready, set up your real mount: [Connecting a real mount](#45-connecting-a-real-mount).

If a word is unfamiliar, such as *declination* or *meridian flip*, look it up in the [Glossary](#appendix-a--glossary).

### What the application does

Think of Green Swamp Alpaca Server as a translator that sits between your telescope mount and your astronomy software. Planetarium programs, imaging applications and automation tools all want to tell a mount where to point, but each would otherwise need its own way of talking to your particular mount. The server speaks to the mount for them. Your software only has to speak [ASCOM Alpaca](https://ascom-standards.org), an open standard that lets astronomy equipment and software talk to each other over an ordinary network.

Here is what you can do with it:

- **Control your mount from your usual software.** Programs such as Cartes du Ciel, N.I.N.A., Sequence Generator Pro and Voyager can find the server on your network, connect to your mount, and point, track and guide it. Typically a planetarium, an imaging program and a guiding program can all use the same mount at the same time. The computers running those programs don't need any COM ports or special telescope drivers installed. They just need to reach the server over the network.
- **Connect SkyWatcher mounts.** The server works with SkyWatcher mounts, using a USB, serial or Wi-Fi connection. It handles the technical details of talking to the mount's controller. See [System Requirements](#2-system-requirements) for the list of supported mounts.
- **Run more than one mount.** If you have several telescopes, each one appears as its own device, and each keeps its own settings.
- **Practise without any equipment.** A built-in simulator behaves like a real mount, so you can learn the controls, try your software or test a new setup on a cloudy night. It works with all three kinds of mount: German equatorial, polar or fork equatorial, and alt-azimuth.
- **Manage everything from your web browser.** The server has its own web pages where you can move the mount, watch live position and status, change settings, view charts and a 3D picture of the telescope, and see a running log of what the server is doing. You don't install anything extra to use them. Just open the address `http://localhost:31416` in a browser on the server computer, or use the server computer's address from another device on your network.
- **Catch settings mistakes.** The server checks its settings and can repair many problems automatically, so a bad entry is less likely to stop you getting started.

### How the pieces fit together

The server runs on the computer that has the mount connected to it (by USB, a serial or EQ Direct cable, or SkyWatcher Wi-Fi). That computer can run Windows, macOS or Linux, including a Raspberry Pi.

You use the server through a web page. You can open that page in a browser on the same computer, or on any other Windows, macOS or Linux device that can reach the server over your network, such as a laptop in the house while the server sits in the observatory. Your astronomy programs (the *Alpaca clients*) connect to the server over the same network, and they share the mount with the browser.

![Physical configuration: the server computer connected to the mount, with local and remote browsers and Alpaca clients](images/user-guide/physical-configuration.png)

> **Network access and security.** In the standard settings the server accepts connections from other computers on your network (**Allow Remote Access** is switched on), and password protection is switched off. This means anyone who can reach the server's port (31416) could open the web pages and move your mount. Only use the server on a network you trust, such as your home or observatory network, and never expose it directly to the internet. To tighten this, turn on authentication or turn off remote access; see [Server Configuration](#84-server-configuration) (Alpaca Settings, and User Interface and Security).

### Before moving a physical mount

- Check clearance around the telescope, pier and observatory, and make sure cables can move freely throughout the intended travel.
- Configure and test limits and park positions for your own equipment. A warning indicator, configured limit or 3D model is not a substitute for observing the mount or an independent safety system.
- Know how to stop motion. Supervise initial slews, flips, homing and parking, and be especially careful when the mount's position is uncertain after a power interruption.
- Practise unfamiliar controls with a simulator first.

### More in depth

#### ASCOM and Alpaca

**ASCOM** (Astronomy Common Object Model) is an industry-standard way for astronomy software to talk to equipment.

**ASCOM Alpaca** does the same job over a network using web protocols (HTTP), so compatible programs can talk to the server from any computer. Green Swamp Alpaca Server provides the Alpaca *Telescope* interface (the set of commands for controlling a mount) and supports Alpaca *discovery*, which lets many programs find the server on your network automatically. Some older ASCOM programs need an Alpaca-compatible chooser or bridge to connect. See [ASCOM Client Compatibility](#13-ascom-client-compatibility).

Unfamiliar terms such as right ascension, declination, backlash or meridian flip are explained in the [Glossary](#appendix-a--glossary). Review the mount and guiding software documentation before changing advanced settings such as backlash or PEC/PPEC.

#### Real mounts and the simulator

Each telescope you add is either a **SkyWatcher** device or a **Simulator** device. You choose this with the **Mount Type** field in Mount Configuration. (Do not confuse this with the *alignment mode*, which describes the shape of the mount: German equatorial, polar or alt-azimuth. See the [Glossary](#a2-mount-types).)

- **SkyWatcher** devices control a real SkyWatcher mount using the SynScan/SkyWatcher command protocol. A USB or COM port must be set up for the connection.
- **Simulator** devices are pure software. A simulated mount tracks, slews, parks and pulse-guides just like a real one, so it is ideal for testing planetarium software, trying automation scripts, or learning the application without any hardware. It can imitate any of the three mount types described in the [Glossary](#a2-mount-types).

Both kinds behave as full Alpaca telescope devices, and one running server can host SkyWatcher and Simulator devices at the same time.

#### Several mounts at once

The server can run several telescopes at the same time. Each has its own **device number** (0, 1, 2, …), which the server assigns when you add the telescope, and:

- keeps its own complete set of settings, such as serial port, mount type, limits and gearing;
- appears to Alpaca clients as a separate telescope. Clients normally choose it from a list, or you can enter its device number;
- has its own tab on the **Mount Status** and **Mount Configuration** pages;
- can be driven by one or more ASCOM clients independently.

In practice you are limited by the serial ports available for SkyWatcher mounts, or by the computer's resources for simulators.

---

## 2. System Requirements

### Server computer

The server is built on .NET 10 and is published as a self-contained package, so you do not need to install .NET separately. Installers are provided for the platforms below. The operating system must also be supported by .NET 10 (see the [.NET 10 supported OS list](https://github.com/dotnet/core/blob/main/release-notes/10.0/supported-os.md)).

| Platform | Architectures | Package | Minimum operating system |
| --- | --- | --- | --- |
| **Windows** | x64, x86 (32-bit) | MSI installer | Windows 10 (version 1607 or later) or Windows 11 |
| **Linux** | x64, arm64, arm (32-bit) | DEB package | A systemd-based distribution supported by .NET 10, for example Ubuntu 22.04 or later or Debian 13 |
| **macOS** | Intel (x64), Apple silicon (arm64) | DMG disk image | macOS 15 or later |

- Windows Server 2012 or later (x64) can also be used.
- The smallest supported computer is a **Raspberry Pi 4**. Use the arm64 package with a 64-bit Raspberry Pi OS; the 32-bit arm package is for 32-bit systems.
- **macOS hardware:** the server runs on any Mac that can run macOS 15, but the 3D telescope view needs WebGL in the browser. Hardware WebGL needs a Mac with a Metal-capable GPU that macOS 15 supports officially, in practice Apple silicon or an Intel Mac from 2018 or later. An older Mac upgraded with OpenCore Legacy Patcher (for example a 2014 Mac mini) runs the server, but its browser reports WebGL as unavailable and the 3D view shows a warning. Edge and Chrome can be started with software WebGL, which is slower: `open -a "Microsoft Edge" --args --enable-webgl --ignore-gpu-blocklist --use-gl=angle --use-angle=swiftshader`.

### What else you need

- A SkyWatcher mount, or no hardware at all if you only use the built-in simulator.
- A USB, serial (RS-232 or USB-serial) or SkyWatcher Wi-Fi connection between the mount and the server computer. Connect the mount to the computer before you start the server.
- A network connection between the server computer and any other browsers or ASCOM Alpaca clients. A computer running everything itself (server, browser and astronomy software) needs no network.

Use the USB port on newer mounts. For mounts without a USB port or Wi-Fi, an EQ Direct cable is the preferred connection. Suitable cables are available online; one supplier is <http://www.store.shoestringastronomy.com>.

**Wi-Fi mounts:** a SkyWatcher Wi-Fi adapter is often set up to create its own Wi-Fi network. If your server computer joins that network, it may lose its normal network or internet connection while it controls the mount. Plan the network so the server computer can reach both the mount and your other computers.

### Network ports

If you use a firewall, allow these ports on the server computer so that other computers can reach it:

| Port | Used for |
| --- | --- |
| TCP **31416** | The web pages and the Alpaca interface. This is the default; you can change it in the settings. |
| UDP **32227** | Alpaca discovery, which lets client programs find the server automatically. If discovery finds nothing, you can still enter the server's address and port by hand. |

The Windows installer adds a firewall exception for the web port. Other firewalls, including those on Linux and macOS, are not configured for you.

### Supported mounts

The server supports mounts that use the SkyWatcher (Synta) protocol, including:

- **EQ series:** EQ8, EQ8-R, EQ6-R Pro, NEQ6, HEQ5-R Pro, HEQ5, EQ5, EQ4, EQ3 Pro
- **AZ-EQ and AZ series:** AZ-EQ6GT, AZ-EQ5GT, AZ-GTi, Sirius Pro AZ/EQ-G, Orion Atlas Pro AZ/EQ-G
- **Other models:** HDX110, Star Discovery, CQ350, Fusion-120i, Wave 100i, Wave 150i

Other mounts that use the same protocol may work, but they are not listed here.

### Astronomy software (Alpaca clients)

Your planetarium, imaging or guiding program must support **ASCOM Alpaca**. Older programs that only support the traditional ASCOM Platform on Windows need an Alpaca-compatible chooser or bridge. See [ASCOM Client Compatibility](#13-ascom-client-compatibility).

### Browser

The web pages work in a current version of a mainstream browser (such as Edge, Chrome, Firefox or Safari) on the server computer or on any other device that can reach the server. Allow pop-ups for the server's address, because the chart and 3D view windows open separately. The 3D view also needs browser graphics (WebGL) support.

---

## 3. Installation

### 3.1 Choose and download the package

Download the package for your computer from the project's [GitHub Releases page](https://github.com/Principia4834/GreenSwampAlpaca/releases). The packages are self-contained, so you do not need to install .NET. Choose the one that matches your platform and processor:

| Your computer | Package | How to tell which one you need |
| --- | --- | --- |
| Windows | MSI installer: x64 or x86 | Open **Settings → System → About** and read **System type**. Most modern PCs are x64. |
| Linux, including Raspberry Pi | DEB package: x64, arm64 or arm | Run `dpkg --print-architecture` in a terminal. It prints `amd64` (use x64), `arm64` or `armhf` (use arm). |
| macOS | DMG disk image: Intel (x64) or Apple silicon (arm64) | Choose **Apple menu → About This Mac**. Look for **Chip** (Apple silicon) or **Processor** (Intel). |

Your computer may warn you about a downloaded installer. Windows SmartScreen may ask for confirmation; if you downloaded the file from the project's Releases page, choose **More info** and then **Run anyway**. The macOS application is signed and notarized by the project.

### 3.2 Choose how the server will run

On every platform the server can run in either of two ways. Most people should pick one and ignore the other.

- **Run it yourself (user-launched application).** You start the server from the Start menu, Applications or the application menu, and it runs while you are logged in. This suits a laptop or a computer you also use for other things.
- **Run it as a background service.** The server starts by itself when the computer starts, with no one logged in, and keeps running. This suits a computer dedicated to the observatory.

| | Background service | User-launched application |
| --- | --- | --- |
| Started by | Windows service manager, Linux systemd, or the macOS per-user launch agent (started with the `--service` option) | You, from a Start menu entry, Applications or a terminal |
| Runs | Without a logged-in user; Windows and Linux services start at boot | Only while you are logged in and the application is running |
| Opens the browser at start-up | No | Yes, if **Auto-start Browser** is enabled in **Settings Explorer** → **Server Configuration** → **User Interface** |
| Settings and logs | The service locations in the tables below | The interactive locations in the tables below |

> **Run only one at a time.** The two ways of running keep separate settings and both use port 31416. If the service is already running and you start the application yourself, the application detects this and just opens your browser on the running service, so you will be looking at the service's settings, not your own. If you start a service while the application is running, the second one cannot use the port. Stop or disable one before you use the other.

### 3.3 Windows (MSI)

1. Run the MSI and follow the setup wizard. You can change the installation folder.
2. On the **Service Configuration** page choose how the Windows service starts: **Automatic** (the default; starts at boot and is started as soon as the installation finishes) or **Manual** (you start and stop it from the Services console). Choose **Manual** if you plan to launch the server yourself from the Start menu. Choose **Automatic** for a dedicated observatory computer.
3. The installer registers the **GreenSwampAlpacaServer** service (running as Local System), adds a Windows Firewall exception for TCP port 31416, and creates two Start menu entries in a **GreenSwamp Alpaca Server** folder: one launches the server as a user application, and the other (**Management UI**) opens `http://localhost:31416` in your browser.

**Check that it worked.** If you chose Automatic, the service is already running, so open `http://localhost:31416` in a browser, or use the **Management UI** Start menu entry. The browser does not open by itself for a service. If you chose Manual, start the server from the Start menu and the browser opens automatically.

| Item | Default location |
| --- | --- |
| Program files | `C:\Program Files\GreenSwamp\Alpaca Server\` (`Program Files (x86)` for the x86 package on 64-bit Windows) |
| Settings, service mode | `C:\Users\Public\Documents\GreenSwampServer\{version}\` |
| Logs, service mode | `C:\Users\Public\Documents\GreenSwampServer\Logs\` |
| Settings, interactive run | `%AppData%\GreenSwampAlpaca\{version}\` |
| Logs, interactive run | `Documents\GreenSwamp\AlpacaServer\` |

Because the service runs as Local System, it uses the Public Documents location rather than your personal folders. To use the Start menu entry instead of the service, first stop the service in the Services console, and set its start type to Manual or Disabled if it should not start at boot.

**Uninstall.** Remove **Green Swamp Alpaca Server** from **Settings → Apps → Installed apps**. If you want a completely clean start afterwards, you can also delete the settings folders listed above.

### 3.4 Linux (DEB)

Install with `sudo apt install ./<package>.deb` (or `sudo dpkg -i <package>.deb`). The installer:

- places the program in `/opt/greenswamp/alpaca-server/`;
- creates a system account named **greenswamp**, added to the `dialout` group for serial port access;
- installs and enables the `greenswamp-alpaca` systemd service, but does not start it. It starts on the next boot, or immediately with `sudo systemctl start greenswamp-alpaca.service`;
- adds two application menu entries under Science → Astronomy: **GreenSwamp Alpaca Server**, which launches the server as a user application, and **GreenSwamp Alpaca Server - Management UI**, which only opens `http://localhost:31416` in your browser.

> **Choose one way of running.** Because the service is enabled, it starts at the next boot. If you intend to launch the server yourself from the menu, disable the service first (see below). Otherwise the menu entry will only open your browser on the running service.

**Check that it worked.** Start the service (`sudo systemctl start greenswamp-alpaca.service`), then run `systemctl status greenswamp-alpaca.service`, which should report `active (running)`. Open `http://localhost:31416` in a browser. On a computer without a screen, such as a Raspberry Pi in an observatory, open `http://<server address>:31416` from another computer on your network, using the server's host name or IP address (find it with `hostname -I`). The package does not change your firewall. If you use `ufw`, allow the ports with `sudo ufw allow 31416/tcp` and `sudo ufw allow 32227/udp`.

| Item | Default location |
| --- | --- |
| Program files | `/opt/greenswamp/alpaca-server/` |
| Service unit | `/lib/systemd/system/greenswamp-alpaca.service` |
| Settings, service mode | `/var/lib/greenswamp-alpaca/{version}/` |
| Logs, service mode | `/var/lib/greenswamp-alpaca/Logs/` and the systemd journal (`journalctl -u greenswamp-alpaca`) |
| Settings, interactive run | `~/.config/GreenSwampAlpaca/{version}/` |
| Logs, interactive run | `~/GreenSwamp/AlpacaServer/` |

**To run the server as a user-launched application instead of the service,** stop and disable the service (`sudo systemctl disable --now greenswamp-alpaca.service`), then start **GreenSwamp Alpaca Server** from the application menu, or run `/opt/greenswamp/alpaca-server/GreenSwamp.Alpaca.Server` from a terminal, as your own account and without the `--service` option. Your account needs access to the serial port (usually membership of the `dialout` group). The server runs until you close it, and the browser opens automatically when Auto-start Browser is enabled and a desktop session is available.

If a USB-serial adapter is not accessible, confirm that the account running the server belongs to the `dialout` group.

**Uninstall.** Run `sudo apt remove greenswamp-alpaca-server`. This stops and disables the service and removes the program files. Use `sudo apt purge greenswamp-alpaca-server` to also remove the `greenswamp` account and the `/var/log/greenswamp` folder. Settings in `/var/lib/greenswamp-alpaca/` and in your home folder are not removed by either command.

### 3.5 macOS (DMG)

1. Open the DMG and copy the **entire folder** (the application together with *Configure Background Startup*) into **Applications**, or into your personal Applications folder. Do not run it from the disk image.
2. Start **GreenSwamp Alpaca Server** from Applications. This runs it as a user-launched application. The application is signed and notarized, so macOS may ask you to confirm that you want to open an application downloaded from the internet.
3. Optional: to run the server in the background whenever you log in, open **Configure Background Startup** from the installed folder (it opens Terminal; macOS may ask to allow it to control Terminal) and choose *Enable*. This creates a per-user launch agent; it is not a boot-time service and stops at logout. Use the same helper to disable it or show its status. If macOS blocks the helper, open **System Settings → Privacy & Security** and allow it.

**Check that it worked.** The browser opens automatically when you start the application (if Auto-start Browser is enabled). Otherwise open `http://localhost:31416`.

| Item | Default location |
| --- | --- |
| Application | `/Applications/GreenSwamp Alpaca Server.app` |
| Settings, interactive run | `~/.config/GreenSwampAlpaca/{version}/` |
| Logs, interactive run | `~/GreenSwamp/AlpacaServer/` |
| Settings, background startup | `~/GreenSwampServer/{version}/` |
| Logs, background startup | `~/GreenSwampServer/Logs/` and `~/Library/Logs/GreenSwampAlpaca/` (launchd output) |

Background startup uses a different settings folder from interactive launches, and existing settings are **not** migrated automatically. Do not start a second instance while the background agent is running, because both use port 31416.

**Uninstall.** If you enabled background startup, open **Configure Background Startup** and choose *Disable* first. Then delete the application folder from Applications. Settings and logs in the folders above are not removed.

### 3.6 Updates, backups and overrides

After installing an update, the server creates a new version folder for its settings and migrates your settings into it. For a backup, stop the server and copy the active versioned folder. **Check Settings** shows the folder in use. The settings location can be overridden; see [Appendix B](#appendix-b--file-and-directory-locations) for the full list of files, run modes and overrides.

---

## 4. Getting Started

### 4.1 First launch

Start the server (see [Installation](#3-installation)) and open `http://localhost:31416` in a web browser on the server computer. When the server starts as a user-launched application, the browser opens for you.

On first launch the server creates a default configuration with a single **Simulator (GEM)** device, so the application is usable straight away without any hardware. You will see the **Home** page. The simulator appears on the status and settings pages.

If the page does not open, check that the server is running (a service does not open the browser by itself), and that you are using the correct port. See [Troubleshooting](#14-troubleshooting).

### 4.2 Default port and URL

| | Value |
| --- | --- |
| Default Alpaca port | **31416** |
| Web pages on the server computer | `http://localhost:31416` |
| Web pages from another computer | `http://<server address>:31416` |
| Alpaca interface for client programs | `http://<server address>:31416/api/v1/telescope/{deviceNumber}/` |
| Setup redirect (legacy) | `http://localhost:31416/setup/v1/Telescope/{deviceNumber}/setup` → redirects to Mount Configuration |

Most astronomy programs find the server automatically, so you will rarely type the Alpaca interface address yourself. It is shown for programs that need it. The device number is the number the server gave the telescope (the first is 0).

You can change the port in **Settings Explorer** → **Server Configuration** → **Alpaca Settings**. Restart the server for a port change to take effect. If you change the port, update your firewall too, because the Windows installer only opens the default port.

### 4.3 Try the simulator

Before you connect a real mount, spend a few minutes with the simulator.

1. Open **Control** in the navigation menu.
2. Select the simulator's device tab.
3. Click the **Connect** icon at the lower right of the page.
4. Once connected, try the readouts and controls: start tracking, slew to a position, and watch the position change.

If there is no simulator in the list, add one with **Add Telescope** and choose **Simulator**; see [Adding a Telescope Device](#61-adding-a-telescope-device). When the wizard finishes it offers **Apply Hot Reload**. Hot reload makes the server switch on the new telescope straight away, and it disconnects any clients that are connected at the time. Choose **Not now** if you would rather restart the server yourself later.

### 4.4 Connecting an ASCOM client

In your planetarium, imaging or guiding application (for example Cartes du Ciel, N.I.N.A., Sequence Generator Pro, PHD2 or SharpCap):

1. Choose **ASCOM Alpaca** as the telescope type. If your program only offers the traditional ASCOM chooser, see [ASCOM Client Compatibility](#13-ascom-client-compatibility).
2. Let the program search for the server (Alpaca discovery), **or** enter the server's IP address and port by hand.
3. Select the device number or name that matches the mount you want to control.
4. Connect. The mount should then begin reporting its position and status. You can confirm the connection on the **Mount Status** page, which shows the number of connected clients.

If the program finds nothing, check that the server is running, that it is on the same network as the client, and that your firewall allows the ports listed in [Network ports](#network-ports). Remote clients also need **Allow Remote Access** to be switched on (see [Alpaca Settings](#alpaca-settings)). You can always connect by entering the address by hand.

> **Tip:** Several ASCOM clients can connect to the same device at the same time. The server counts the connected clients for each device and shows the number on the **Mount Status** page.

### 4.5 Connecting a real mount

When you are comfortable with the simulator, set up your real mount. Read [Before moving a physical mount](#before-moving-a-physical-mount) first.

1. Connect the mount to the server computer (USB, serial or EQ Direct cable, or SkyWatcher Wi-Fi) and power it on.
2. Add a SkyWatcher device with **Add Telescope**: choose **SkyWatcher**, choose the alignment mode that matches your mount (German equatorial, polar/fork or alt-azimuth), enter your observing site (latitude, longitude and elevation), and choose the serial port and baud rate. See [Adding a Telescope Device](#61-adding-a-telescope-device) and [SkyWatcher Driver Configuration](#10-skywatcher-driver-configuration).
3. Apply the change (**Apply Hot Reload**) so the new telescope is active.
4. Check the settings that protect your equipment, especially limits and park positions, before you move the mount. See [Mount Type Configuration Detail](#9-mount-type-configuration-detail) and the **Limits** and **Home and Park** groups in [Telescope Device Settings](#86-telescope-device-settings).
5. Check that the computer's date, time and time zone are correct, and that your site location is right. Pointing and tracking depend on them.
6. Open **Control**, select the device tab, click **Connect**, and make a small, supervised move first.

---

## 5. Navigating the User Interface

Everything in Green Swamp Alpaca Server is done in your web browser. The **navigation drawer** on the left takes you to each page, and the **Help** button at the top right opens information about the application. This section describes both; the pages themselves are described in [6. Setting Up and Operating a Mount](#6-setting-up-and-operating-a-mount) and [7. Monitoring and Configuration Pages](#7-monitoring-and-configuration-pages).

### 5.1 Navigation Menu

Use the left-side navigation drawer to move between pages and open dialogs.

| Entry | Purpose |
| --- | --- |
| **Home** | Welcome page, carousel and device tiles |
| **Control** | Connect and operate a selected telescope |
| **Status** | Live mount telemetry |
| **Configuration** | Per-device configuration overview |
| **Monitor** | Live log records and logging filters |
| **Add Telescope** | Create a simulator or SkyWatcher device |
| **Settings Explorer** | Edit application and telescope settings |
| **Check Settings** | Validate settings and locate settings files |
| **Display Preferences** | Change this browser's appearance, zoom and language preferences |
| **Shutdown** | Open the shutdown confirmation |

![Navigation drawer showing the application pages and actions](images/user-guide/navigation-menu.png)

To open the **Axis Chart**, **Pulse Chart** or **3D View**, go to **Control**, select and connect the telescope, then use the buttons in its **Mount Info** panel. They open in separate browser windows. Allow pop-ups for the server if necessary.

### 5.2 Help and Information

Click on the Help button on any page to show the information panel

![Information panel, about, credits, license, online help and Alpaca reference](images/user-guide/help-info.png)

1. **About** – provides a short description of the application
2. **Credits** – lists the primary authors, technologies and libraries used and credits members of the astronomical community who have contributed both directly or indirectly
3. **License** – the application license (GNU GENERAL PUBLIC LICENSE Version 3, 29 June 2007)
4. **Online Help** – click to open the online help wiki (opens new browser window)
5. **Alpaca** – click to open the Alpaca web site (opens new browser window)

### 5.3 Display Preferences

Open **Display Preferences** from the navigation menu to change how the application looks in the browser you are using. The choices are saved for that browser only, so another browser or computer keeps its own settings.

- **Appearance:** light, dark or system.
- **Theme colour:** the accent colour used by the interface. The **Red Light** theme stays dark and adds a brightness control, which is useful for preserving night vision.
- **User Interface Zoom:** 75% to 150%.
- **Display Language** and **Regional Format:** changing either one reloads the page to apply the choice.

![Display preferences showing appearance and regional options](images/user-guide/display-preferences.png)

---

## 6. Setting Up and Operating a Mount

This section covers the pages you use to set up a telescope and then run it: add the device, start from Home, and operate the mount from the Control page. The charts and 3D view open from the Control page, so they are described here too.

### 6.1 Adding a Telescope Device

The Add Telescope wizard creates a new telescope device. Run it first when you set up a new mount, and again whenever you want to add another simulator or mount.

1. Select **Add Telescope** in the navigation menu, or select **Telescope Devices** in
   **Settings Explorer** and click **Add Device**.
2. Enter a name and choose **Simulator** or **SkyWatcher**.
3. Choose German equatorial (GEM), polar/fork, or alt-azimuth; for polar, choose the primary side.
4. Enter and confirm the latitude, longitude and elevation, or copy an existing observatory and
   confirm its values. North and east are positive; elevation is in metres. Copying an observatory
   does not link the telescope to it, so later observatory edits do not update the telescope.
5. For SkyWatcher, choose or enter a serial port and baud rate, or leave the port blank to
   configure it later. The telescope can still be activated, but needs a valid port before connecting.
6. Review the settings and click **Create Telescope**. A device number is assigned automatically.
   Creating the device saves its settings but does not connect it.
7. Choose **Apply Hot Reload** to activate the telescope now, or **Not now** to defer activation.
   Hot reload rebuilds all device registrations and disconnects connected clients after confirmation.
   If you defer, the telescope is not usable until you apply changes in **Settings Explorer →
   Telescope Devices** or restart the server; it may already be listed on some pages.

The wizard presents identity, geometry, location, connection and review steps. These examples show the identity, location, review and activation screens:

![Add Telescope wizard identity step](images/user-guide/add-telescope-identity.png)

![Add Telescope wizard location step](images/user-guide/add-telescope-location.png)

![Add Telescope wizard review step](images/user-guide/add-telescope-review.png)

![Add Telescope wizard activation and hot reload choice](images/user-guide/add-telescope-reload.png)

Review the device's remaining settings, including mount limits, before connecting hardware.

---

### 6.2 Home

The Home page is where you start. From here you can open any telescope, see which mounts are connected and shut the server down.

![Home page with two device tiles, one Simulator and one SkyWatcher](images/user-guide/home-two-devices.png)

1. **Carousel** – a slideshow of pictures. Use the arrows or dots to move between pictures, or click a picture to stop or restart the automatic scrolling. If more than one slideshow is available, a button group above the picture chooses between them. The carousel is decorative.
2. **Device tiles** – a row along the bottom of the page, one tile for each telescope device. Scroll sideways if there are more tiles than fit. If you see "No telescope devices are configured", use **Add Telescope** (see [6.1 Adding a Telescope Device](#61-adding-a-telescope-device)).
3. **Navigation drawer** – the menu on the left (see [5.1 Navigation Menu](#51-navigation-menu)). **Shutdown** is at the bottom of the list.

Each device tile has four controls:

| Control | What it does |
| --- | --- |
| <img src="images/user-guide/icons/telescope.png" width="23" alt="Telescope"> **Telescope button** (icon and device name) | Opens the [Control page](#63-control) for that device. A tile marked **Disabled** has been switched off in the device settings. |
| <img src="images/user-guide/icons/info.png" width="23" alt="Info"> **Info button** | Shows the device number, name, description, mount type and alignment mode. A disabled device also shows its status. |
| <img src="images/user-guide/icons/status-link.png" width="23" alt="Connected"> <img src="images/user-guide/icons/status-link-off.png" width="23" alt="Not connected"> **Link icon** | Green when the server is connected to the mount, grey when it is not. It refreshes every two seconds. |
| <img src="images/user-guide/icons/settings.png" width="23" alt="Settings"> **Settings cog** | Opens the device's [Mount Configuration](#72-mount-configuration) page. |

![The device information dialog for a SkyWatcher device](images/user-guide/home-device-info.png)

#### How to shut down

1. Park and disconnect your mounts first (see [Before moving a physical mount](#before-moving-a-physical-mount)). Stopping the server does not park a mount.
2. Select **Shutdown** at the bottom of the navigation drawer. The same button is also at the bottom left of the [Control page](#63-control).
3. Read the confirmation message. If any mounts are connected, it starts by telling you how many ("There is 1 mount connected."). Confirm to continue or cancel to leave the server running.
4. The server closes any chart or 3D windows, stops, and the browser shows a "stopped" page. Other browser tabs showing the application close or show the same page.

![The shutdown confirmation dialog with one mount connected](images/user-guide/shutdown-confirm.png)

To use the server again, start it the way you normally do (see [3.2 Choose how the server will run](#32-choose-how-the-server-will-run)).

---

### 6.3 Control

The Control page is where you operate a telescope. It shows where the mount is pointing, what it is doing, and gives you the controls to move it.

![The Control page for the simulator](images/user-guide/mount-control-overview.png)

| # | Area | Purpose | Details |
| --- | --- | --- | --- |
| 1 | **Tabs and header** | Choose the telescope; export settings and logs | below |
| 2 | **Coordinate bar** | Where the mount is pointing | [6.3.1](#631-coordinate-bar) |
| 3 | **Status bar** | Icons showing what the mount is doing | [6.3.2](#632-status-bar) |
| 4 | **GoTo & Slew panel** | Go to a position; park, home, track, flip, ReSync, AutoHome, limits | [6.3.3](#633-goto--slew-panel) |
| 5 | **Hand Controller panel** | Move the mount by hand, at a chosen speed | [6.3.4](#634-hand-controller-panel) |
| 6 | **Mount Info panel** | Dials, charts and the 3D view | [6.3.5](#635-mount-info-panel) |
| 7 | **Bottom bar** | Shutdown, Stop and Connect | below |

The three panels sit side by side and wrap onto the next line on a narrow window.

#### Tabs and header

There is one tab for each telescope device, and each tab is a separate view of that mount. The address changes to `/mount-control/{device number}` so you can bookmark a mount. A **Simulator** badge appears when the selected device is the simulator.

<img src="images/user-guide/icons/export.png" width="23" alt="Export"> **Export Settings & Logs** opens a dialog showing the estimated number and size of the files. **Create** builds and downloads the archive, **Cancel** closes the dialog, and if something goes wrong you can **Retry** or **Close**. Check the archive for personal information, such as your location, before sharing it.

#### Bottom bar

![The bottom bar, showing Shutdown at the left, the red Stop in the centre and Connect at the right](images/user-guide/control-bottom-bar.png)

| Button | What it does |
| --- | --- |
| <img src="images/user-guide/icons/power.png" width="23" alt="Shutdown"> **Shutdown** (power icon, left) | Opens the shutdown confirmation described in [How to shut down](#how-to-shut-down). Use it only when all mounts are parked and disconnected. |
| <img src="images/user-guide/icons/stop.png" width="23" alt="Stop"> **Stop** (red, centre) | Stops all axis motion immediately. It becomes available once the mount has connected at least once. It is a software stop, not a hardware emergency stop. |
| <img src="images/user-guide/icons/connect.png" width="23" alt="Connect"> <img src="images/user-guide/icons/disconnect.png" width="23" alt="Disconnect"> **Connect / Disconnect** (link icon, right) | Connects or disconnects this page from the mount. A spinner shows while it is connecting. |

#### Two kinds of connection

This page has its own connection to the mount, and every other program (an Alpaca client) has its own. They are independent:

- The controls on this page stay greyed out until you select **Connect** here, even if another program is already connected.
- Disconnecting this page does not stop the mount or park it, and does not disconnect other programs.

> **Safety:** Flip, Home, Park and AutoHome can move the mount a long way. Check the route and the cables, and watch the mount while it moves. ReSync changes what the server believes about the mount's position, so make sure the mount really is at the reference position first. Test your limits on your own equipment, and do not assume that a limit warning will stop the mount.

---

#### 6.3.1 Coordinate bar

The coordinate bar runs across the top of the page and shows where the mount is pointing. The values are read-only and update continuously.

![The coordinate bar showing RA, Dec, Az, Alt, LHA and LST](images/user-guide/control-coordinate-bar.png)

| Value | Meaning |
| --- | --- |
| **RA** | Right ascension in hours, minutes and seconds. |
| **Dec** | Declination in degrees, minutes and seconds. |
| **Az** | Azimuth: compass direction in degrees. |
| **Alt** | Altitude: height above the horizon in degrees. |
| **LHA** | Local hour angle: how far the telescope is east or west of the meridian. |
| **LST** | Local sidereal time: the right ascension now crossing the meridian. |

See the [Glossary](#a1-terms) for fuller definitions.

#### 6.3.2 Status bar

The row of icons below the coordinate bar shows the state of the mount. They are indicators, not buttons. Hover over an icon to see a description.

![The status bar with the mount tracking](images/user-guide/control-status-bar.png)

| Icon | Meaning |
| --- | --- |
| <img src="images/user-guide/icons/status-home.png" width="23" alt="Home"> **Home** | Green when the mount is at its home position. |
| <img src="images/user-guide/icons/status-park.png" width="23" alt="Parked"> **Parked** (P) | Blue when the mount is parked. |
| <img src="images/user-guide/icons/status-slewing.png" width="23" alt="Slewing"> **Slewing / moving** | Amber while the mount is moving. |
| <img src="images/user-guide/icons/status-tracking.png" width="23" alt="Tracking"> **Tracking** | Green while tracking. Hover to see the tracking rate. |
| <img src="images/user-guide/icons/status-pulse.png" width="23" alt="Pulse guiding"> **Pulse guiding** | Amber while a guiding program is sending guide pulses. |
| <img src="images/user-guide/icons/pier-east.png" width="23" alt="Pier side east"> <img src="images/user-guide/icons/pier-west.png" width="23" alt="Pier side west"> **Pier side** | An arrow showing the side of the pier the telescope is on: the north-east arrow is **Pier Side East** and the north-west arrow is **Pier Side West**. |
| <img src="images/user-guide/icons/limits.png" width="23" alt="Limits"> **Limits** | Shows whether limits are off, on or triggered. Hover for the current state. |
| <img src="images/user-guide/icons/voice-on.png" width="23" alt="Voice on"> <img src="images/user-guide/icons/voice-off.png" width="23" alt="Voice off"> **Voice** | Shows whether voice announcements are on. |
| <img src="images/user-guide/icons/status-link.png" width="23" alt="Connected"> <img src="images/user-guide/icons/status-link-off.png" width="23" alt="Not connected"> **Connection** | Shows the connection state and the number of connected clients. Hover for the count. An orange **0** means a program has connected before but none is connected now. |

An icon that is greyed out means that state is not active.

#### 6.3.3 GoTo & Slew panel

This panel sends the mount to a position and holds the buttons for parking, homing, tracking and the other mount actions. It works only while this page is connected to the mount.

![The GoTo & Slew panel in RA/Dec mode with a target typed in](images/user-guide/goto-slew-panel.png)

**Go to a position**

1. Choose **RA/Dec** or **Alt/Az** with the toggle below the entry fields.
2. Type the target in the two fields. Examples that are accepted: `23 15 12.55`, `23:15:12.55`, `23h 15m 12.55s`, `23.75`, `+56° 19′ 25.57″` and `-56.32`. Use spaces or colons between the parts. A single comma is accepted as a decimal point only if there is no full stop in the value.
3. Select **Go To**. Check the coordinates in the [Accept Coordinates dialog](#accept-coordinates-dialog) and select **Accept**. The mount slews to the target.

RA must be 0 or more and less than 24 hours. Dec and Alt are −90° to +90°, and Az is 0° to 360°. Minutes must be whole numbers from 0 to 59. Anything out of range is rejected before the mount moves. Go To is also refused if the target is below the horizon Go To limit.

**Copy** puts the mount's current coordinates into the fields without moving the mount. **Sync** tells the mount that it is currently pointing at the entered RA/Dec instead of moving it. Sync is available only in RA/Dec mode and only if the mount supports it. A bad Sync makes later pointing inaccurate, and a Sync that moves the position too far may be refused if a sync limit is enabled (see [Home, limits and safety](#home-limits-and-safety)).

**Mount action buttons**

The column of icon buttons holds the mount actions. Each button is greyed out when it is not available.

| Button | What it does | Available when |
| --- | --- | --- |
| <img src="images/user-guide/icons/park.png" width="23" alt="Park"> **Park / Unpark** | Park moves the mount to the park position chosen in the settings and unpark releases it. Asks for confirmation. | Connected, and the mount supports it |
| <img src="images/user-guide/icons/home.png" width="23" alt="Home"> **Home** | Moves the mount to its home position (see [Home](#a1-terms) in the Glossary). Asks for confirmation. | Connected, not parked, and the mount can find home |
| <img src="images/user-guide/icons/tracking.png" width="23" alt="Tracking"> **Tracking** | Turns tracking on or off. Tracking resumes after a slew. On an alt-az mount the field slowly rotates, which shows up as star trails in long exposures unless you use a field de-rotator. | Connected |
| <img src="images/user-guide/icons/flip.png" width="23" alt="Flip"> **Flip** | Opens the [Flip dialog](#flip-side-of-pier-dialog) to move a German equatorial mount to the other side of the pier. | German equatorial mode, connected, not slewing |
| <img src="images/user-guide/icons/resync.png" width="23" alt="ReSync"> **ReSync** | Opens the [ReSync dialog](#resync-dialog) to tell the mount it is at Home or a park position. | Connected, not slewing |
| <img src="images/user-guide/icons/autohome.png" width="23" alt="AutoHome"> **AutoHome** | Opens the [AutoHome dialog](#autohome-dialog) to find the home sensors. | Connected, not parked, and the mount has home sensors |
| <img src="images/user-guide/icons/limits.png" width="23" alt="Limits"> **Limits** | Turns the tracking and horizon limits on or off. | Connected |
| <img src="images/user-guide/icons/settings.png" width="23" alt="Settings"> **Settings cog** | Opens the GoTo & Slew settings. | – |

**GoTo & Slew settings**

Open the settings with the cog <img src="images/user-guide/icons/settings.png" width="23" alt="Settings"> at the bottom of the button column. You normally set these once when you set up a mount, and revisit them when your site, horizon or park position changes.

![The GoTo & Slew Settings panel with the park position section expanded](images/user-guide/goto-settings.png)

| Setting | What it is for |
| --- | --- |
| **Park Positions** | The drop-down chooses the position used when you park, including when another program asks the server to park. The cog next to it opens the [park position manager](#park-position-manager). |
| **Tracking Limits** | What the mount does when it reaches its tracking limit: **No action**, **Stop tracking** or **Park**. The cog sets **Flip Angle** (0–30°) and **Tracking Limit After Flip Angle** (0–15°). These are angles, not times. |
| **Horizon Limits** | What the mount does when it reaches the horizon limit: **No action**, **Stop tracking** or **Park**. The cog sets **Horizon Tracking Limit** and **Horizon GoTo Limit** (−20° to +30°). The GoTo limit refuses targets that are too low. |
| **Voice announcements** | Switches spoken announcements on or off for this device. |

Choose **Save** to apply your changes to the running mount. This does not write the device settings file, so to keep the changes after a restart make the same changes in [Settings Explorer](#8-settings-explorer-in-depth). **Cancel** throws away unsaved changes and **Close** leaves the panel. If you choose **Park** as a limit action, check the park position is a safe destination.

##### Accept Coordinates dialog

Go To and Sync both show the coordinates in a standard format for you to check. Select **Accept** to start the move or change the sync, or **Cancel** to do nothing.

![The Accept Coordinates dialog for a Go To](images/user-guide/goto-accept-coordinates.png)

##### Park position manager

Park positions are saved positions you can park at. Every mount starts with two: **Home**, which is the same as the Home button, and **Default**, which is the park position from earlier versions of the software (or home, if you never set one). Positions are stored separately for equatorial, polar and alt-az mounts.

![The park position manager with two positions listed and Add New expanded](images/user-guide/goto-park-manager.png)

- **Add New:** connect the mount, move it carefully to the position you want, select **Add New**, type a name of up to 12 characters and select **Create**.
- **Update:** replaces the selected position with the mount's current position.
- **Delete:** removes the selected position straight away, with no confirmation. At least one position must stay.
- **Close:** closes the manager. Changes are applied immediately.

Choose your position in the **Park Positions** list and select **Save** before you park. Check the whole route to the park position is clear.

##### Flip Side of Pier dialog

![The Flip Side of Pier dialog](images/user-guide/goto-flip-dialog.png)

Moves a German equatorial mount to the other side of the pier while pointing at the same part of the sky. The telescope must be within the flip angle limits.

- **Flip Now:** starts the flip.
- **Flip on next GoTo:** when on, the next Go To crosses the meridian before tracking. **Cancel** still keeps the current switch setting, so put it back first if you do not want to change it.

On other mount types, Flip moves the mount to the alternative position: an alt-az mount swings around the south azimuth and slews 360° through north, so check that the cables will not twist or bind.

##### ReSync dialog

![The ReSync dialog with Home selected](images/user-guide/goto-resync-dialog.png)

ReSync resets the mount's axis positions to a known reference without moving the mount. Use it when the mount lost its position but you know where it is, for example after you moved it by hand.

1. Put the mount at the exact position you are going to tell it about.
2. Choose **Sync to Home position**, or **Sync to Park position** and pick the named position.
3. Select **ReSync**.

ReSync does not move the mount. If the mount is not really at that position, the server's idea of the position will be wrong.

##### AutoHome dialog

![The AutoHome dialog for a German equatorial mount, with the sensor position fields visible](images/user-guide/goto-autohome-dialog.png)

AutoHome helps recover when the mount starts in an unknown position, for example after a power loss. It moves each axis in small steps towards its home sensor. Use it only if your mount has home sensors.

- **Degree limit:** the farthest the search will travel, from 20° to 179° (starts at 100°). If the sensor is not found you can run it again.
- **Dec offset** (German equatorial only): moves the mount 0, −90° or +90° after home is found, for example for a side-saddle telescope.
- **Sensor positions** (German equatorial only): the home sensor may be a few degrees away from the nominal 90°/90° position. To find your values, run AutoHome once with the defaults, note where the mount actually stops (for example 87°, 91°), and enter those values (85° to 95°). **Reset sensor positions to 90** puts both back to 90°.
- **Start** begins the search with a progress bar, **Stop** ends it early and **Cancel** closes the dialog before you start.

If you lose power after a long move, AutoHome may search in the direction that twists the cables. Watch the mount the whole time.

#### 6.3.4 Hand Controller panel

The Hand Controller works like the handset on a physical mount: press a direction button to move the mount by hand. It is useful for centring a target or checking that the mount moves the way you expect.

![The Hand Controller panel showing the direction grid, the speed slider, the two tick boxes, the mode toggle, the gamepad icon and the settings cog](images/user-guide/hand-controller-panel.png)

- **Direction buttons:** a three-by-three grid. The eight outer buttons (<img src="images/user-guide/icons/north-west.png" width="23" alt="north west"> <img src="images/user-guide/icons/north.png" width="23" alt="north"> <img src="images/user-guide/icons/north-east.png" width="23" alt="north east"> <img src="images/user-guide/icons/west.png" width="23" alt="west"> <img src="images/user-guide/icons/east.png" width="23" alt="east"> <img src="images/user-guide/icons/south-west.png" width="23" alt="south west"> <img src="images/user-guide/icons/south.png" width="23" alt="south"> <img src="images/user-guide/icons/south-east.png" width="23" alt="south east">) move the mount north, north-east, east and so on; the diagonal buttons move both axes together. The centre button <img src="images/user-guide/icons/stop.png" width="23" alt="Stop"> is **Stop**.
- **Speed slider:** eight steps, from slowest (1) to fastest (8). Start slow and check which way the mount really moves before relying on the direction labels.
- **Mode:** **Axes**, **Guiding** or **Pulse**.
  - **Axes**: directions follow the mount's two axes. Use the Flip settings if a direction is the wrong way round.
  - **Guiding**: directions follow the ASCOM guiding convention, as guiding programs use.
  - **Pulse**: each press sends short timed moves, using the pulse settings below.
- **One Click Start:** click once to start moving and click again to stop. When it is off, the mount moves only while you hold the button. In one-click mode, choosing a different direction stops the previous one first.
- **Keys Off for Go To:** disables the direction buttons while the mount is slewing to a target.
- **Gamepad icon** <img src="images/user-guide/icons/gamepad.png" width="23" alt="Gamepad">: turns gamepad control on (the icon is green while on).

The speed, mode and tick boxes are remembered.

**Using a gamepad**

Connect a standard gamepad to the computer running the browser, select the mount, and click the gamepad icon. If the browser does not see the gamepad, press a button on it. Hover over the information icon for the button map:

| Gamepad | Action |
| --- | --- |
| D-pad | Move, as the direction buttons (respects One Click Start) |
| Shoulder buttons | Speed down or up |
| Bottom button (A) | Tracking on or off |
| Left button (X) | Home |
| Top button (Y) | Park or unpark |
| Right button (B) | Stop |

Home and Park start without asking for confirmation. If the gamepad is disconnected or switched off while the mount is moving, the mount is stopped. This is not a hardware emergency stop.

**Hand Controller settings**

Open the settings with the cog <img src="images/user-guide/icons/settings.png" width="23" alt="Settings">. You need them when a direction moves the wrong way, when you want backlash compensation for hand moves, or when you use Pulse mode. The dialog is titled **HC Settings** and has two tabs.

##### HC Settings – Axis Settings

![The HC Settings dialog on the Axis Settings tab](images/user-guide/hc-settings-axis.png)

| Setting | Meaning |
| --- | --- |
| **Flip RA/Az** | Reverses the direction of the RA or azimuth axis (east and west). |
| **Flip Dec/Alt** | Reverses the direction of the Dec or altitude axis (north and south). |
| **Anti-backlash RA/Az**, **Anti-backlash Dec/Alt** | Adds a small compensating move when an axis changes direction, to take up the free play in the gears. Works best at slow speeds. |

These four switches apply and are saved straight away; closing the dialog does not undo them.

##### HC Settings – Pulse Guide Rates

![The HC Settings dialog on the Pulse Guide Rates tab showing the table of eight speeds](images/user-guide/hc-settings-pulse.png)

The table has one row for each of the eight speed steps and is used in Pulse mode.

| Column | Meaning |
| --- | --- |
| **Speed** | The speed step on the slider. |
| **Duration (ms)** | How long each pulse lasts (at least 1 ms). |
| **Interval (ms)** | The gap between pulses (at least 1 ms). |
| **Rate** | How fast the mount moves during a pulse, from 0.001 up to the mount's maximum slew rate. |

Select **Save** to apply your edits to the table, or **Cancel** to discard them.

#### 6.3.5 Mount Info panel

The Mount Info panel shows the mount's position on dials and opens the chart and 3D windows.

![The Mount Info panel showing the RA/Dec dials and the three buttons](images/user-guide/mount-info-panel.png)

- **Dials:** choose **RA/Dec**, **Alt/Az** or **Optics**. Optics shows the actual position of the two mount axes (X and Y).
- **Axes Chart**, **Pulse Chart** and **3D View:** open in new browser windows for this device. See [6.4 Axis Chart](#64-axis-chart), [6.5 Pulse Chart](#65-pulse-chart) and [6.6 3D Telescope View](#66-3d-telescope-view). Allow pop-ups for the server if the browser blocks them.

---

### 6.4 Axis Chart

The Axis Chart plots the position of the mount's two axes over time. Use it to see a slew start and finish, check that tracking is smooth, or spot an axis that moves when it should not.

To open the Axis Chart, go to **Control** and select **Axis Chart** in **Mount Info**. The chart opens in its own browser window; allow pop-ups for the server if nothing appears.

![Axis Chart with axis traces and chart controls](images/user-guide/axis-chart.png)

**What you see**

- The header and chart title show the two axis names, which follow the mount's alignment mode (for example RA / Dec, or Az / Alt), the mount name and the device number. Axis 1 is the red line and Axis 2 is the blue line.
- Time runs left to right. The vertical axis uses the selected scale.
- The chart starts empty and fills as the mount reports its position. Points are recorded only while the window is open, and closing the window discards them.
- A mount that is tracking shows a slow, steady slope on its RA axis. That is normal.
- Hovering over the lines does not show values.

| Control | Purpose |
| --- | --- |
| **Data window** | How much recent history is shown: 10 seconds, 30 seconds (default), 2, 5, 15 or 30 minutes. Not available while paused. |
| **Scale** | **Steps** (default) shows raw motor steps. **Degrees** and **Arc-seconds** convert the steps using the mount's steps per revolution. If the mount's step count is not available the chart stays in steps. |
| **Pause / Resume** | Freezes a snapshot of the visible window so you can inspect it. Resume returns to the live view. |
| **Axis switches** | Show or hide either line. This does not affect the mount. |
| **Clear** | Removes the plotted points. If the chart is paused it returns to live. New points appear straight away. |

![Axis Chart paused, showing the download / zoom / pan / reset toolbar that appears only while paused](images/user-guide/axis-chart-paused.png)

**While paused**, a small toolbar appears on the chart with **Download** (saves the visible data as a CSV. SVG or PNG file), **Zoom** (drag across the time range), **Pan** and **Reset zoom**. The paused snapshot is not a permanent record; download it if you want to keep it.

**Connection chip:** if a **Reconnecting** or **Disconnected** chip appears, the chart has lost its link to the server. It says nothing about the mount itself.

Your data window, scale and axis switches are remembered. They are saved in the server's settings folder (`chart.settings.user.json`), so every browser and every device uses the same choices; see [Section 12](#12-settings-files-and-persistence).

---

### 6.5 Pulse Chart

The Pulse Chart shows the guide pulses that a guiding program such as PHD2 sends to the mount. A guide pulse is a short move, in RA or Dec, to correct the guide star's position. The chart lets you see how hard the guider is working, and whether the mount is accepting the corrections.

To open the Pulse Chart, go to **Control** and select **Pulse Chart** in **Mount Info**. the chart opens in its own browser window.

![Pulse Chart with pulse series and chart controls](images/user-guide/pulse-chart.png)

**What you see**

- **RA** (red) and **Dec** (blue) are pulses the mount accepted. **RA rejected** and **Dec rejected** are pulses the mount refused, shown as points.
- Pulses are signed. Positive and negative values are the two correction directions on that axis.
- The chart is empty until the guider sends its first pulse, and pulses are recorded only while the window is open. An empty chart usually means guiding has not started, or the series are switched off.
- Hovering over the points does not show values.

**Why pulses are rejected:** the mount ignores pulses shorter than its **minimum pulse** setting, because they are too small to move it reliably. A few rejections are normal. If most pulses are rejected, check the guider's settings first, then the RA and Dec minimum pulse values in **Tracking & Guiding** (see [Section 8.6](#86-telescope-device-settings)). A typical SkyWatcher minimum is 20 ms.

| Control | Purpose |
| --- | --- |
| **Data window** | How much recent history is shown: 10 seconds, 30 seconds (default), 2, 5, 15 or 30 minutes. Not available while paused. |
| **Units** | **Milliseconds** (default) is the pulse length. **Arc-seconds** is the correction expressed on the sky. **Steps** is the correction in motor steps; if the mount's step count is not available it shows arc-seconds. |
| **Chart type** | How accepted pulses are drawn: **Bars** (default), **Points** or **Line**. Rejected pulses are always points. |
| **RA, RA rejected, Dec, Dec rejected** | Show or hide each series. |
| **Pause / Resume** | Freezes a snapshot of the visible window. Resume returns to the live view. |
| **Clear** | Removes the plotted pulses. It does not leave Pause; use **Resume** to go back to live. |

**While paused**, the chart toolbar appears with **Download** (CSV), **Zoom**, **Pan** and **Reset zoom**, as on the Axis Chart.

**Connection chip:** **Reconnecting** or **Disconnected** means the chart has lost its link to the server, not that guiding has stopped.

The chart shows what the mount was asked to do, not how well the star is tracking. Use your guiding program's own graphs and logs to judge guiding quality. Your selections are saved in the same chart settings file as the Axis Chart.

---

### 6.6 3D Telescope View

The 3D view shows a live model of your mount and telescope that moves as the real mount moves. It is useful for checking at a glance which way the telescope is pointing, which side of the pier it is on, and for demonstrations. It does not need the mount to be tracking.

To open it, go to **Control**, connect the telescope and select **3D View** in **Mount Info**. It opens in its own browser window. The view needs a browser with **WebGL**. If WebGL is not available you see a message instead of the model; turn on hardware acceleration in the browser settings or try another browser.

![3D telescope view with model and toolbar](images/user-guide/telescope-3d-view.png)

**What you see**

- **Top row:** the device number, the current **Axis 1** and **Axis 2** angles in degrees, and four buttons: **Save View**, **Center on Mount**, **Reset Camera** and **Options** (the cog icon).
- **Position header:** RA, Dec, Az, Alt, LHA and LST for the mount.
- **The 3D telescope model on a mount:** a German equatorial, polar (fork) or alt-az mount, depending on the mount's alignment mode. The tilt of a polar or equatorial mount follows the site latitude.

**Moving around the model**

| To | Mouse | Touch |
| --- | --- | --- |
| Turn the model | Drag with the left button | Drag with one finger |
| Zoom | Mouse wheel | Pinch |
| Move sideways (pan) | Drag with the right button | Drag with two fingers |

- **Save View** stores the current camera position.
- **Center on Mount** recentres the camera on the mount and saves the view.
- **Reset Camera** returns to the default camera position and saves the view.
- **Compass heading:** if switched on in **Options**, a small button at the top right shows the compass bearing the camera faces (000° is north). Click it to swing the camera round to face north.

The view and your options are remembered in this browser, separately for each device and mount type.

#### Options

![3D telescope view options](images/user-guide/telescope-3d-options.png)

The **Options** dialog has three groups. Select **Save Settings** to apply your choices; **Cancel** discards them.

**Appearance**

| Field | What it changes |
| --- | --- |
| **Telescope model** | The built-in model: Default, Reflector, Refractor, Schmidt-Cassegrain, Ritchey-Chrétien, Ritchey-Chrétien truss or Dual telescope. Hidden when **Show assembled mount** is on. |
| **Background** | North America Nebula (default), Heart Nebula, Rosette Nebula, Whirlpool Galaxy (M51), Triangulum Galaxy (M33), Star field or None. |
| **Model color** | The colour of the model. Choose any colour. |
| **Show ground grid** | A grid on the ground under the mount. On by default. |
| **Show cardinal directions** | Large N, E, S and W letters around the mount. Off by default. When on, **Cardinal size** can be Small, Medium, Large (default) or Extra large. |
| **Show compass heading** | The clickable camera-bearing button described above. Off by default. |

**Mount composition**

Switch on **Show assembled mount** to build the model from separate parts instead of choosing a ready-made telescope model.

| Field | What it changes |
| --- | --- |
| **Support** | Small, medium or large tripod, or small, medium or large pier. Default: medium tripod. |
| **Mount** | EQ6-R Pro (default), HEQ5 Pro, EQ8-R Pro, AM5, CEM70, CQ350 Pro, EQM-35 Pro, Wave 150i Pro, CEM40 or Fork mount. |
| **Optical tube** | Refractor (default), Reflector, Schmidt-Cassegrain, Ritchey-Chrétien, Ritchey-Chrétien truss, Newtonian or Maksutov-Cassegrain. |
| **Tube size** | 50%, 75%, 100% (default), 125%, 150% or 200%. |

This only changes the picture; it does not change the connected mount. Not every mount can be shown in every alignment mode: German equatorial mounts show all except the fork; polar mode shows only the fork; alt-az mode shows the AM5, Wave 150i Pro and fork. If your choice is not available for the connected mount, the view shows the ready-made model for the chosen tube instead.

**Axis adjustments**

| Field | What it changes |
| --- | --- |
| **RA axis adjustment / Dec axis adjustment** | Turns the model's axis by −90° to +90° in one-degree steps. Use this only if the model does not line up with the real mount. It does not change the mount's real position or alignment. |

**Limitations of the model:** it is a visual aid, not a collision detector. the model assumes the mount started from a known position (home or parked). If the mount was switched on pointing somewhere else, or its reference position is wrong, the model will be wrong too. Always check the physical mount and its surroundings.

---

## 7. Monitoring and Configuration Pages

These pages show you what a mount is doing and how it is configured, and take you to the settings. Mount Status, Monitor and Check Settings are for looking; Mount Configuration shows the current settings, and Settings Explorer is where you change them.

### 7.1 Mount Status

The mount status page displays real-time information for all registered telescope devices. If more than one device is registered, each appears as a separate **tab**. Clicking a tab navigates to `/mount-status/{deviceNumber}` so the view can be bookmarked and linked to.

The page has panels that show pointing coordinates, axis positions, status and mount information. The status panel shows the connection status and how many clients are connected. The mount status slewing, pulse guiding, tracking, limits on, at park and at home are updated in real time. Mount details can include model, firmware, supported capabilities and, for SkyWatcher, controller voltage, power events, Polar LED when available.

![Mount Status page with live telescope telemetry](images/user-guide/mount-status.png)

| Panel or value | How to read it |
| --- | --- |
| **Pointing Coordinates** | RA and Dec locate the target on the celestial sphere; altitude and azimuth describe its direction relative to the local horizon. Local hour angle (LHA) indicates its position relative to the local meridian. Pier side reports the mount's orientation. |
| **Axis Positions** | Actual and application X/Y positions are shown in degrees, with the corresponding axis step counts. These are mount-axis values, not interchangeable with sky coordinates. |
| **Status** | Mount Connected and Active Clients describe the connection; Slewing, Pulse Guiding and Tracking describe activity. Limits On and Limit Warning are separate: an enabled limit is not itself a warning, and a warning does not guarantee that motion will stop. At Park and At Home report the mount state. |
| **Mount information** | Mount type, alignment mode, model, firmware and supported features help identify the connected equipment. A home sensor, PPEC or polar LED is not available on every mount. SkyWatcher voltage and power-event fields appear when applicable; a dash means a voltage reading is unavailable. |
| **Axis Dials** | Realtime readouts of the mount's pointing coordinates: Azimuth and Altitude and Right Ascension and Declination |

Use **Export Settings & Logs** to collect settings and logs for diagnosis; inspect the files for sensitive information, such as location, before sharing. The page subscribes to live state updates and refreshes automatically.

---

### 7.2 Mount Configuration

This page provides a read-only overview of each device's configuration, one tab per device. **Edit in Settings Explorer** opens the device's settings for editing. Use **Export Settings & Logs** to collect settings and logs for diagnosis; inspect the files for sensitive information, such as location, before sharing.

![Mount Configuration page showing a device overview](images/user-guide/mount-configuration.png)

---

### 7.3 Monitor

The page displays recent **Monitor Records** and an expandable **Logging Settings** panel. The last 500 monitor records are displayed in the scrollable window. All monitor records are saved.

![Monitor page showing records and logging controls](images/user-guide/monitor.png)

The scrollable buffer shows recent captured records. The controls have the following functions:

| Button | Action |
| --- | --- |
| Clear (bin icon) | Empties the display buffer (does not affect the log file) |
| Copy to Clipboard | Copies the entire visible buffer as plain text |
| Reload Settings | Re-reads filter settings from disk |
| Write Buffer to File | (Fast Monitor mode only) Flushes the in-memory buffer to a log file |

**Logging Settings**
Expand the logging panel to the adjust monitor log filters. Save changes with the **Save** button. The panel groups its controls into four rows:

- **Device** — Server Device, Telescope, UI and Other filters
- **Category** — subsystem categories such as Driver, Interface, Server, Mount and Alignment
- **Type** — Information, Data, Warning, Error and Debug filters
- **Logging** — Auto-start, Log Monitor, Log Session and Log Charting controls

Use **Quick Set Actions** to select filter categories or clear filters; see [Section 8.5](#85-logging-settings).

---

### 7.4 Check Settings

This page validates the entire settings file and reports any problems found. Results are displayed as:

- **Errors** — settings that are invalid and will prevent correct operation (shown in red)
- **Warnings** — settings that are unusual but not necessarily wrong (shown in amber)

Each issue includes:

- The device number it affects (if device-specific)
- A plain-English description of the problem
- A suggested resolution
- An **Auto-repairable** button if the server can fix it automatically

Use the revalidation button to check again after making changes. The page also shows the settings folder and its JSON files, plus information about automatic repair and manual recovery. Back up your settings before changing or restoring files.

![Check Settings page showing validation and settings file information](images/user-guide/check-settings.png)

---

### 7.5 Settings Explorer

This is the primary settings management page. It organises settings into a tree on the left and displays the selected group on the right. An example group is shown in the screen shot. Use **Export** to download a settings and logs archive; review it for sensitive information before sharing.

![Settings Explorer showing its settings tree and selected editor](images/user-guide/settings-explorer.png)

See [Section 8](#8-settings-explorer-in-depth) for a full description.

---

## 8. Settings Explorer In Depth

### 8.1 Tree Structure

The left tree and right editor have these branches. Expand nodes with their disclosure arrows; selecting a leaf displays its editor. Some top-level sections also have an action card.

```text
Telescope Devices                       [device manager]
  Device number — name
    Mount Configuration; Observatory Configuration; Tracking & Guiding;
    Home and Park; Limits; Voice
    Optics; Performance & Tuning; PPEC; Hand Controller  [Show Hidden]
Observatories                            [site manager]
  Individual named observatories
Logging                                  [combined logging panel; no child leaves]
Server Configuration
  Alpaca Settings; User Interface; Security
```

Selecting **Telescope Devices** shows the device manager: **Add Device**, delete on each device row, and **Apply Changes** when registration changes are pending. Apply Changes asks for confirmation and reloads all registrations; connected clients may be disconnected. Expand a device to edit its leaves. Select **Observatories** for the site list, or an individual site to edit it. Select **Logging** for the combined editor. **Server Configuration** is expanded to select its three leaves.

| Control | Action |
| --- | --- |
| **Expand All / Collapse All** | Open or close tree branches. |
| **Search** | Filter nodes by their displayed label or description; clear the search to restore the full tree. |
| **Show Hidden** | Reveal the four advanced device leaves above and additional advanced fields in some editors, GPS and Logging. |
| **Export** | Create a settings and logs archive; inspect it for sensitive information before sharing. |

Each tree node has a hover description. Settings Explorer can also open a device editor directly with `?device=N&group=GroupName` query parameters; for example, `/settings-explorer?device=0&group=Tracking%20%26%20Guiding` selects the Tracking & Guiding leaf for device 0 when it exists.

### 8.2 Dirty-State Tracking and Saving

Ordinary editor changes use a **working copy**. A dirty indicator and enabled **Save / Reset** show pending changes. Save writes the relevant backing settings object, not just the visible field: server configuration, all observatories, logging, or the selected device. Reset restores that object's last saved copy; it is not a factory reset. Selecting another node while the current node is dirty asks whether to discard the changes.

Some actions are exceptions: browser appearance and regional preferences apply independently, and **Copy to all devices** immediately saves affected device files after confirmation. Device add/delete also have their own dialogs and registration workflow. Do not rely on the current editor's Reset to undo those actions.

Saving a changed mount type, serial port, baud rate or alignment mode on a running mount can replace the device; connected clients are warned and must reconnect. Review physical position and settings before reconnecting. Some server changes, including port, require a server restart.

### 8.3 Observatory Settings

Select **Observatories** for the site list. **Add Observatory** opens a dialog with a unique name, latitude, longitude, elevation and UTC offset. Delete requires confirmation and the last site cannot be deleted. Add/delete changes are working-copy changes until saved; select a named site in the tree to edit it.

| Site field | Meaning |
| --- | --- |
| **Name** | A non-empty name unique among sites. |
| **Latitude / Longitude** | Decimal degrees, −90 to +90 and −180 to +180 respectively; north and east are positive. |
| **Elevation** | Metres above sea level, −500 to 9000. |
| **UTC Offset** | Hours relative to UTC, −14 to +14; for example, `1` means UTC+1. |
| **GPS / Cartes du Ciel** | Location-source connection settings and dialogs, described below. |

**Copy to all devices** asks for confirmation and immediately saves latitude, longitude, elevation, GPS port and GPS baud rate to every device. It is a copy, not a live link; later edits to the site do not propagate automatically. It does not copy UTC offset or every advanced GPS/CdC setting. This saves the complete device working copies, including any other pending device edits; review those before confirming.

#### GPS and Cartes du Ciel location sources

Both an observatory leaf and a telescope's **Observatory Configuration** provide these panels. GPS offers detected serial ports (or a text field for a port when none are detected) and baud rates **4800, 9600, 19200, 38400, 57600** and **115200**. **Show Hidden** reveals parity (**None, Odd, Even, Mark, Space**), stop bits (**None, One, OnePointFive, Two**), data bits (**5–8**), handshake (**None, XOnXOff, RequestToSend, RequestToSendXOnXOff**) and a timeout of **1–30 seconds**. Match these settings to the receiver rather than changing them experimentally. **Connect** reads a fix; the dialog displays NMEA type, latitude, longitude, altitude, GPS UTC, PC UTC and their difference when available. **Apply** copies the received location into the current working editor; **Cancel/Close** does not. Review the fix and save the editor. The time comparison does not set the computer clock.

For **Cartes du Ciel**, enter its server address and port and open **Connect**. With CdC running, **Fetch** displays its latitude, longitude and altitude beside the local values. The left arrow sends the local location to CdC immediately; the right arrow copies the CdC location to the current editor and closes the dialog. Save the editor to retain a copied-in location; Cancel cannot undo a location already sent to CdC.

### 8.4 Server Configuration

#### Alpaca Settings

| Field | Purpose |
| --- | --- |
| **Server Name / Server Port** | Discovery name and listening TCP port (1–65535). Restart the server after changing the port. |
| **Allow Remote Access** | Bind for remote network access; otherwise use localhost. The address panel shows available addresses or localhost. |
| **Local Respond Only to Localhost** | Restrict responses to localhost-sourced discovery to the loopback adapter. |
| **Allow Alpaca Discovery** | Advertise via Alpaca UDP discovery. |
| **Run in Strict Alpaca Mode** | Reject non-compliant Alpaca requests. |
| **Prevent Remote Disconnects** | Prevent remote clients from disconnecting devices. |
| **Enable Swagger UI** | Expose the OpenAPI interface at `/swagger`. |

#### User Interface and Security

**User Interface** contains the server's default zoom for browsers without their own zoom, **Auto-start Browser**, and the browser-specific display controls: appearance, theme colour, Red Light brightness, zoom, display language and regional format. Browser preferences apply separately from the server working-copy Save; changing language or regional format navigates to apply the choice. See [Display Preferences](#53-display-preferences).

**Security** contains **Enable Authentication**, **User Name**, **Password** and **Repeat Password**. The credential inputs are disabled until authentication is enabled. Enter matching non-empty passwords, save, and verify access before relying on the setting. Editing the password fields to mismatching or empty values clears the working stored password; do not save until both match. HTTP Basic authentication is not transport encryption; restrict network exposure and use appropriate network protection. Do not share credentials or unreviewed exports.

### 8.5 Logging Settings

Select **Logging** to open one combined panel; Device, Category, Type and Logging are rows in that panel, not separate tree leaves.

| Row | Controls |
| --- | --- |
| **Device** | Server Device, Telescope, UI and Other filters. |
| **Category** | Driver, Interface, Server, Mount and Alignment filters. |
| **Type** | Information, Data, Warning, Error and Debug filters. |
| **Logging** | Auto-start, Log Monitor, Log Session and Log Charting. Auto-start must be on for log files to be written. |
| **Hidden** | **Fast Monitor** uses a 1,000-record ring buffer; it and Log Monitor are mutually exclusive. **Log Path** overrides the default directory when supplied. |

**Quick Set Actions** provides All Devices, All Categories, All Types and Clear All. Check the resulting boxes before saving. **Save** writes the logging working copy; **Reset** restores the last saved copy. Use the Monitor page to view records and, in Fast Monitor mode, write the buffer to a file. More filters and trace logging can increase volume and may reveal sensitive information.

### 8.6 Telescope Device Settings

Each device has the following leaf groups. Groups marked *(hidden by default)* are only shown when the **Show Hidden** toggle is on.

| Group | Description |
| --- | --- |
| **Mount Configuration** | Device name, enabled flag, mount type, alignment mode, polar primary side, coordinate type, serial port, baud rate, backlash, encoders, custom gearing |
| **Observatory Configuration** | Per-device latitude, longitude, elevation, UTC offset, environmental inputs, GPS |
| **Tracking & Guiding** | Sidereal/lunar/solar/king tracking rates, RA offset, pulse guiding parameters, ST4 guide rate |
| **Home and Park** | Home axis positions (X/Y), auto-home positions, named park positions, active park selection |
| **Limits** | Hardware axis limits, tracking-limit actions, horizon GOTO limit and sync limits; GEM-specific flip and horizon tracking settings |
| **Voice** | Announcements, browser voice and volume |
| **Optics** *(hidden)* | Aperture diameter, aperture area, focal length and eyepiece field of view |
| **Performance & Tuning** *(hidden)* | Display refresh interval, GOTO precision, trace logging |
| **PPEC** *(hidden)* | PPEC enable setting |
| **Hand Controller** *(hidden)* | HC speed, mode, flip behaviour, anti-backlash |

![Example telescope limits settings](images/user-guide/settings-limits.png)

#### Understanding the device editors

| Editor | What to check |
| --- | --- |
| **Mount Configuration** | Identity and geometry determine the device and coordinate mode. For SkyWatcher, select the correct serial port and baud rate. Hardware options include maximum slew rate, backlash, encoder and advanced-command settings; capabilities depend on the controller. Custom gearing is for known non-standard gearing, not routine tuning. |
| **Observatory Configuration** | Latitude, longitude and elevation belong to this device. Copying an observatory copies values rather than creating a live link. The editor also has environmental/refraction, GPS and Cartes du Ciel connection panels; temperature is limited to **−50 to +60 °C**. Check the relevant connection and review any received coordinates before applying them. |
| **Tracking & Guiding** | Select Sidereal for stars, Lunar for the Moon, Solar for the Sun or King when appropriate. Rate values are editable; avoid changing them without a specific reason. Track After Unpark controls whether tracking resumes after unparking. RA and Dec minimum pulse durations are **5–50 ms**; RA and Dec guide-rate percentages are **0–100% in 10% steps**. The hand-controller pulse table has a duration, interval and rate for each of its eight speed steps. |
| **Home and Park** | The home and AutoHome axis values are displayed separately from the named park positions. The panel shows the active park name and the Track After Unpark option. Use the Control page's park manager to capture or update a position from the connected mount. |
| **Limits** | Hardware limits specify axis travel values. Limits On enables the configured limit behaviour; the GEM flip angle and additional tracking allowance, horizon tracking threshold and horizon Go To limit have different purposes. Choose warning only, stop tracking or park as applicable, and select the park position when using a park action. Sync limits restrict sync operations independently. |
| **Optics** | Aperture and focal-length values describe the attached optics; enter actual equipment values rather than using them as motion controls. |
| **Performance & Tuning** | Display refresh interval, Go To precision and trace logging are diagnostic or advanced settings. Change them deliberately, as shorter intervals and extra logging can increase workload. |
| **PPEC** | The editor exposes a PPEC enable setting. PPEC is mount-dependent correction for repeatable drive error; check support on Status and the mount's own documentation. The legacy desktop manual's training controls should not be assumed to exist here. |
| **Voice** | Enable announcements, select a browser voice and set volume. |
| **Hand Controller** | Configure speed, mode, direction reversals, anti-backlash, direction keys during Go To and one-click operation. The Control page provides the operating controls. |

#### Mount Configuration fields

Expand **Device Information** for Enabled, device name and description, driver type (Simulator or SkyWatcher), alignment (GEM, Polar or Alt-Az), Polar primary side when applicable, and equatorial coordinate type (Other, Topocentric, J2000, J2050 or B1950). Choose the geometry and coordinate system to match the mount and clients.

**Serial Connection** contains the COM port and baud rate; the baud choices are **9600, 19200, 38400, 57600, 115200** and **230400**. Show Hidden adds data bits (5–8), handshake, read timeout (ms), DTR and RTS. Match the physical connection. **Mount Hardware** contains advanced commands, encoders, maximum slew rate (degrees/second), RA and Dec backlash (motor steps), polar LED brightness (0–255) and full motor current. Availability depends on the hardware. Backlash compensates mechanical play; avoid stacking compensation blindly with the guiding application.

The **Custom Gearing** panel is available within Mount Configuration; it is not one of the Show Hidden tree leaves. Its checkbox enables separate RA and Dec values for steps per revolution, worm teeth and tracking offset. The fields are disabled until enabled. Use measured, correct values only for modified gearing: incorrect gearing can produce unexpected motion. The legacy [GS Server manual](https://greenswamp.org/manual/main-window) explains the underlying concepts, but its desktop controls and defaults are not necessarily those of this server.

#### Observatory Configuration fields

**Location** has a saved-observatory selector and copy button, latitude, longitude and elevation; UTC offset appears with Show Hidden. Copying a site copies latitude, longitude, elevation, GPS and CdC connection values into the device working copy, but not UTC offset; it is not a continuing link. Save the device editor. **Environmental** contains refraction correction and temperature in °C. **GPS** and **Cartes du Ciel** have their own connection settings and dialogs as described in [Section 8.3](#83-observatory-settings).

#### Tracking & Guiding fields

**Tracking** has Track After Unpark, the Sidereal/Lunar/Solar/King selection and editable rates in arcseconds per second. Show Hidden adds RA tracking offset in steps and Alt-Az update interval in milliseconds. Use the relevant rate and avoid changing numerical values without understanding the mount and client.

**Pulse Guiding** contains separate minimum RA and Dec pulse durations (5–50 ms), Dec Pulse → GoTo, Alternating PPEC, ST4 guide-rate divisor, and RA/Dec guiding rates (0–100% of sidereal). Rejected pulse corrections can be inspected on the Pulse Chart; coordinate changes with the guiding software rather than changing thresholds blindly. Alternating PPEC and Dec Pulse → GoTo are advanced, mount-dependent choices.

**HC Pulse Guides** defines eight hand-controller speed rows. For each, enter Duration and Interval in milliseconds (minimum 1) and Rate (minimum 0.001, capped by maximum slew rate), then Save the device editor. These values govern the hand controller's Pulse mode, not the external guiding client's calibration. The Control page also has a pulse settings dialog; see [Mount Control](#63-control).

#### Home, limits and safety

**Home and Park → Home** displays the Home and AutoHome X/Y axis values. **Park** displays named park positions and their axes, and provides an active-park name and Track After Unpark checkbox. Create or update named positions from the connected mount using the Control page's park manager.

**Limits → Hardware Limit Values** provides upper/lower Dec/Alt and RA/Az limits in degrees. **Tracking-Limit Actions** provides Limits On; the horizon Go To limit; and, for GEM, flip angle, tracking allowance after flip angle and horizon tracking limit. The primary trigger action is GEM meridian or hardware-limit tracking according to alignment. Choose Warning Only, Stop Tracking or Park, and select the primary park destination for Park. GEM also has a separate horizon trigger action and park destination. **Sync Limits** contains enable, maximum sync angle (0–60°) and No Sync Past Meridian.

Review limits for your own mount and cables; the values in the illustration are not recommended settings for every installation. Hardware slew limits and tracking actions serve different purposes; warning-only is not an automatic stop. A park action requires a safe, reachable destination. Test settings while supervising the equipment.

#### Voice and advanced leaves

- **Voice:** enable announcements, select a browser-provided voice (or clear it for the default), refresh the voice list and set volume from 0 to 100. Available voices depend on the browser and language.
- **Optics:** aperture diameter and focal length in metres, effective aperture area in square metres, and **Eyepiece FS** (eyepiece field of view) in arcminutes. Enter the actual optical configuration; these fields do not move the mount.
- **Performance & Tuning:** display check interval in milliseconds (minimum 100), Go To precision in arcseconds and per-device trace logging. Tune deliberately; a shorter refresh interval or extra logging can increase workload.
- **PPEC:** enable PPEC only where supported. It compensates for repeatable drive error; this leaf does not provide the legacy desktop training controls. The legacy [PPEC explanation](https://greenswamp.org/manual/ppec) describes training and playback on the desktop application; do not infer that the Alpaca Server UI exposes those controls. Consult the mount documentation.
- **Hand Controller:** HC speed and mode, RA/Dec anti-backlash, E/W and N/S reversal, Disable Keys on GoTo and One Click Start. These are device settings; use the Control page for operation and its cog for the **Axis Settings** and **Pulse Guide Rates** tabs.

### 8.7 Removing a Device

1. Open **Settings Explorer** and select **Telescope Devices**.
2. Find the device in the list and click the **Delete** (bin) icon on the right.
3. Confirm in the dialog. The device and all its settings are permanently removed.

> **Note:** Removing a device while an ASCOM client is connected to it will cause that client
> to receive a disconnect error. Disconnect clients before removing a device.

### 8.8 Device Settings Groups

After adding a device, configure it fully before connecting a client. At minimum:

1. **Mount Configuration** — Set the Mount Type (`SkyWatcher` or `Simulator`), Alignment Mode,
   and for SkyWatcher devices, the serial Port and Baud Rate.
2. **Observatory Configuration** — Set your site latitude, longitude and elevation so coordinate
   transforms are accurate.
3. **Limits** — Review hardware axis limits, tracking actions and any GEM-specific flip and horizon limits for your mount.

---

## 9. Mount Type Configuration Detail

### 9.1 German Equatorial Mount (GEM)

Select **Alignment Mode: German Equatorial (GEM)** in Mount Configuration.

A GEM can point to the same region of sky from either side of the pier. A meridian flip changes its orientation to help maintain clearance as the sky moves.

In **Limits**, review the GEM flip angle, tracking limit after the flip angle, horizon limits and the selected actions. The available action can be warning only, stop tracking or park; do not assume the mount will stop unless the selected configuration calls for it. Configure a safe park position before choosing a park action. Coordinate flip timing with your automation client, and supervise and test it on the actual equipment.

The flip angle is expressed in degrees around the meridian, while the tracking allowance is an additional angular amount past that angle. As a rough planning aid, one degree corresponds to about four minutes of sidereal motion; this is not a clearance guarantee. Flip behaviour also depends on the mount's pointing and the client command. The legacy [flip explanation](https://greenswamp.org/manual/flips) provides background, but its suggested desktop settings are not universal settings for this application or your equipment.

The Status page reports the current pier side alongside RA/Dec. Sync restrictions, including **No Sync Past Meridian**, are also available in Limits.

### 9.2 Polar / Fork Equatorial Mount

Select **Alignment Mode: Polar / Fork** in Mount Configuration.

A polar or fork mount has equatorial axes, but its mechanical travel depends on the mount and installation. The **Polar Primary Side** setting (Left or Right) determines the default orientation. Review axis limits and cable clearance for your particular equipment; do not assume the axes can rotate freely.

Review the hardware axis limits and their configured action in **Limits** for your polar mount.

### 9.3 Alt-Azimuth Mount

Select **Alignment Mode: Alt-Az** in Mount Configuration.

Alt-Az mounts use azimuth and altitude axes. Tracking a celestial target requires movement of both axes; the field can rotate during imaging without a field de-rotator. Review hardware limits, the horizon GOTO limit and the selected limit action for the actual mount. Pay particular attention to azimuth cable wrap and altitude clearance. GEM-specific flip-angle controls are not shown for Alt-Az devices.

---

## 10. SkyWatcher Driver Configuration

To connect a physical SkyWatcher mount:

1. Connect the mount to the PC via a serial or USB-to-serial cable.
2. Note the COM port number assigned by Windows (e.g. `COM3`).
3. In Settings Explorer, navigate to the device's **Mount Configuration**.
4. Set **Mount Type** to `SkyWatcher`.
5. Set **Port** to the COM port (e.g. `COM3`).
6. Set **Baud Rate**. The available choices are **9600, 19200, 38400, 57600, 115200** and **230400**; use the rate required by your mount and connection. The legacy [GS Server manual](https://greenswamp.org/manual/main-window) describes older hardware defaults, which are not a substitute for checking the current device documentation.
7. Leave other serial settings (Data Bits, Handshake, DTR/RTS) at their defaults unless you
   have a specific reason to change them.
8. Save and connect from your ASCOM client.

**Hardware settings** (Mount Hardware panel within Mount Configuration):

| Setting | Notes |
| --- | --- |
| Allow Advanced Commands | Enables extended SkyWatcher command set for additional features |
| Encoders Enabled | Activates absolute encoder feedback if your mount supports it |
| Max Slew Rate (°/s) | Cap on the maximum slew speed sent to the hardware |
| RA / Dec Backlash (steps) | Compensation steps applied when reversing direction |

**Custom Gearing** (within Mount Configuration):
For modified or non-standard gearing ratios — step counts per revolution and worm-wheel tooth counts for both axes. Leave at defaults for standard SkyWatcher mounts. The panel is available without Show Hidden; its input fields remain disabled until Custom Gearing is enabled.

---

## 11. Simulator Mode

The simulator is activated by setting **Mount Type** to `Simulator` in Mount Configuration (no serial port is required). It is available for all three alignment modes.

**What the simulator does:**

- Responds to all standard Alpaca Telescope commands (slew, track, park, unpark, pulse guide,
  sync, abort, etc.)
- Simulates realistic motion — a slew takes time proportional to the angular distance
- Tracks at sidereal rate while tracking is enabled
- Respects configured limits (axis limits, hour angle limit, horizontal axis limit)
- Reports realistic position coordinates based on the observatory location

**Typical uses:**

| Use case | How |
| --- | --- |
| Testing a new planetarium or automation script | Create a simulator device and point the script at it |
| Learning the settings explorer | Explore and change settings without risk to hardware |
| Developing or debugging this application | All UI features work identically with a simulator device |
| Running multiple virtual devices | Add several simulator devices with different alignment modes |

The default configuration ships with one Simulator (GEM) device (Device 0) so the application is
immediately functional without any hardware or configuration change.

---

## 12. Settings Files and Persistence

Settings are stored in several JSON files in a versioned folder. For an interactive Windows user the default folder is `%AppData%\GreenSwampAlpaca\{version}\`; services and overrides use different roots. **Check Settings** shows the active folder. See [Appendix B](#appendix-b--file-and-directory-locations) for the file names and other run modes.

Changes in Settings Explorer require **Save**; other actions, such as creating a device or changing chart display options, save as part of their own workflow. Some display preferences are stored in the browser rather than the server's settings folder.

For a backup, stop the server and copy the entire active versioned folder to a safe location. The **Export** button also downloads an archive of settings and logs; treat the archive as sensitive and verify its contents before sharing or relying on it for recovery.

---

## 13. ASCOM Client Compatibility

The server reports ASCOM Telescope interface version 4. It has been designed for use with Alpaca-compatible clients, including:

- **Cartes du Ciel (Skychart)**
- **Sequence Generator Pro (SGP)**
- **N.I.N.A.**
- **Voyager**
- **TheSkyX** (via Alpaca bridge)
- **Any application using the ASCOM Platform 6.6+ Alpaca chooser**

Legacy clients that use the ASCOM COM telescope driver continue to work if they are configured
to connect via the Alpaca Chooser in the ASCOM Platform.

**Legacy setup URL redirect:** Some ASCOM clients open the setup page via the URL
`/setup/v1/Telescope/{N}/setup`. The server redirects this URL to
`/mount-configuration/{N}`, the device configuration overview.

---

## 14. Troubleshooting

### The browser does not open automatically on startup

Check the browser auto-start option under **Settings Explorer** → **Server Configuration** → **User Interface**, or navigate manually to `http://localhost:31416`.

### An ASCOM client cannot find the server via discovery

- Ensure discovery is enabled under **Settings Explorer** → **Server Configuration** → **Alpaca Settings**.
- If the client is on the same machine, ensure **Allow Remote Access** is off (localhost only)
  or on (all interfaces) as appropriate.
- Check that no firewall is blocking UDP port 32227 (Alpaca discovery) or TCP port 31416.

### A SkyWatcher mount does not connect

- Verify the COM port in Device Manager matches the value in Mount Configuration.
- Try baud rate 9600 first; some newer mounts and hand controllers use 115200.
- Check that no other application (e.g. EQMod, Cartes du Ciel direct serial) is holding the
  COM port open.
- Enable the **Monitor** page and set Driver and Mount category filters on to see detailed
  serial communication messages.

### Settings appear to have been reset or lost

- Open **Check Settings** and revalidate. Read the reported issue and suggested resolution.
- Check the settings folder shown on that page; its location depends on how the server runs.
- Back up the current folder before attempting recovery. Restore a known-good versioned folder if necessary, with the server stopped.

### The Status page shows stale or zero position data

- The mount must be **connected** (Mount Connected = Yes on the Status page).
- For SkyWatcher devices, confirm the serial connection settings are correct.
- Check the Monitor page for error messages from the mount driver.

### A setting change has no effect

- Confirm you clicked **Save** after making the change. Unsaved changes are shown with an amber
  dot on the tree node.
- Some server settings (e.g. port number) require a server restart to take effect.

### A chart or 3D window does not open

1. On **Control**, select the telescope and connect the UI client. The launch buttons in the **Mount Info** panel are disabled while it is disconnected.
2. If the browser blocks the window, allow pop-ups for the server's address and try again.
3. The device-specific URLs are `/charts/radec/{deviceNumber}`, `/charts/pulse/{deviceNumber}` and `/telescope-view/{deviceNumber}`.

### A chart is empty or disconnected

- Confirm that the telescope and chart are connected and that the required series are enabled.
- The Pulse Chart needs guiding pulses; a connected mount alone does not produce them. Resume live display if the chart is paused.
- If a reconnecting or disconnected indicator persists, check the server and browser network connection.

### The 3D model is missing or looks wrong

- Confirm the correct telescope and alignment mode are selected and that the mount's reported reference position is correct.
- Use **Reset Camera** or **Center on Mount**, and review the model and axis adjustments in **Options**.
- Check the browser's graphics support and reload the view if the model fails to render. Do not use an uncertain model position to judge physical clearance.

---

## Appendix A — Glossary

This glossary explains the astronomy and telescope terms used in this guide. More terms will be added as the guide grows.

### A.1 Terms

**Alignment mode** — The type of mount geometry a device uses: German equatorial (`GermanPolar`), polar or fork equatorial (`Polar`) or alt-azimuth (`AltAz`). See [A.2 Mount types](#a2-mount-types).

**Alpaca** — See *ASCOM Alpaca*.

**Altitude (Alt)** — How high an object is above the horizon, in degrees. The horizon is 0° and the point directly overhead (the zenith) is 90°.

**Anti-backlash** — See *Backlash*.

**ASCOM** — Astronomy Common Object Model: the industry standard that lets astronomy software and equipment such as mounts, cameras and domes work together.

**ASCOM Alpaca** — The network version of ASCOM. Software and equipment talk to each other using ordinary web (HTTP) connections, so they can be on different computers and different operating systems. The server also supports Alpaca discovery, which lets client software find it on the network automatically.

**AutoHome** — A search in which the mount moves each axis in small steps until it finds its home sensor. It recovers a known position after, for example, a power loss. Only mounts with home sensors can use it.

**Azimuth (Az)** — The compass direction of an object along the horizon, in degrees: north is 0°, east is 90°, south is 180° and west is 270°.

**Backlash** — The small amount of free play in a mount's gears. When an axis reverses direction, the motor turns a little before the telescope starts to move. Backlash compensation adds a few motor steps to take up that slack. Guiding software may also compensate, so avoid stacking both without care.

**Celestial pole** — The point in the sky around which the stars appear to turn. An equatorial mount's right ascension axis is aligned with it.

**Client** — Any program that connects to the server to control a mount, such as a planetarium, imaging or automation application. Several clients can connect to the same device at once.

**Custom gearing** — A setting for mounts whose gears have been replaced or changed. You enter the total motor steps for one turn of each axis and the number of teeth on each worm gear, and the server uses them instead of the mount's standard values. Leave it off unless you have changed the gearing. See *Steps per revolution* and *Worm steps per revolution*.

**Declination (Dec)** — How far an object is north or south of the celestial equator, in degrees. It is the sky's equivalent of latitude: +90° at the north celestial pole and −90° at the south.

**Device number** — The whole number (0, 1, 2, …) that identifies each telescope on the server. Clients use it to choose which mount to control.

**Frequency (timer frequency)** — The speed of the clock inside the mount's motor controller, shown for each axis on the Mount Status page. The server uses it to turn a wanted speed into the step timing the controller needs. It is reported by the controller and is for diagnosis only; you do not set it.

**Guide pulse (pulse guiding)** — A very short movement command sent by guiding software to correct small tracking errors. It is measured in milliseconds and sent to the right ascension or declination axis.

**Hand controller** — The on-screen direction buttons (and optional gamepad) used to move the mount by hand.

**Home** — A known reference position of the mount, used as a starting point when the mount is not sure where it is pointing. On a German equatorial mount it is counterweight down with the declination axis pointing at the celestial pole. On a polar mount it is azimuth pointing south (north in the southern hemisphere) with the tube 5° above horizontal. On an alt-az mount it is azimuth pointing north with the tube horizontal. Home is not the same as a park position, even if the coordinates match.

**Horizon limit** — The lowest altitude the mount is allowed to track or Go To. The server can stop tracking, park, or do nothing when it is reached.

**Hour angle (LHA)** — How far an object is east or west of the local meridian, measured as a time or angle. The local hour angle (LHA) is shown on the status pages.

**Local sidereal time (LST)** — The right ascension that is crossing the local meridian right now. It is the sky's clock for your location.

**Meridian** — The imaginary line in the sky running from north to south through the point directly overhead. Objects are highest in the sky when they cross it.

**Meridian flip** — On a German equatorial mount, swinging the telescope from one side of the pier to the other as an object crosses the meridian. This keeps the counterweight below the telescope and avoids collisions with the pier.

**One Click Start** — A hand controller option: click a direction once to start moving and click again to stop, instead of holding the button.

**Park** — A chosen position in which the mount is stopped and stored safely. A mount can have several named park positions.

**PEC / PPEC** — Periodic error correction. A mount's gearing has small repeating errors. PEC (or PPEC, its programmable form) records and corrects them on mounts that support it. Check the mount's own documentation before changing these settings.

**Pier side** — Which side of the pier a German equatorial mount's telescope is on (east or west). A meridian flip changes it.

**ReSync** — Telling the mount that it is at Home or at a named park position, without moving it. Unlike *Sync*, it uses a reference position rather than sky coordinates.

**Right ascension (RA)** — How far east an object is along the celestial equator from a fixed reference point, measured in hours (0–24). It is the sky's equivalent of longitude. RA and Dec together locate an object on the sky.

**Sidereal rate** — The speed at which the stars appear to move across the sky, one turn in about 23 hours 56 minutes. A mount tracks at this rate to keep a star fixed in the telescope's view.

**Slew** — A fast movement of the mount to a new position, for example when you use Go To.

**Steps per arc-second** — How many motor steps move an axis by one arc-second of sky. It is the steps per revolution divided by 360 and then by 3,600, and is shown for RA and Dec on the Mount Status page. A larger number means finer movement.

**Steps per revolution** — The number of motor steps needed to turn an axis once through 360°. It depends on the motor, gearbox and gears, and is reported by the controller for each axis (RA and Dec). The charts use it to convert steps into degrees and arc-seconds. See *Worm steps per revolution*.

**Sync** — Telling the mount that it is currently pointing at a given position so that it corrects its idea of where it is.

**Tracking** — Moving the mount continuously to follow an object as the sky turns.

**Tracking limit** — How far past the meridian a mount may keep tracking before the server stops it, parks it or does nothing.

**Worm steps per revolution** — The number of motor steps needed to turn an axis's worm screw once. Dividing the axis's steps per revolution by this number gives the number of teeth on the worm wheel. It is reported for each axis on the Mount Status page and is also used with *Custom gearing*.

**Zenith** — The point in the sky directly overhead (altitude 90°).

### A.2 Mount types

The server supports three types of mount, called alignment modes. The mount type determines how the server tracks an object in the sky and how it converts coordinates.

| Alignment Mode | Typical Hardware | Notes |
| --- | --- | --- |
| **GermanPolar** (GEM) | German Equatorial mounts (e.g. EQ5, EQ6, AZ-EQ) | RA and Dec axes; meridian flip required; pier-side awareness; hour angle limit |
| **Polar** | Fork or dual-axis equatorial mounts (e.g. modified EQ8) | RA and Dec axes; no meridian flip; polar primary telescope side selectable |
| **AltAz** | Dobsonian, single-arm, computerised alt-az (e.g. AZ-GTi) | Altitude and azimuth axes; horizontal tracking limit; no pier-side concept |

GSS supports three types of mount:

- German Equatorial
- Polar Equatorial
- Altitude Azimuth

Mount Types screenshot
**German Equatorial** – The German equatorial mount, often called a “GEM”, for short, has a T-shape, where the lower bar is the right ascension axis and the upper bar is the declination axis. The right ascension axis is aligned with the celestial pole. Celestial objects are tracked by rotating this axis at the sidereal rate.

The counterweight balances the telescope, reducing flex in the mount and allowing low power motors to be used.

A German equatorial mount has two possible orientations for each point on the celestial sphere. A meridian flip swaps between the two orientations, pier East and pier West, ensuring that the counterweight is below the telescope and preventing collisions with the pier.

Mount Types screenshot
**Polar Equatorial** – The Polar equatorial mount, in a dual telescope or fork configuration can allow arbitrary rotation around both the right ascension and declination axis. The right ascension axis is aligned with the celestial pole. Celestial objects are tracked by rotating this axis at the sidereal rate.

There is no counterweight for a polar equatorial mount. Dual telescopes balance each other, and a canted pier means that collisions are avoided. A single telescope is automatically balanced when mounted centrally in a fork which also allows free movement.

A Polar equatorial mount has two possible orientations for each point on the celestial sphere. Hardware and cable wrap constraints may prevent slewing to both orientations. Hardware limits, in certain cases, may make some celestial coordinates unreachable in either orientation. A polar flip swaps between the two orientations, normal and through pole.

The schematic above shows the celestial sphere with the celestial pole in the lower half. Lines of constant right ascension radiate out from the celestial pole and lines of constant declination approximate to circles around the celestial pole. For an example hardware limited polar mount the red line defines the reachable parts of the celestial sphere.

Points 1, 2, 3 and 10 are only reachable using “normal” declination values. Points 4 and 9 are reachable using “normal” and “through pole” declination values. Polar flip will work for points 4 and 9. Points 5, 6 and 8 are only reachable using “through pole” declination values. Point 6 is unreachable.

Mount Types screenshot
**Altitude Azimuth** – The altitude azimuth (AltAz) mount is a simple two-axis mount for supporting and rotating a telescope about two perpendicular axes: one vertical and the other horizontal. Celestial objects can only be tracked by simultaneously rotating both axes.

A celestial object’s right ascension and declination map to a unique azimuth and altitude for a given observatory location and time.

An Alt Az mount could move to the object’s azimuth and altitude by rotating clockwise or counterclockwise from the starting position. However, cable wrap constraints may not allow one of the rotation directions.

Most Alt Az mounts allow some azimuth movement in excess of 180 degrees from the zero position, usually North. Thus, there will be a range of azimuth positions around the South that can be reached in two ways.

An Alt Az flip will swap between these positions.

---

## Appendix B — File and Directory Locations

This appendix describes the principal application, configuration and log locations. Actual paths depend on installation, service mode and overrides.

---

### B.1 Application Binaries

The executable, supporting assemblies, and static web assets that make up the server itself.

#### Windows (MSI installer)

```windows
C:\Program Files\GreenSwamp\Alpaca Server\
  GreenSwamp.Alpaca.Server.exe          ← main executable
  *.dll                                  ← runtime assemblies
  appsettings.json                       ← built-in default settings (read-only)
  wwwroot\                               ← Blazor static web assets
```

The installer registers a Windows Service named **GreenSwampAlpacaServer** pointing at
`GreenSwamp.Alpaca.Server.exe` in the directory above.

#### Linux (.deb package)

```bash

/opt/greenswamp/alpaca-server/
  GreenSwamp.Alpaca.Server               ← main executable (chmod +x)
  *.dll                                  ← runtime assemblies
  appsettings.json                       ← built-in default settings (read-only)
  wwwroot/                               ← Blazor static web assets
```

The package installs a systemd unit at `/lib/systemd/system/greenswamp-alpaca.service`.
The service runs as the dedicated system account **greenswamp**.

---

### B.2 User Configuration Files

The server places settings in a version subfolder under its settings root. **Check Settings** displays the active folder. Typical files include:

| File | Contents |
| --- | --- |
| `appsettings.server.user.json` | Server network, authentication and UI defaults |
| `devices.alpaca.user.json` | Registered Alpaca device metadata |
| `device-00.settings.json`, `device-01.settings.json`, … | Settings for each numbered telescope |
| `observatory.settings.json` | Observatory settings |
| `monitor.settings.user.json` | Monitor and logging settings |
| `chart.settings.user.json` | Chart display settings |
| `modelsets.settings.json`, `carousel.settings.json` | Model-set and carousel settings |

Default roots, before the version subfolder is appended:

| Run mode | Settings root |
| --- | --- |
| Windows interactive | `%AppData%\GreenSwampAlpaca` |
| Windows service | `%PUBLIC%\Documents\GreenSwampServer` |
| Linux interactive | `~/.config/GreenSwampAlpaca` |
| Linux systemd service | `STATE_DIRECTORY`, typically `/var/lib/greenswamp-alpaca`; otherwise the service user's `GreenSwampServer` folder or `/var/lib/greenswamp-alpaca` |

`--service-settings-path=<path>` takes precedence over `GREENSWAMP_SETTINGS_PATH`; either overrides the default root. A version subfolder is still used. Service and override logs are placed in a `Logs` subfolder of the root, not the version folder. Browser display and 3D-view preferences are not included in the server settings folder.

---

### B.3 Log and Monitor Files

Log files record session activity, errors and mount communication according to the monitor settings. Review logs and exported archives for sensitive information before sharing them.

| Run mode | Default log folder |
| --- | --- |
| Windows interactive | `Documents\GreenSwamp\AlpacaServer` under the current user |
| Linux interactive | `~/GreenSwamp/AlpacaServer` |
| Service or settings-root override | `Logs` under the active settings root |

The Linux systemd unit also sends standard output and errors to the journal. The actual configured log path and logging options may differ; check **Monitor** or **Settings Explorer** → **Logging**.

---

*Green Swamp Alpaca Server — User Guide — 2026-11-29 17:03*
