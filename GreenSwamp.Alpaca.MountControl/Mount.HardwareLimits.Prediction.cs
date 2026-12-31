using GreenSwamp.Alpaca.Principles;
using GreenSwamp.Alpaca.Shared;

namespace GreenSwamp.Alpaca.MountControl
{
    /// <summary>
    /// Predicts when a moving axis will reach a hardware limit, so that the stop can be issued before the limit
    /// is passed rather than on the first position seen beyond it. The velocity is derived from the position
    /// samples that already arrive; no extra mount communication and no waiting is involved.
    /// </summary>
    public partial class Mount
    {
        // Samples closer together than this give too noisy a velocity
        private const double MinVelocitySampleSeconds = 0.2;

        // A longer gap between samples means the old position says nothing about the current velocity
        private const double MaxVelocitySampleSeconds = 10.0;

        // Slower than this (1 arc second per second) is treated as not moving; sidereal rate is 15 times faster
        private const double MinPredictionVelocityDeg = 1.0 / 3600;

        // Rate at which the mount slows down once told to stop (deg/s²). Measured 1.83 on a NEQ6 Pro;
        // a lower figure stops earlier
        private const double HardwareStopDecelDeg = 1.8;

        // Time after a predicted stop for the final position to arrive in the samples
        private const double PredictedStopSettleSeconds = 0.5;

        // A one-shot timer may fire slightly early
        private const double PredictionTimerToleranceSeconds = 0.05;

        // Time allowed for a position reset to reach the mount and show in the samples
        private const double PositionResetSettleSeconds = 2.0;

        private readonly record struct AxisSample(double X, double Y, DateTime TimeUtc);

        private readonly record struct AxisMotion(AxisSample Latest, double VelocityX, double VelocityY);

        // Position is the estimate for the time of the prediction
        private readonly record struct LimitPrediction(double Seconds, int Axis, int Direction, double Position,
            double Velocity, string Description);

        // Furthest is the axis position multiplied by Direction, so it always increases towards the limit.
        // Movement before SettledUtc is the mount slowing down from the motion that was stopped
        private readonly record struct PredictedStop(int Axis, int Direction, double Furthest, DateTime SettledUtc);

        // Guards the velocity and timer state, which the queue thread also writes. Never held while stopping the mount
        private readonly object _predictionLock = new();
        private AxisSample? _velocityReference;
        private AxisMotion? _axisMotion;
        private int _axisMotionSuspendCount;
        private DateTime _axisMotionIgnoreUntilUtc;
        private System.Threading.Timer? _predictionTimer;
        private int _predictionGeneration;
        private PredictedStop? _predictedStop;

        // Slew targets are checked against the limits before the slew starts, and slews slow down by themselves
        private bool IsSlewControlledMotion => _slewState is SlewType.SlewRaDec or SlewType.SlewAltAz
            or SlewType.SlewPark or SlewType.SlewHome or SlewType.SlewSettle;

        /// <summary>Updates the axis velocity estimate from a new position sample (raw mount degrees).</summary>
        private void RecordAxisMotion(double rawX, double rawY, DateTime sampleTimeUtc)
        {
            lock (_predictionLock)
            {
                if (_axisMotionSuspendCount > 0 || IsSlewControlledMotion || IsAutoHomeRunning
                    || sampleTimeUtc < _axisMotionIgnoreUntilUtc)
                {
                    _velocityReference = null;
                    _axisMotion = null;
                    return;
                }

                var sample = new AxisSample(rawX, rawY, sampleTimeUtc);
                var elapsed = _velocityReference is { } previous
                    ? (sampleTimeUtc - previous.TimeUtc).TotalSeconds
                    : double.PositiveInfinity;

                if (elapsed < 0) return;

                if (elapsed > MaxVelocitySampleSeconds)
                {
                    _velocityReference = sample;
                    _axisMotion = new AxisMotion(sample, 0, 0);
                }
                else if (elapsed >= MinVelocitySampleSeconds)
                {
                    var reference = _velocityReference!.Value;
                    _velocityReference = sample;
                    _axisMotion = new AxisMotion(sample, (rawX - reference.X) / elapsed, (rawY - reference.Y) / elapsed);
                }
                else if (_axisMotion is { } motion)
                {
                    _axisMotion = motion with { Latest = sample };
                }
            }
        }

        /// <summary>Forgets the velocity estimate, for when the position is about to change without the mount moving.</summary>
        private void ResetAxisMotion()
        {
            lock (_predictionLock)
            {
                _velocityReference = null;
                _axisMotion = null;
                CancelPredictionTimer();
            }

            if (_predictedStop != null) ReleaseHardwareLimit();
        }

        /// <summary>Ignores samples for a short time after the position has been reset. Does not wait.</summary>
        private void IgnoreAxisMotion()
        {
            lock (_predictionLock)
            {
                _axisMotionIgnoreUntilUtc = HiResDateTime.UtcNow.AddSeconds(PositionResetSettleSeconds);
            }

            ResetAxisMotion();
        }

        /// <summary>Suspends velocity estimation until the returned object is disposed (sync operations).</summary>
        private IDisposable SuspendAxisMotion()
        {
            lock (_predictionLock) { _axisMotionSuspendCount++; }
            ResetAxisMotion();
            return new AxisMotionSuspension(this);
        }

        private sealed class AxisMotionSuspension(Mount mount) : IDisposable
        {
            public void Dispose()
            {
                lock (mount._predictionLock) { mount._axisMotionSuspendCount--; }
            }
        }

        /// <summary>Time until the first axis reaches a hardware limit at its present velocity, or null if neither is approaching one.</summary>
        private LimitPrediction? PredictHardwareLimit(DateTime nowUtc)
        {
            AxisMotion motion;
            lock (_predictionLock)
            {
                if (_axisMotionSuspendCount > 0 || IsSlewControlledMotion || _axisMotion is not { } current) return null;
                motion = current;
            }

            var (limitX, lowerY, upperY) = GetHardwareLimits();
            var age = (nowUtc - motion.Latest.TimeUtc).TotalSeconds;
            LimitPrediction? first = null;

            Consider(0, motion.Latest.X, motion.VelocityX, Settings.AxisIndexX - limitX, Settings.AxisIndexX + limitX);
            Consider(1, motion.Latest.Y, motion.VelocityY, lowerY, upperY);
            return first;

            void Consider(int axis, double position, double velocity, double lower, double upper)
            {
                if (Math.Abs(velocity) <= MinPredictionVelocityDeg) return;

                var direction = Math.Sign(velocity);
                var distance = direction > 0 ? upper - position : position - lower;
                var speed = Math.Abs(velocity);
                // The mount covers speed² / (2 x deceleration) while stopping, the distance of this time at full speed
                var stopLead = speed / (2 * HardwareStopDecelDeg);
                var seconds = distance / speed - age - stopLead;
                if (first is { } other && other.Seconds <= seconds) return;

                first = new LimitPrediction(seconds, axis, direction, position + velocity * age, velocity,
                    $"axis {axis + 1} {(direction > 0 ? "upper" : "lower")}");
            }
        }

        /// <summary>
        /// Runs while the axes are inside the limits. Stops the mount now, or arms a one-shot timer, when a limit
        /// will be reached before the next update tick. A predicted stop stays latched until the mount retreats.
        /// </summary>
        private void CheckPredictedHardwareLimit()
        {
            lock (_predictionLock) { CancelPredictionTimer(); }

            var prediction = PredictHardwareLimit(HiResDateTime.UtcNow);

            if (_predictedStop is { } stop)
            {
                var position = (stop.Axis == 0 ? _actualAxisX : _actualAxisY) * stop.Direction;
                if (position < stop.Furthest - HardwareRetreatEpsilonDeg)
                {
                    ReleaseHardwareLimit();
                }
                else
                {
                    var settling = HiResDateTime.UtcNow < stop.SettledUtc;
                    var advanced = position > stop.Furthest + HardwareRetreatEpsilonDeg;
                    if (advanced) _predictedStop = stop with { Furthest = position };
                    // The velocity still shows the motion that was stopped; only new movement stops the mount again
                    if ((settling || !advanced) && prediction?.Axis == stop.Axis) prediction = null;
                }
            }
            else
            {
                ReleaseHardwareLimit();
            }

            if (prediction is not { } next) return;

            var interval = (Settings.CheckInterval > 0 ? Settings.CheckInterval : 2000) / 1000.0;
            if (next.Seconds <= PredictionTimerToleranceSeconds)
            {
                StopForPredictedLimit(next);
            }
            else if (next.Seconds < interval)
            {
                ArmPredictionTimer(next.Seconds);
            }
        }

        private void StopForPredictedLimit(LimitPrediction prediction)
        {
            var position = (prediction.Axis == 0 ? _actualAxisX : _actualAxisY) * prediction.Direction;
            // The stop call blocks until the mount has stopped, so it is not settled before then
            _predictedStop = new PredictedStop(prediction.Axis, prediction.Direction, position, DateTime.MaxValue);
            // Any position beyond the limit after this stops the mount again
            _hardwarePenetrationPrev = 0;

            // Logged before stopping, to show where and how fast the mount was when the stop was triggered
            LogMount(new MonitorEntry
            {
                Datetime = HiResDateTime.UtcNow,
                Device = MonitorDevice.Server,
                Category = MonitorCategory.Server,
                Type = MonitorType.Information,
                Method = nameof(StopForPredictedLimit),
                Thread = Environment.CurrentManagedThreadId,
                Message = $"Predicted stop triggered|{prediction.Description}|Position:{prediction.Position:F4}|Speed:{Math.Abs(prediction.Velocity):F4}"
            });

            try
            {
                StopForHardwareLimit($"predicted {prediction.Description}");
            }
            finally
            {
                if (_predictedStop is { } stop)
                    _predictedStop = stop with { SettledUtc = HiResDateTime.UtcNow.AddSeconds(PredictedStopSettleSeconds) };
            }
        }

        private void ArmPredictionTimer(double seconds)
        {
            lock (_predictionLock)
            {
                CancelPredictionTimer();
                _predictionTimer = new System.Threading.Timer(OnPredictionTimer, _predictionGeneration,
                    TimeSpan.FromSeconds(seconds), Timeout.InfiniteTimeSpan);
            }
        }

        // Caller holds _predictionLock
        private void CancelPredictionTimer()
        {
            _predictionGeneration++;
            _predictionTimer?.Dispose();
            _predictionTimer = null;
        }

        private void OnPredictionTimer(object? state)
        {
            try
            {
                lock (_timerLock)
                {
                    lock (_predictionLock)
                    {
                        if ((int)state! != _predictionGeneration) return;
                    }

                    CheckHardwareLimits();
                }
            }
            catch (Exception ex)
            {
                // An exception on a timer thread would end the process
                LogMount(new MonitorEntry
                {
                    Datetime = HiResDateTime.UtcNow,
                    Device = MonitorDevice.Server,
                    Category = MonitorCategory.Mount,
                    Type = MonitorType.Error,
                    Method = nameof(OnPredictionTimer),
                    Thread = Environment.CurrentManagedThreadId,
                    Message = $"{ex.Message}|{ex.StackTrace}"
                });
            }
        }
    }
}
