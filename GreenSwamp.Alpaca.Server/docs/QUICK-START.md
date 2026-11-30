# Green Swamp Alpaca Server — Quick Start

**2026-11-30 09:44**

This page gets you from download to your first slew in about ten minutes, using the built-in **simulator**, so you do not need a mount. Each step links to the [User Guide](USER-GUIDE.md) for more detail.

## Contents

- [1. What you need](#1-what-you-need)
- [2. Install the server](#2-install-the-server)
- [3. Open the web pages](#3-open-the-web-pages)
- [4. Connect to the simulator](#4-connect-to-the-simulator)
- [5. Slew to a target](#5-slew-to-a-target)
- [6. Connect your astronomy software](#6-connect-your-astronomy-software)
- [7. Park and shut down](#7-park-and-shut-down)
- [8. Next steps](#8-next-steps)

---

## 1. What you need

- A computer to run the server: Windows 10 or 11, a recent Linux (including a Raspberry Pi 4 or later) or macOS 15 or later.
- A web browser, on the same computer or on any computer that can reach it.
- For a real mount only: a SkyWatcher mount and its USB, serial or Wi-Fi connection. You can add the mount later.

![The server runs on the computer connected to the mount. The web pages and your astronomy software can be on the same computer or on others.](images/user-guide/physical-configuration.png)

Full details are in [System Requirements](USER-GUIDE.md#2-system-requirements).

## 2. Install the server

Download the package for your computer from the [GitHub Releases page](https://github.com/Principia4834/GreenSwampAlpaca/releases), then install it.

| Your computer | Download | Install |
| --- | --- | --- |
| **Windows** | The MSI installer, x64 or x86 | Run the MSI and follow the wizard. Choose **Manual** on the Service Configuration page if you want to start the server yourself from the Start menu. |
| **Linux** | The DEB package, x64, arm64 or arm | Run `sudo apt install ./<package>.deb`, then start the service with `sudo systemctl start greenswamp-alpaca.service`. |
| **macOS** | The DMG disk image, Intel or Apple silicon | Copy the whole folder from the DMG into **Applications**, then start **GreenSwamp Alpaca Server**. |

If you are not sure which package you need, see [Choose and download the package](USER-GUIDE.md#31-choose-and-download-the-package). For the choice between running the server yourself or as a background service, see [Choose how the server will run](USER-GUIDE.md#32-choose-how-the-server-will-run).

> **Run only one copy of the server at a time.** The application and the background service both use port 31416.

## 3. Open the web pages

When you start the server yourself, your browser opens automatically. Otherwise open this address in a browser:

- On the server computer: `http://localhost:31416`
- From another computer: `http://<server address>:31416`

The first time the server starts it creates one **Simulator** device, so there is something to use straight away.

![The Home page with a tile for each telescope device](images/user-guide/home-two-devices.png)

The menu on the left takes you to every page. See [Navigation Menu](USER-GUIDE.md#51-navigation-menu).

## 4. Connect to the simulator

1. Select **Control** in the menu on the left.
2. Select the simulator's tab.
3. Click the **Connect** icon at the bottom right of the page.

The coordinates at the top start updating, and the controls become available.

![The Control page, with the coordinate bar at the top and the Connect button at the bottom right](images/user-guide/mount-control-overview.png)

The Control page has its own connection to the mount, separate from your astronomy software. See [Control](USER-GUIDE.md#63-control).

## 5. Slew to a target

1. In the **GoTo & Slew** panel, make sure **RA/Dec** is selected, then type a Right Ascension and Declination for a target above your horizon, for example `12 00 00` and `+30 00 00`.
2. Select **Go To**, check the coordinates in the dialog and select **Accept**. The mount slews to the target.
3. Switch **Tracking** on with the tracking button in the column of icons beside the panel. The tracking icon in the status bar turns green.

<img src="images/user-guide/goto-slew-panel.png" alt="The GoTo & Slew panel with a target typed in" width="370">

To make a small move by hand, use the direction buttons in the **Hand Controller** panel. The centre button stops the mount, and the red **Stop** button at the bottom of the page stops all movement. Stop is a software stop, not a hardware emergency stop.

For all the controls see [GoTo & Slew panel](USER-GUIDE.md#633-goto--slew-panel) and [Hand Controller panel](USER-GUIDE.md#634-hand-controller-panel).

## 6. Connect your astronomy software

In your planetarium, imaging or guiding program (for example N.I.N.A., Sequence Generator Pro, Cartes du Ciel, PHD2 or SharpCap):

1. Choose **ASCOM Alpaca** as the telescope type.
2. Let the program search for the server, or enter the server's address and port **31416** by hand.
3. Select the telescope device and connect.

Programs on another computer also need **Allow Remote Access** switched on, and your firewall must allow TCP port 31416 and UDP port 32227. See [Connecting an ASCOM client](USER-GUIDE.md#44-connecting-an-ascom-client).

## 7. Park and shut down

1. On the Control page, park the mount with the **Park** button, then click **Disconnect**.
2. Select **Shutdown** at the bottom left of the page, or at the bottom of the menu, and confirm.

<img src="images/user-guide/shutdown-confirm.png" alt="The shutdown confirmation dialog" width="414">

Stopping the server does not park a mount, so always park first. See [How to shut down](USER-GUIDE.md#how-to-shut-down).

## 8. Next steps

| I want to… | Go to |
| --- | --- |
| Add my real SkyWatcher mount, or another telescope | [Adding a Telescope Device](USER-GUIDE.md#61-adding-a-telescope-device) |
| Stay safe when moving a physical mount | [Before moving a physical mount](USER-GUIDE.md#before-moving-a-physical-mount) and [Mount limits](USER-GUIDE.md#835-limits) |
| Set up Home and Park positions | [Home and Park](USER-GUIDE.md#834-home-and-park) |
| Understand the live readouts | [Mount Status](USER-GUIDE.md#71-mount-status) |
| Change a setting | [Settings Explorer](USER-GUIDE.md#8-settings-explorer-in-depth) |
| Look up an unfamiliar word | [Glossary](USER-GUIDE.md#appendix-a--glossary) |
| Read the complete guide | [User Guide](USER-GUIDE.md) |

---

*Green Swamp Alpaca Server — Quick Start — 2026-11-30 09:44*
