<!-- greenswamp-installation:start -->
## Installation

Updated: 2026-11-28 20:35

### Choose and download the package

Download the package for your computer from **Assets** below. The packages are self-contained, so you do not need to install .NET. Choose the one that matches your platform and processor:

| Your computer | Package | How to tell which one you need |
| --- | --- | --- |
| Windows | MSI installer: x64 or x86 | Open **Settings → System → About** and read **System type**. Most modern PCs are x64. |
| Linux, including Raspberry Pi | DEB package: x64, arm64 or arm | Run `dpkg --print-architecture` in a terminal. It prints `amd64` (use x64), `arm64` or `armhf` (use arm). |
| macOS (macOS 15 or later) | DMG disk image: Intel (x64) or Apple silicon (arm64) | Choose **Apple menu → About This Mac**. Look for **Chip** (Apple silicon) or **Processor** (Intel). |

Your computer may warn you about a downloaded installer. Windows SmartScreen may ask for confirmation; if you downloaded the file from the project's Releases page, choose **More info** and then **Run anyway**. The macOS application is signed and notarized by the project.

### Choose how the server will run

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

### Windows

1. Run the MSI (`GreenSwamp.Alpaca.Server_x64.msi` or `GreenSwamp.Alpaca.Server_x86.msi`) and follow the setup wizard. You can change the installation folder.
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

### Linux and Raspberry Pi

Use a Debian-based distribution with systemd, such as Raspberry Pi OS, Debian or Ubuntu. Choose the package that matches the installed operating system, not just the processor:

| Operating system | Download ending |
| --- | --- |
| 64-bit Intel/AMD Linux | `_amd64.deb` |
| 64-bit Raspberry Pi OS / ARM Linux | `_arm64.deb` |
| 32-bit Raspberry Pi OS / ARM Linux | `_armhf.deb` |

Install the matching DEB from **Assets** with `sudo apt install ./<package>.deb` (or `sudo dpkg -i <package>.deb`), or open it with your software/package installer. The installer:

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

### macOS

Requires macOS 15 or later. The 3D telescope view also needs browser WebGL, which in practice means Apple silicon or an Intel Mac from 2018 or later. Older Macs upgraded with OpenCore Legacy Patcher run the server, but the 3D view shows a warning unless the browser is started with software WebGL (see the User Guide, System Requirements).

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

**Uninstall.** If you enabled background startup, open **Configure Background Startup** and choose *Disable* first. Then delete the application folder from Applications. Settings and logs in the folders above are not removed.

### Updates, backups and overrides

After installing an update, the server creates a new version folder for its settings and migrates your settings into it. During an upgrade on macOS, disable background startup before replacing the installed folder, then enable it again using the new helper. For a backup, stop the server and copy the active versioned folder. **Check Settings** shows the folder in use. The settings location can be overridden; see the User Guide for the full list of files, run modes and overrides.

### Access from another computer

Keep the server running and browse to `http://SERVER-IP:31416`, replacing `SERVER-IP` with the server computer's local-network IP address. If a firewall blocks access, allow TCP port 31416 on your trusted local network. Do not expose the server directly to the internet.

---
<!-- greenswamp-installation:end -->
