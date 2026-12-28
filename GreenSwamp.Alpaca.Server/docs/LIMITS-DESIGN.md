# Mount Limits - Design Summary and Verification Guide

Last updated: 2026-12-28 21:10

Basis: working tree on `master` (last commit `5e0b24d` plus uncommitted limit changes). The motion limit changes are built but **not tested**. This document describes what the code does, so any difference seen on the real mount is a finding.

---

## 1. Overview

| | Hardware limits | Slewing motion limits | Tracking motion limits |
|---|---|---|---|
| Purpose | Stop the mount damaging itself | Refuse an unwanted destination | Act when tracking runs into a limit |
| Switch | Hardware Limits Enabled | Motion Limits On | Motion Limits On |
| When | Always, for all motion | Before a slew starts | Every position check while tracking |
| Result | All motion stops | Slew refused, mount does not move | Configured action |
| Modes | AltAz, Polar, GEM | Horizon: all. Meridian: GEM | Horizon: all. Meridian: GEM |

**Motion Limits On is off in the supplied templates. Check it before testing motion limits.**

## 2. Which limits apply to which motion

| Motion | Hardware | Slewing limits | Tracking limits |
|---|---|---|---|
| GoTo (RA/Dec, Alt/Az), Park, Home, autohome moves | Yes | Yes | No, not during the slew |
| MoveAxis | Yes | No | No, not during the move |
| Hand controller, Axes and Guiding modes | Yes | No | No, not during the move |
| Tracking | Yes | No | Yes |
| Pulse guide (ASCOM and hand controller) | Yes | No | Yes |
| RightAscensionRate / DeclinationRate offsets | Yes | No | Yes |

If a slew, MoveAxis or hand controller move ends past a tracking limit and tracking is on, the tracking action then applies.

## 3. Settings

| Screen label | Setting | Used by |
|---|---|---|
| Hardware Limits Enabled | `HardwareLimitsEnabled` | Hardware |
| Axis 1 Index Position | `AxisIndexX` | Hardware |
| Axis 1 (RA/Az) Hardware Limit ± | `AxisLimitX` | Hardware |
| Lower Dec/Alt Hardware Limit | `AxisLowerLimitY` | Hardware |
| Upper Dec/Alt Hardware Limit | `AxisUpperLimitY` | Hardware |
| Motion Limits On | `LimitsOn` | All motion limits |
| Flip Angle | `HourAngleLimit` | Meridian, slewing and tracking |
| Tracking Limit After Flip Angle | `AxisTrackingLimit` | Meridian, tracking |
| Flip/Tracking Limit Action | `MeridianTrackingAction` | Meridian, tracking |
| Primary Action Park Position | `ParkLimitName` | Meridian, tracking |
| Horizon Go To Limit | `HorizonLimit` | Horizon, slewing |
| Horizon Tracking Limit | `AxisHzTrackingLimit` | Horizon, tracking |
| Horizon Trigger Action | `HorizonTrackingAction` | Horizon, tracking |
| Horizon Action Park Position | `ParkHzLimitName` | Horizon, tracking |
| Horizon Go To Action | `HorizonLimitAction` | **Nothing. It has no effect** (see section 7) |

---

## 4. Hardware limits

### 4.1 Definition

In raw mount degrees:

- Axis 1: `|raw X - AxisIndexX| <= AxisLimitX`
- Axis 2: `lower <= raw Y <= upper`

| Mode | Lower | Upper |
|---|---|---|
| AltAz, GEM | `AxisLowerLimitY` | `AxisUpperLimitY` |
| Polar, OTA right | `AxisLowerLimitY` | `AxisUpperLimitY + |latitude|` |
| Polar, OTA left | `180 - (AxisUpperLimitY + |latitude|)` | `180 - AxisLowerLimitY` |

An axis is "at a limit" once it is at least 1 arc second beyond it.

### 4.2 Triggers and results

| Trigger | Result |
|---|---|
| Slew target beyond the limits | Slew refused: "Target is beyond the hardware limits". A target inside is always accepted, so a slew can retreat |
| Position reaches a limit | Slew cancelled, pulse guides cancelled, all axes stopped, tracking off. Warning: "Hardware limit: all motion stopped (axis ...)" |
| Moves more than 2 arc seconds further out while at a limit | Stopped again |
| MoveAxis outward while at a limit | Refused: "MoveAxis refused: axis N is at a hardware limit ..." |
| ASCOM pulse guide outward | Refused |
| Hand controller Axes/Guiding outward | The outward part is ignored |
| Hand controller pulse outward | Refused |
| Tracking enabled while at a limit | Refused: "Tracking cannot be enabled while a hardware limit is active" |

Motion back inside the limits is allowed.

### 4.3 Recovery

The warning clears when the mount is back inside its limits. Tracking stays off until you or a client turns it on.

---

## 5. Slewing motion limits (before the slew)

Active only with Motion Limits On. A refused slew does not move the mount.

### 5.1 Horizon (all modes)

- Rule: target altitude must be `>= HorizonLimit`.
- Message: "Target is below the horizon limit".
- Applies whether or not tracking follows the slew.
- RA/Dec targets are evaluated at the time of the request, not the time of arrival.

### 5.2 Meridian (GEM only)

- Rule: the final axis 1 app position `X` must be within the Flip Angle `F = HourAngleLimit`.

| Hemisphere | Allowed |
|---|---|
| North | `-F <= X <= 180 + F` |
| South | `-180 - F <= X <= F` |

- Tolerance: 1 arc second.
- Message: "Target is beyond the meridian limit".
- Applies to Park, Home and autohome moves too.

Some ASCOM slew calls report the refusal as "... target is outside reachability limits".

---

## 6. Tracking motion limits (during tracking)

### 6.1 Conditions

All must be true:

1. Motion Limits On.
2. Tracking is on.
3. No GoTo, Park, Home, MoveAxis or hand controller Axes/Guiding move in progress.
4. A limit below is breached on two separate position readings.

### 6.2 Horizon (all modes)

- Breach: altitude `<= AxisHzTrackingLimit` **and falling** by more than 2 arc seconds.
- A target below the limit but rising is left to track.

### 6.3 Meridian (GEM only)

With `L = HourAngleLimit + AxisTrackingLimit` and axis 1 app position `X`:

| Hemisphere | Breach |
|---|---|
| North | `X >= 180 + L` or `X <= -L` |
| South | `X >= L` or `X <= -180 - L` |

If both limits are breached together, the meridian action is used.

### 6.4 Actions

| Action | What happens | Warning message ("Meridian Limit:" or "Horizon Limit:") |
|---|---|---|
| Warning Only | Nothing is stopped | "Warning only" |
| Tracking Off | Tracking turned off | "Stopped tracking" |
| Stop | All axes stopped, GoTo cancelled, rate offsets cleared, tracking off | "Stopped all motion" |
| Park | Everything stopped, then slew to the action's park position | "Started park 'name'" |

Park failures (mount stays stopped, tracking off):

| Cause | Message |
|---|---|
| Park name not found | "Park target 'name' not found; stopped axes" |
| Invalid position, park slew refused, or setup error | "Park 'name' failed; stopped axes (reason)" |

The park slew is a slew, so the hardware and slewing limits apply to it. **A park position below the Horizon Go To Limit, beyond the Flip Angle or beyond the hardware limits will be refused.**

### 6.5 After an action

- Stop, Tracking Off and Park lock tracking off. A later slew does not restore tracking until you or a client turns tracking on.
- Turning tracking on while still past the limit triggers the action again.
- The warning flag stays on until the mount is back inside the limit. For Park the flag is not set; only the notification is raised.
- With Warning Only, the message is raised again after each slew or move that ends past the limit.

---

## 7. Known gaps and cautions

| Item | Effect |
|---|---|
| "Horizon Go To Action" setting | Shown on screen but not used. A GoTo below the limit is always refused |
| Detection is periodic (`CheckInterval`, 2000 ms in the supplied template) | The mount travels past a limit before it stops. At higher rates this can be several degrees. **Set hardware limits with a margin** |
| Stop action and pulse guides | A pulse already running is not explicitly cancelled (the hardware stop does cancel it) |
| Tracking Off and rate offsets | The offsets are not cleared |
| AltAz and Polar meridian/flip limits | Not implemented |
| ASCOM reachability check in AltAz and Polar | Applies the hardware limit values even when hardware limits are disabled |
| Existing unit tests | Not run against these changes |

---

## 8. Real mount verification

**Before starting**

- Try each test on the simulator first.
- Keep a hand on the mount power switch.
- Start with limits well inside the physical range, and test at low speed.
- Record your values: `CheckInterval` ____, `AxisIndexX` ____, `AxisLimitX` ____, Y lower/upper ____ / ____, Flip Angle ____, After Flip ____, Horizon Go To ____, Horizon Tracking ____.

### 8.1 Hardware limits (repeat for each mode)

| # | Test | Expected | Result |
|---|---|---|---|
| H1 | GoTo a target beyond a limit | Refused, no movement | |
| H2 | MoveAxis into each of the four limits | Stops, warning, tracking off | |
| H3 | Continue outward with MoveAxis | Refused | |
| H4 | Move back inside | Allowed, warning clears, tracking stays off | |
| H5 | Hand controller (Axes, Guiding, Pulse) into a limit | Stops; outward ignored or refused | |
| H6 | Track into a limit | Stops, tracking off | |
| H7 | Turn tracking on while at the limit | Refused | |
| H8 | Repeat H2 with Motion Limits Off | Same result | |
| H9 | Note the overshoot at your fastest MoveAxis rate | Within your physical margin | |

### 8.2 Slewing limits

| # | Test | Expected | Result |
|---|---|---|---|
| S1 | RA/Dec GoTo below Horizon Go To Limit, tracking on | Refused | |
| S2 | Alt/Az GoTo below the limit | Refused | |
| S3 | Park to a position below the limit | Refused | |
| S4 | GoTo just above the limit | Accepted, completes without a tracking action during the slew | |
| S5 | GEM: target or park position beyond the Flip Angle | Refused | |
| S6 | GEM: your normal park and home positions | Accepted | |
| S7 | Autohome | Completes | |
| S8 | Motion Limits Off, repeat S1 | Accepted | |

### 8.3 Tracking limits

Repeat T1 to T4 for each action: Warning Only, Tracking Off, Stop, Park.

| # | Test | Expected | Result |
|---|---|---|---|
| T1 | Setting target tracks down through the horizon limit | Action fires once | |
| T2 | GEM: track past `Flip Angle + After Flip` | Action fires once | |
| T3 | Turn tracking on again while still past the limit | Action fires again | |
| T4 | MoveAxis or hand controller back inside | Warning clears | |
| T5 | GoTo a rising target below the tracking limit but above the Go To limit | Keeps tracking, no action | |
| T6 | GoTo a setting target below the tracking limit but above the Go To limit | Slew completes, then action fires | |
| T7 | MoveAxis past a tracking limit with tracking on, then release | No action during the move; action after release | |
| T8 | Pulse guide or rate offset across a limit | Action fires | |
| T9 | Past a limit with tracking off | No action | |
| T10 | Park action with an unreachable park position | Mount stays stopped, failure message | |
| T11 | Park action with a valid park position | Parks, no second action | |
