# Mount Limits - Design Summary and Verification Guide

Last updated: 2026-12-31 14:19

Basis: working tree on `master` (last commit `8ce739c` plus uncommitted Phase 5 changes). The unit tests pass. On a mount, Alt Az has been verified in the northern hemisphere. This document describes what the code does, so any difference seen on the real mount is a finding. Sections 1.1 and 1.2 also state the required flip zone and tracking limit definitions.

---

## 1. Overview

| | Hardware limits | Slewing motion limits | Tracking motion limits |
|---|---|---|---|
| Purpose | Stop the mount damaging itself | Refuse an unwanted destination | Act when tracking runs into a limit |
| Switch | Hardware Limits Enabled | Motion Limits On | Motion Limits On |
| When | Always, for all motion | Before a slew starts | Every position check while tracking |
| Result | All motion stops | Slew refused, mount does not move | Configured action |
| Modes | AltAz, Polar, GEM | Horizon and flip zone: all | Horizon and tracking limit: all |

**Motion Limits On is off in the supplied templates. Check it before testing motion limits.**

### 1.1 Flip zones (required definition)

| Term | Meaning |
|---|---|
| Index Position | Centre of the axis 1 hardware travel |
| Hardware Limit `L` | How far axis 1 may travel either side of the Index Position |
| Flip Zone Centre `C` | Fixed by the mount type. It is not a setting |
| Flip Angle `F` | Half-width of the flip zone. Set per mount type |

A flip zone is the axis 1 arc from `C - F` to `C + F`, **edges included**. `F = 0` leaves only the centre line.

| Mount type | Flip Zone Centre | Axis 1 position of the centre | The zone must satisfy |
|---|---|---|---|
| GEM | Meridian (0h-12h hour circle) | 0° and 180° (two zones) | `F <= L - \|C - Index\|` for each centre |
| Polar | 6h-18h hour circle | +90° and -90° (two zones) | `F <= L - \|C - Index\|` for each centre |
| Alt Az | Opposite the Index Position (south when the Index is 0°) | Index ± 180° (one sky region, reached from either direction) | `F <= L - 180` |

For Alt Az only azimuth matters. Altitude plays no part in the zone.

Rules:

1. A flip zone must lie within the hardware limits.
2. The Flip Angle is otherwise independent of the Hardware Limit.
3. **Inside the zone** a target may be reached from either side of the pier (Alt Az: either cable wrap). The shortest slew is used, judged by the larger of the two axis moves. On a tie the mount stays on its current side.
4. **Outside the zone** there is only one slew position for a target: the one on the Index Position side of the zone. If the limits rule it out, the target cannot be reached.
5. **The zone concerns axis 1 only.** Reaching the other side of the pier also moves axis 2, so both sides are available only if both positions are within the axis 2 hardware limits (section 4.1). On a Polar mount the through-the-pole position needs a declination, measured towards the visible pole, of at least `180 - (AxisUpperLimitY + |latitude|)`. With the template value of 90 this is `90 - |latitude|`, for example 38.7° at latitude 51.3°. A side of pier change that cannot be reached is refused with the reason, and the mount does not move.

The definition applies to GoTos and slews to sky coordinates. It does not depend on the Motion Limits On switch.

### 1.2 Tracking limit (required definition)

| Term | Meaning |
|---|---|
| Tracking Limit `T` | How far past a flip zone axis 1 may go before an action is taken (Tracking Limit After Flip Angle). Set per mount type |
| Margin `M` | Minimum clearance between the tracking limit and the hardware limit. A hidden advanced setting, set per mount type |
| Trigger zone | The axis 1 travel at or beyond the tracking limit, at either end |

`Index`, `L`, `C` and `F` are as in section 1.1. The rule is the same for all mount types and both hemispheres. With axis 1 position `X`, the mount is in a trigger zone when:

`|X - Index| >= |C - Index| + F + T`

| Mount type | Trigger zones |
|---|---|
| GEM | `F + T` beyond each meridian flip zone centre, away from the Index Position |
| Polar | `F + T` beyond each 6h-18h flip zone centre, away from the Index Position |
| Alt Az | `F + T` beyond the zone centre, reached in either direction of rotation |

Rules:

1. **Both ends count, judged by position only.** It does not matter how the mount got there or which way it is moving.
2. The action (section 6.4) is taken only while tracking, under the conditions in section 6.1.
3. The tracking limit must be clear of the hardware limit by the margin:

| Mount type | Must satisfy |
|---|---|
| GEM and Polar | `F + T + M <= L - \|C - Index\|` for each centre |
| Alt Az | `F + T + M <= L - 180` |

The margin is needed because the hardware limit stops all motion before the chosen action can run, and position is only checked periodically.

**How the ends are reached**

- **GEM and Polar:** the base tracking rate always increases hour angle, so it reaches only one end. In sky terms that end depends on the side of pier:

| Mount type | One side of the pier | Other side of the pier |
|---|---|---|
| GEM | `F + T` past the upper meridian (0h) | `F + T` past the lower meridian (12h) |
| Polar | `F + T` past 6h | `F + T` past 18h |

- The other end can be reached by MoveAxis, the hand controller, rate offsets or pulse guides. Turning tracking on there takes the action, even though tracking would move the mount back.
- **Alt Az, northern hemisphere:** with the zone at south, tracking reaches only the positive end.
- **Alt Az, southern hemisphere:** with the zone at south, tracking reaches both ends. South is the side of the elevated pole, where targets cross in opposite directions above and below it.

**Settings that do not fit**

The rule in section 1.1 (`F`) and rule 3 above (`F + T + M`) are checked while the mount is running, whether or not Motion Limits On is set. A failure writes one warning to the monitor log, and another only after the settings involved change. The warning gives the room (`L - |C - Index|`, the smaller of the two), `F`, `T` and `M`. Nothing is clamped or refused: the values are used as entered, and the hardware limit still stops the mount.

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
| Axis 1 Index Position | `AxisIndexX` | Hardware. Alt Az: flip zone centre (section 1.1) |
| Axis 1 (RA/Az) Hardware Limit ± | `AxisLimitX` | Hardware |
| Lower Dec/Alt Hardware Limit | `AxisLowerLimitY` | Hardware |
| Upper Dec/Alt Hardware Limit | `AxisUpperLimitY` | Hardware |
| Motion Limits On | `LimitsOn` | All motion limits |
| Flip Angle (0-30°) | `HourAngleLimit` | Flip zone; slewing and tracking |
| Tracking Limit After Flip Angle (0-15°) | `AxisTrackingLimit` | Tracking limit |
| Not on screen (default 5°) | `AxisTrackingLimitMargin` | Tracking limit fit check (section 1.2) |
| Flip/Tracking Limit Action | `MeridianTrackingAction` | Tracking limit |
| Primary Action Park Position | `ParkLimitName` | Tracking limit |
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

An Alt Az sync keeps axis 1 on the cable wrap the mount is already on: the recorded position is the one nearest the current position, even if it is more than 180° from the Index Position.

### 4.2 Triggers and results

| Trigger | Result |
|---|---|
| Slew target beyond the limits | Slew refused: "Target is beyond the hardware limits". A target inside is always accepted, so a slew can retreat |
| An axis is predicted to reach a limit before the next position check (not during GoTo, park or home slews) | Stopped as for a position at the limit, early enough for the mount to come to rest at the limit. Warning: "Hardware limit: all motion stopped (predicted axis ...)" |
| Position reaches a limit | Slew cancelled, pulse guides cancelled, all axes stopped, tracking off. Warning: "Hardware limit: all motion stopped (axis ...)" |
| Moves more than 2 arc seconds further out while at a limit | Stopped again |
| MoveAxis outward while at a limit | Refused: "MoveAxis refused: axis N is at a hardware limit ..." |
| ASCOM pulse guide outward | Refused |
| Hand controller Axes/Guiding outward | The outward part is ignored |
| Hand controller pulse outward | Refused |
| Tracking enabled while at a limit | Refused: "Tracking cannot be enabled while a hardware limit is active" |

Motion back inside the limits is allowed.

While autohome is running the axis reference positions are not yet correct, so neither the position check nor the prediction is applied. Only the autohome travel limit (100° by default) restricts the search.

### 4.3 Recovery

The warning clears when the mount is back inside its limits. After a predicted stop, which can leave the mount just short of the limit, it clears when the axis moves back away from the limit. Tracking stays off until you or a client turns it on.

### 4.4 Prediction

The velocity of each axis is estimated from the position samples already being received, so no extra mount communication is needed. At each check the time to the limit is calculated, allowing for the age of the sample. If it is less than `CheckInterval`, a one-shot timer issues the stop. The estimate is discarded during GoTo, park and home slews, autohome and syncs. After the axis positions are reset, samples are ignored for 2 seconds.

- The estimate lags: motion that starts very close to a limit is only caught by the position check.
- Motion that stops, or slows, less than about one check interval of travel short of a limit can still be treated as reaching it.
- The stop is issued early by `speed / (2 × deceleration)` to allow for the mount slowing down. The deceleration is a fixed 1.8°/s², measured as 1.83°/s² on axis 1 of a NEQ6 Pro (stopping from 3.5°/s takes about 3.4°). A mount that slows down less quickly will overrun.
- The monitor log records the position and speed when a predicted stop is triggered.

---

## 5. Slewing motion limits (before the slew)

Active only with Motion Limits On. A refused slew does not move the mount.

### 5.1 Horizon (all modes)

- Rule: target altitude must be `>= HorizonLimit`.
- Message: "Target is below the horizon limit".
- Applies whether or not tracking follows the slew.
- RA/Dec targets are evaluated at the time of the request, not the time of arrival.

### 5.2 Flip zone (all modes)

- Rule: the final axis 1 position `X` must not be beyond the outer edge of a flip zone (section 1.1). `X` is in raw mount degrees, in both hemispheres, and `F = HourAngleLimit`.

| Mount type | Allowed |
|---|---|
| GEM | `-F <= X <= 180 + F` |
| Polar | `-90 - F <= X <= 90 + F` |
| Alt Az | `Index - 180 - F <= X <= Index + 180 + F` |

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

### 6.3 Tracking limit (all modes)

With `F = HourAngleLimit`, `T = AxisTrackingLimit` and axis 1 position `X` in raw mount degrees, in both hemispheres:

| Mount type | Breach |
|---|---|
| GEM | `X >= 180 + F + T` or `X <= -F - T` |
| Polar | `X >= 90 + F + T` or `X <= -90 - F - T` |
| Alt Az | `X >= Index + 180 + F + T` or `X <= Index - 180 - F - T` |

The action and messages keep the "Meridian" name in all modes. If both limits are breached together, the meridian action is used.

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
| Detection is periodic (`CheckInterval`, 2000 ms in the supplied template) | Motion limits are acted on after the limit is passed. Hardware limits are predicted (section 4.4), but the mount can still pass them if it slows down less quickly than allowed for, or when motion has only just started. **Set hardware limits with a margin** |
| Stop action and pulse guides | A pulse already running is not explicitly cancelled (the hardware stop does cancel it) |
| Tracking Off and rate offsets | The offsets are not cleared |
| Flip zone or tracking limit outside the hardware limits | Warned in the monitor log only (section 1.2). Nothing on screen |
| ASCOM reachability check in AltAz and Polar | Applies the hardware limit values even when hardware limits are disabled |
| Southern hemisphere | Not verified on a mount |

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
| H10 | Alt Az: move past azimuth 180° (axis 1 beyond ±180°), then sync to a nearby azimuth on the other side of 180° | Axis 1 changes only by the sync correction, not by 360° | |

### 8.2 Slewing limits

| # | Test | Expected | Result |
|---|---|---|---|
| S1 | RA/Dec GoTo below Horizon Go To Limit, tracking on | Refused | |
| S2 | Alt/Az GoTo below the limit | Refused | |
| S3 | Park to a position below the limit | Refused | |
| S4 | GoTo just above the limit | Accepted, completes without a tracking action during the slew | |
| S5 | All modes: park position beyond the Flip Angle (section 5.2) | Refused | |
| S6 | All modes: your normal park and home positions | Accepted | |
| S7 | Autohome | Completes | |
| S8 | Motion Limits Off, repeat S1 | Accepted | |
| S9 | Set a Flip Angle larger than the room (section 1.2) | One warning in the monitor log | |

### 8.3 Tracking limits

Repeat T1 to T4 for each action: Warning Only, Tracking Off, Stop, Park.

| # | Test | Expected | Result |
|---|---|---|---|
| T1 | Setting target tracks down through the horizon limit | Action fires once | |
| T2 | All modes: track past `Flip Angle + After Flip` (section 6.3) | Action fires once | |
| T3 | Turn tracking on again while still past the limit | Action fires again | |
| T4 | MoveAxis or hand controller back inside | Warning clears | |
| T5 | GoTo a rising target below the tracking limit but above the Go To limit | Keeps tracking, no action | |
| T6 | GoTo a setting target below the tracking limit but above the Go To limit | Slew completes, then action fires | |
| T7 | MoveAxis past a tracking limit with tracking on, then release | No action during the move; action after release | |
| T8 | Pulse guide or rate offset across a limit | Action fires | |
| T9 | Past a limit with tracking off | No action | |
| T10 | Park action with an unreachable park position | Mount stays stopped, failure message | |
| T11 | Park action with a valid park position | Parks, no second action | |
