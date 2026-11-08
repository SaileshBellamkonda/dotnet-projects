// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Integration.NetTiller.DTFx;

/// <summary>
/// Records the moments the test process stood still, so a failed run can say whether it was starved and by what. One dedicated thread wakes every 100 milliseconds and notes how late it
/// woke, and queues a trivial work item on the thread pool and notes how long that waited. A late wake of the dedicated thread is a stall of the process (CPU, memory pressure, a garbage
/// collection); a late work item with a punctual thread is a starved pool; neither is a race in the code under test. The thread sleeps between ticks, so the recorder adds no load.
/// Readings that follow each other within a second are one episode.
/// </summary>
internal static class StallRecorder
{
	private const int TICK_MILLISECONDS = 100;

	private const double THRESHOLD_MILLISECONDS = 500;

	private const int CAPACITY = 500;

	private static readonly TimeSpan _episodeGap = TimeSpan.FromSeconds(1);

	private static readonly Lock _gate = new();

	private static readonly List<Episode> _episodes = [];

	private static readonly Lazy<bool> _started = new(Start);

	/// <summary>Starts the recorder, once for the process; later calls do nothing.</summary>
	public static void EnsureStarted() => _ = _started.Value;

	/// <summary>Describes the stalls that ended inside a window, oldest first, each as a log line (the time it ended at, then what lagged, for how long and how much).</summary>
	/// <param name="from">The start of the window, UTC.</param>
	/// <param name="to">The end of the window, UTC.</param>
	/// <returns>One line per episode, in the format of <see cref="CapturingLoggerProvider"/>.</returns>
	public static IReadOnlyList<string> Describe(DateTime from, DateTime to)
	{
		lock (_gate)
		{
			return [.. _episodes.Where(episode => episode.EndedAt >= from && episode.StartedAt <= to).Select(static episode => string.Create(
				CultureInfo.InvariantCulture,
				$"{episode.EndedAt:HH:mm:ss.fff} [Stall] {episode.Kind} lagged up to {episode.MaxLagMilliseconds:F0} ms since {episode.StartedAt:HH:mm:ss.fff}; pool threads up to {episode.MaxThreads}, queued items up to {episode.MaxPending}, collections gen0 {episode.Gen0}, gen1 {episode.Gen1}, gen2 {episode.Gen2} (counts at the end)"))];
		}
	}

	/// <summary>Describes the process now as a log line: how long it has run, how long the garbage collector has paused it, how many collections ran, the thread pool, and the cores of the machine.</summary>
	/// <returns>One line, in the format of <see cref="CapturingLoggerProvider"/>.</returns>
	public static string Process()
	{
		DateTime now = DateTime.UtcNow;
		TimeSpan uptime = now - System.Diagnostics.Process.GetCurrentProcess().StartTime.ToUniversalTime();
		return string.Create(
			CultureInfo.InvariantCulture,
			$"{now:HH:mm:ss.fff} [Process] up {uptime.TotalSeconds:F1} s; the garbage collector paused it {GC.GetTotalPauseDuration().TotalMilliseconds:F0} ms in all ({GC.CollectionCount(0)}/{GC.CollectionCount(1)}/{GC.CollectionCount(2)} collections of gen0/gen1/gen2); pool threads {ThreadPool.ThreadCount}, queued items {ThreadPool.PendingWorkItemCount}; {Environment.ProcessorCount} cores");
	}

	private static bool Start()
	{
		Thread thread = new(Tick) { IsBackground = true, Name = nameof(StallRecorder) };
		thread.Start();
		return true;
	}

	private static void Tick()
	{
		long last = Stopwatch.GetTimestamp();
		while (true)
		{
			Thread.Sleep(TICK_MILLISECONDS);
			long now = Stopwatch.GetTimestamp();
			double lag = Stopwatch.GetElapsedTime(last, now).TotalMilliseconds - TICK_MILLISECONDS;
			last = now;
			if (lag > THRESHOLD_MILLISECONDS)
			{
				Record("thread", lag);
			}

			long queued = now;
			_ = ThreadPool.UnsafeQueueUserWorkItem(
				_ =>
				{
					double waited = Stopwatch.GetElapsedTime(queued).TotalMilliseconds;
					if (waited > THRESHOLD_MILLISECONDS)
					{
						Record("pool", waited);
					}
				},
				null);
		}
	}

	private static void Record(string kind, double lagMilliseconds)
	{
		DateTime now = DateTime.UtcNow;
		int threads = ThreadPool.ThreadCount;
		long pending = ThreadPool.PendingWorkItemCount;
		lock (_gate)
		{
			Episode? open = _episodes.LastOrDefault(episode => episode.Kind == kind);
			if (open is not null && now - open.EndedAt <= _episodeGap)
			{
				open.EndedAt = now;
				open.MaxLagMilliseconds = Math.Max(open.MaxLagMilliseconds, lagMilliseconds);
				open.MaxThreads = Math.Max(open.MaxThreads, threads);
				open.MaxPending = Math.Max(open.MaxPending, pending);
				(open.Gen0, open.Gen1, open.Gen2) = (GC.CollectionCount(0), GC.CollectionCount(1), GC.CollectionCount(2));
				return;
			}

			_episodes.Add(new Episode(kind, now.AddMilliseconds(-lagMilliseconds)) { EndedAt = now, MaxLagMilliseconds = lagMilliseconds, MaxThreads = threads, MaxPending = pending, Gen0 = GC.CollectionCount(0), Gen1 = GC.CollectionCount(1), Gen2 = GC.CollectionCount(2) });
			if (_episodes.Count > CAPACITY)
			{
				_episodes.RemoveAt(0);
			}
		}
	}

	private sealed class Episode(string kind, DateTime startedAt)
	{
		public string Kind { get; } = kind;

		public DateTime StartedAt { get; } = startedAt;

		public DateTime EndedAt { get; set; }

		public double MaxLagMilliseconds { get; set; }

		public int MaxThreads { get; set; }

		public long MaxPending { get; set; }

		public int Gen0 { get; set; }

		public int Gen1 { get; set; }

		public int Gen2 { get; set; }
	}
}
