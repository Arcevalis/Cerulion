using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Cerulion.Util.Profiling;

public class ProfilerStopwatch: ProfileComponent<ProfilerStopwatch>
{
    private static readonly Stopwatch StaticStopwatch = Stopwatch.StartNew();
    public static double ElapsedMilliseconds => StaticStopwatch.ElapsedTicks * TicksToMs;
    public static readonly TimeSpan UpdateFrequency = TimeSpan.FromMilliseconds(100);
    private static readonly double TicksToMs = 1000.0 / Stopwatch.Frequency;

    private readonly Stopwatch m_stopwatch = new();
    private long m_totalTicks;
    private long m_frameSpanTicks;
    private long m_lastStopTicks;
    private double m_lastElapsed;

    /// <summary>
    /// The time measured in this frame. A timer that runs once per frame reports
    /// its span; a timer that runs once per entity (script code) reports the sum of
    /// its spans instead of the clock time up to its last Stop, which would count
    /// the native work between the spans too.
    /// </summary>
    public double FrameMilliseconds => (m_frameSpanTicks + CurrentSpanTicks()) * TicksToMs;

    public double TotalMilliseconds => m_totalTicks * TicksToMs;

    public double LastFrameMilliseconds { get; private set; }
    // Only updates per UpdateFrequency
    public double DisplayedMilliseconds { get; private set; }

    public override List<ProfilerPath> Profilers { get; } = [];

    public void Start()
    {
        m_stopwatch.Start();
    }

    public void Stop(bool recordDisplay = true)
    {
        m_stopwatch.Stop();

        // Only the span since the previous Stop is new. A timer measured once per
        // frame sees the whole frame here, and a timer measured many times per
        // frame (an entity's script scope starts and stops once per scripted
        // entity) adds each span instead of the running total each time.
        long elapsedTicks = m_stopwatch.ElapsedTicks;
        long spanTicks = elapsedTicks - m_lastStopTicks;
        m_lastStopTicks = elapsedTicks;
        m_frameSpanTicks += spanTicks;
        m_totalTicks += spanTicks;

        LastFrameMilliseconds = FrameMilliseconds;

        if (recordDisplay && ElapsedMilliseconds - m_lastElapsed >= UpdateFrequency.Milliseconds)
        {
            DisplayedMilliseconds = FrameMilliseconds;
            m_lastElapsed = ElapsedMilliseconds;
        }
    }

    /// <summary>The span that is running right now, so a read while the timer is
    /// running does not ignore it.</summary>
    private long CurrentSpanTicks() =>
        m_stopwatch.IsRunning ? m_stopwatch.ElapsedTicks - m_lastStopTicks : 0;

    internal void Reset()
    {
        m_stopwatch.Reset();
        m_frameSpanTicks = 0;
        m_lastStopTicks = 0;
    }

    public void Clear()
    {
        Reset();
        Stop();
        DisplayedMilliseconds = 0;
        LastFrameMilliseconds = 0;
    }

    public override string ToString() => $"Frame = {FrameMilliseconds:0.######} ms, LastFrame = {LastFrameMilliseconds:0.######} Total = {TotalMilliseconds:0.####} ms";
}
