GreenSwampAlpaca: protocol and Sky-Watcher code compared with GS.Mounts

_7 December 2026. GS.Mounts with the host-window clock check (not yet committed). GreenSwampAlpaca at 234ad16. Written to guide the update of the GreenSwampAlpaca code base._

# 1. What this is

The seven points below are the owner's list for the Sky-Watcher protocol and driver code. For each, this document says what GS.Mounts does, what GreenSwampAlpaca does now, and what is left.

How it was checked: the key code paths in both repositories were read. Alpaca was read at commit 234ad16 (7 December), after its position-read and transaction work. Nothing was run, Alpaca's own tests were not run, and nothing in GreenSwampAlpaca was changed. An earlier version of this document described Alpaca before that work and is replaced by this one.

# 2. Summary

Both code bases now meet most of the list. Alpaca was first with the clock check against host time, which GS.Mounts now has too, and Alpaca is still ahead on reply shapes confirmed on a real mount. GS.Mounts is ahead on shape checks for every command, on a motion limit that follows the commanded rate, and on separate responses to different kinds of failure.

| **Point**                         | **GS.Mounts**                                                                                                                                                                                                                                             | **GreenSwampAlpaca**                                                                                                                                                                                                                                                                                                                                     |
| --------------------------------- | --------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- | -------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------------- |
| 1\. Layered errors                | Four layers, each with one job. The link classifies every reply and retries or recovers. The driver parses and throws on bad shape. The state service judges the position and marks its quality. The pointing layer turns faults into safe stops.         | Better than before. The transaction layer returns typed outcomes (Ok, Timeout, Rejected, BadShape, PairGap, TimerReject). A position-health monitor counts missed polls, with a stale limit and a fatal limit. A transient classifier keeps one bad serial tick from stopping the mount. Still: MountErrorHandler sends every error code to MountStop(). |
| 2\. Sunny day, no delays          | The link thread blocks on a read with a timeout. The drain before a send runs only when bytes are waiting.                                                                                                                                                | Mostly met. A reply wait spins for 20 ms, then sleeps 1 ms. A clean line gets one non-blocking look for extra data. The 10 ms retry sleep is on failure only. Each send reads what is waiting, then discards both buffers.                                                                                                                               |
| 3\. :X10F and the mount timestamp | :X10F for the poll and for the reads before a goto, move or pulse. A reply whose clock has not moved forward is refused. A reply whose clock step does not fit the host time between the two reads is refused too (SkyWatcherDriver.cs, CheckClockMoved). | Met. The reply timer must be newer (T2), and its step must fit the host window between the two transactions (T1). A step back of more than a minute is a restart (T5). After three rejects the baseline is replaced (Commands.cs, AcceptTimer).                                                                                                          |
| 4\. No overlaps; drain strays     | One link thread. It drains before every send, drains again after a bad reply, and refuses a reply that is followed by a second (MountLink.cs: Exchange, DrainLateReply, Drain, RefuseSecondReply).                                                        | Met with a lock around each transaction. After an abandoned reply it reads until the line has been quiet for 100 ms (500 ms cap), then discards both buffers. Extra data after an inquiry reply makes the reply unusable. Extra data after a set command is accepted and logged.                                                                         |
| 5\. Paired :j1 / :j2              | The older poll sends :j1 then :j2 as a group. If they were sent too far apart, the position is marked degraded (PairedRead.IsApart). The advanced poll needs no pair, since one command returns both axes.                                                | Met. Both reads run under one hold of the lock. The pair is discarded if a resync or retry fell between them, if the position source changed, or if the span is over 250 ms (TryReadPair).                                                                                                                                                               |
| 6\. Reply shape checks            | Each command has its own shape: start byte, exact data length, allowed characters and terminator. Extra bytes are an overrun and short ones are partial (ReplyReader.cs).                                                                                 | A table of digit counts confirmed on a real mount (TryGetReplyShape), strict for inquiries, including 32 digits for :X10F. Set commands are not strict, so a wrong shape is logged and accepted. A command with no entry is accepted with a warning.                                                                                                     |
| 7\. Motion sanity                 | PositionFilter rejects a read further than the commanded rate allows, and accepts a jump only after three reads agree. The mount is stopped when the position goes stale (MountStateService.StaleLimit).                                                  | A plausibility check at a flat 15 degrees a second plus 1 degree (IsPlausible). One re-read, and if that also fails the last position is kept. It does not use the commanded rate. A stale position while moving stops the axes (PositionFreshnessMonitor).                                                                                              |

# 3. What is left in Alpaca

1. **Separate the failure cases.** MountErrorHandler still sends every error code to MountStop(). A refused command, a garbled reply and a lost port need different responses. Only a lost port, or a failure to confirm a stop, should stop the mount. The transient classifier on the timer tick is a start.
2. **Make the motion check follow the commanded rate.** The plausibility limit is a flat 15 degrees a second. A mount tracking at sidereal rate can jump far less than that and still be wrong. Accept a jump only after several reads agree.
3. **Check the shape of every command.** A command with no entry in TryGetReplyShape is accepted with a warning, and a set command with a wrong shape is logged and accepted. Give every command an entry, and refuse a wrong-shaped reply to a command that changes the mount.
4. **Treat extra data after a set command as a fault.** It is accepted today. A second reply after a set command may belong to an earlier command.

# 4. What GS.Mounts took from the comparison

- The mount clock is used to find stale data. A reply whose clock has not moved forward is refused, and so is one whose clock step does not fit the host time between the two reads. The window check follows Alpaca's T1 check. A clock that goes back three reads running is a restart. A clock that misses the window three reads running is taken as a new start.
- The reads before a goto, move or pulse are held to the same clock as the poll, so a goto is not started from an old position.
- The older command set (:j) and the per-axis fallback (:X0003) have no controller clock, so they cannot be checked this way.
- Everything in GS.Mounts has been tested against fake and simulated mounts and with ConformU on one real mount. The mount clock checks have not yet been run on a real mount (SKYWATCHER-REAL-MOUNT-TESTS.md, item 6).

# 5. Where to look

## GS.Mounts

- SkyWatcherDriver.cs: BuildPoll, ParsePoll, JudgeLastPoll, CheckClockMoved, FitsHostTime, AdvancedSteps.
- ResponseSpec (the reply shape of each request) and ReplyReader.cs: the per-command reply checks.
- MountLink.cs: Exchange, DrainLateReply, Drain, RefuseSecondReply.
- PairedRead.cs, PositionFilter.cs (GS.Mounts.Core/Pointing), MountStateService.cs: Judge, StaleLimit, SampleAge.

## GreenSwampAlpaca

- Commands.cs: Transact (resync, send, receive, shape, extra data, retry), IsInquiry, TryGetReplyShape, HasValidShape, ReadAtomicRaw, AcceptTimer, TryReadPair, ProbePositionSource.
- SkyWatcher.cs: UpdateSteps, IsPlausible.
- PositionHealth.cs: PositionFreshnessMonitor. Mount.Serial.cs: CheckPositionHealth. Mount.Tasks.cs: MountErrorHandler.