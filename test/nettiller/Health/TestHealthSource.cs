// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Health;

/// <summary>
/// The source of the checks in a test: it hands out the snapshot a test wrote, stamped with the time of the clock of the test, and remembers the windows it was asked for.
/// </summary>
/// <remarks>
/// <para>
/// A check is a function of one snapshot and its options, so the numbers a test arranges are the whole input of the check. Nothing here keeps a counter: a test changes <see cref="Snapshot"/> with a <c>with</c> expression and the
/// next check reads the change. A health check service runs its checks at the same time, so the reads can come from several threads.
/// </para>
/// </remarks>
/// <param name="time">The clock of the test; a snapshot is taken at its time.</param>
internal sealed class TestHealthSource(ManualTimeProvider time) : IHealthSource
{
	private readonly ConcurrentQueue<TimeSpan> _windows = new();

	/// <summary>Gets or sets the numbers the next read returns; the capture time is that of the clock of the test.</summary>
	/// <value>A snapshot of an idle process to begin with.</value>
	public NetTillerHealthSnapshot Snapshot { get; set; } = Idle(time.GetUtcNow());

	/// <summary>Gets the windows the checks asked for, in the order of the reads.</summary>
	/// <value>One entry for each read, as they are now.</value>
	public IReadOnlyList<TimeSpan> Windows => [.. _windows];

	/// <summary>Builds the snapshot of a process that has done nothing since it started.</summary>
	/// <param name="startedAt">When the process started.</param>
	/// <returns>The snapshot, taken at the start.</returns>
	public static NetTillerHealthSnapshot Idle(DateTimeOffset startedAt) => new()
	{
		CapturedAt = startedAt,
		ActiveSessions = 0,
		ConnectAttempts = 0,
		ConnectFailures = 0,
		CommandRuns = 0,
		CommandFailures = 0,
		AbandonedCloses = 0,
		LastSuccessByDomain = new Dictionary<string, DateTimeOffset>(),
		StartedAt = startedAt,
	};

	/// <inheritdoc/>
	public NetTillerHealthSnapshot Read(TimeSpan window)
	{
		_windows.Enqueue(window);
		return Snapshot with { CapturedAt = time.GetUtcNow() };
	}
}
