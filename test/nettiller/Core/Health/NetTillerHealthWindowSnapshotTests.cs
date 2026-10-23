// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Tests of the public read path of the health numbers: the snapshot that takes a window, what it carries besides the totals (the session pool, the device slots, the events of the window, the start of the process, the last
/// failure of each credential domain), and the name a credential domain is counted under.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerHealthWindowSnapshotTests
{
	private readonly ManualTimeProvider _time = new();

	private readonly NetTillerHealthCounters _counters;

	private readonly NetTillerHealth _health;

	/// <summary>Initializes a new instance of the <see cref="NetTillerHealthWindowSnapshotTests"/> class.</summary>
	public NetTillerHealthWindowSnapshotTests()
	{
		_counters = new NetTillerHealthCounters(_time);
		_health = new NetTillerHealth(_counters, _time);
	}

	/// <summary>Records a different number of each kind of event that a window counts, so that a member that reads another kind's count shows.</summary>
	private void RecentEvents()
	{
		_counters.CloseAbandoned();
		for (int i = 0; i < 2; i++)
		{
			_counters.PoolHit();
		}

		for (int i = 0; i < 3; i++)
		{
			_counters.PoolHealthCheckFailed();
			_counters.Leases.Busy();
			_counters.Leases.Busy();
		}

		for (int i = 0; i < 5; i++)
		{
			_counters.Leases.Lost();
		}
	}

	#region The events of the window

	/// <summary>
	/// Verifies that the abandoned closes of the window are counted and the older ones forgotten, and that the total next to them never forgets: the last second of the five-minute window still counts and the window itself no longer does.
	/// </summary>
	/// <param name="seconds">The time that passed since the events.</param>
	/// <param name="inWindow">Whether the five-minute window still holds the events.</param>
	[Theory]
	[InlineData(0, true)]
	[InlineData(290, true)]
	[InlineData(300, false)]
	[InlineData(7200, false)]
	public void GetSnapshot_WithAWindow_CountsTheClosesAbandonedWithinIt(int seconds, bool inWindow)
	{
		// Arrange
		RecentEvents();
		_time.Advance(TimeSpan.FromSeconds(seconds));

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(inWindow ? 1 : 0, snapshot.AbandonedClosesWithin);
		Assert.Equal(1, snapshot.AbandonedCloses);
	}

	/// <summary>
	/// Verifies that the reuses of pooled sessions that answered of the window are counted and the older ones forgotten, and that the total next to them never forgets: the last second of the five-minute window still counts and the window itself no longer does.
	/// </summary>
	/// <param name="seconds">The time that passed since the events.</param>
	/// <param name="inWindow">Whether the five-minute window still holds the events.</param>
	[Theory]
	[InlineData(0, true)]
	[InlineData(290, true)]
	[InlineData(300, false)]
	[InlineData(7200, false)]
	public void GetSnapshot_WithAWindow_CountsThePooledSessionsThatAnsweredWithinIt(int seconds, bool inWindow)
	{
		// Arrange
		RecentEvents();
		_time.Advance(TimeSpan.FromSeconds(seconds));

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(inWindow ? 2 : 0, snapshot.PoolHitsWithin);
		Assert.Equal(2, snapshot.Pool.Hits);
	}

	/// <summary>
	/// Verifies that the pooled sessions that did not answer of the window are counted and the older ones forgotten, and that the total next to them never forgets: the last second of the five-minute window still counts and the window itself no longer does.
	/// </summary>
	/// <param name="seconds">The time that passed since the events.</param>
	/// <param name="inWindow">Whether the five-minute window still holds the events.</param>
	[Theory]
	[InlineData(0, true)]
	[InlineData(290, true)]
	[InlineData(300, false)]
	[InlineData(7200, false)]
	public void GetSnapshot_WithAWindow_CountsThePooledSessionsThatDidNotAnswerWithinIt(int seconds, bool inWindow)
	{
		// Arrange
		RecentEvents();
		_time.Advance(TimeSpan.FromSeconds(seconds));

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(inWindow ? 3 : 0, snapshot.PoolFailuresWithin);
		Assert.Equal(3, snapshot.Pool.HealthCheckFailures);
	}

	/// <summary>
	/// Verifies that the busy rejections of the window are counted and the older ones forgotten, and that the total next to them never forgets: the last second of the five-minute window still counts and the window itself no longer does.
	/// </summary>
	/// <param name="seconds">The time that passed since the events.</param>
	/// <param name="inWindow">Whether the five-minute window still holds the events.</param>
	[Theory]
	[InlineData(0, true)]
	[InlineData(290, true)]
	[InlineData(300, false)]
	[InlineData(7200, false)]
	public void GetSnapshot_WithAWindow_CountsTheBusyRejectionsWithinIt(int seconds, bool inWindow)
	{
		// Arrange
		RecentEvents();
		_time.Advance(TimeSpan.FromSeconds(seconds));

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(inWindow ? 6 : 0, snapshot.Leases.BusyInWindow);
		Assert.Equal(6, snapshot.Leases.BusyRejections);
	}

	/// <summary>
	/// Verifies that the lost leases of the window are counted and the older ones forgotten, and that the total next to them never forgets: the last second of the five-minute window still counts and the window itself no longer does.
	/// </summary>
	/// <param name="seconds">The time that passed since the events.</param>
	/// <param name="inWindow">Whether the five-minute window still holds the events.</param>
	[Theory]
	[InlineData(0, true)]
	[InlineData(290, true)]
	[InlineData(300, false)]
	[InlineData(7200, false)]
	public void GetSnapshot_WithAWindow_CountsTheLostLeasesWithinIt(int seconds, bool inWindow)
	{
		// Arrange
		RecentEvents();
		_time.Advance(TimeSpan.FromSeconds(seconds));

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(inWindow ? 5 : 0, snapshot.Leases.LostInWindow);
		Assert.Equal(5, snapshot.Leases.LostLeases);
	}

	/// <summary>
	/// Verifies that a longer window keeps what a shorter one has forgotten.
	/// </summary>
	[Fact]
	public void GetSnapshot_WithALongerWindow_StillSeesTheEarlierEvents()
	{
		// Arrange
		RecentEvents();
		_time.Advance(TimeSpan.FromMinutes(6));

		// Act
		NetTillerHealthSnapshot shorter = _health.GetSnapshot(TimeSpan.FromMinutes(5));
		NetTillerHealthSnapshot longer = _health.GetSnapshot(TimeSpan.FromMinutes(10));

		// Assert
		Assert.Equal(0, shorter.AbandonedClosesWithin);
		Assert.Equal(1, longer.AbandonedClosesWithin);
		Assert.Equal(2, longer.PoolHitsWithin);
		Assert.Equal(3, longer.PoolFailuresWithin);
		Assert.Equal(6, longer.Leases.BusyInWindow);
		Assert.Equal(5, longer.Leases.LostInWindow);
	}

	/// <summary>
	/// Verifies that a window beyond the one hour the counters keep reads the hour, and that the events older than that are gone.
	/// </summary>
	[Fact]
	public void GetSnapshot_WithAWindowBeyondWhatTheCountersKeep_ReadsTheLongestWindow()
	{
		// Arrange
		_counters.CloseAbandoned();
		_time.Advance(TimeSpan.FromMinutes(59));
		NetTillerHealthSnapshot within = _health.GetSnapshot(TimeSpan.FromDays(100));
		_time.Advance(TimeSpan.FromMinutes(2));

		// Act
		NetTillerHealthSnapshot beyond = _health.GetSnapshot(TimeSpan.FromDays(100));

		// Assert
		Assert.Equal(1, within.AbandonedClosesWithin);
		Assert.Equal(0, beyond.AbandonedClosesWithin);
		Assert.Equal(1, beyond.AbandonedCloses);
	}

	/// <summary>
	/// Verifies that a window of one hour or longer reads the hour, down to the longest window a <see cref="TimeSpan"/> can hold, and that a window of one tick less still reaches the whole hour: the events of 3590 seconds ago are counted and those of 3600 seconds ago are not.
	/// </summary>
	/// <param name="ticks">The ticks of the window: the longest a <see cref="TimeSpan"/> holds, one tick above the hour, the hour and one tick below it.</param>
	[Theory]
	[InlineData(long.MaxValue)]
	[InlineData(36_000_000_001L)]
	[InlineData(36_000_000_000L)]
	[InlineData(35_999_999_999L)]
	public void GetSnapshot_WithAWindowOfTheHourOrLonger_ReadsTheHour(long ticks)
	{
		// Arrange
		_counters.CloseAbandoned();
		_time.Advance(TimeSpan.FromSeconds(3590));
		NetTillerHealthSnapshot within = _health.GetSnapshot(TimeSpan.FromTicks(ticks));
		_time.Advance(TimeSpan.FromSeconds(10));

		// Act
		NetTillerHealthSnapshot beyond = _health.GetSnapshot(TimeSpan.FromTicks(ticks));

		// Assert
		Assert.Equal(1, within.AbandonedClosesWithin);
		Assert.Equal(0, beyond.AbandonedClosesWithin);
		Assert.Equal(1, beyond.AbandonedCloses);
	}

	/// <summary>
	/// Verifies that a window that is not longer than nothing, or is negative, reads the shortest window, the current ten seconds.
	/// </summary>
	/// <param name="ticks">The ticks of the window.</param>
	[Theory]
	[InlineData(0L)]
	[InlineData(-1L)]
	public void GetSnapshot_WithAWindowOfNoLength_ReadsTheCurrentTenSeconds(long ticks)
	{
		// Arrange
		_counters.CloseAbandoned();
		NetTillerHealthSnapshot now = _health.GetSnapshot(TimeSpan.FromTicks(ticks));
		_time.Advance(TimeSpan.FromSeconds(10));

		// Act
		NetTillerHealthSnapshot later = _health.GetSnapshot(TimeSpan.FromTicks(ticks));

		// Assert
		Assert.Equal(1, now.AbandonedClosesWithin);
		Assert.Equal(0, later.AbandonedClosesWithin);
	}

	/// <summary>
	/// Verifies that a snapshot taken without a window reads the longest window the counters keep, one hour, so that it carries every event that is still remembered.
	/// </summary>
	[Fact]
	public void GetSnapshot_WithoutAWindow_ReadsTheLongestWindowTheCountersKeep()
	{
		// Arrange
		RecentEvents();
		_time.Advance(TimeSpan.FromMinutes(59));
		NetTillerHealthSnapshot within = _health.GetSnapshot();
		_time.Advance(TimeSpan.FromMinutes(2));

		// Act
		NetTillerHealthSnapshot beyond = _health.GetSnapshot();

		// Assert
		Assert.Equal(1, within.AbandonedClosesWithin);
		Assert.Equal(2, within.PoolHitsWithin);
		Assert.Equal(3, within.PoolFailuresWithin);
		Assert.Equal(6, within.Leases.BusyInWindow);
		Assert.Equal(5, within.Leases.LostInWindow);
		Assert.Equal(0, beyond.AbandonedClosesWithin);
		Assert.Equal(0, beyond.PoolHitsWithin);
		Assert.Equal(0, beyond.PoolFailuresWithin);
		Assert.Equal(0, beyond.Leases.BusyInWindow);
		Assert.Equal(0, beyond.Leases.LostInWindow);
	}

	#endregion

	#region The pool, the device slots and the start

	/// <summary>
	/// Verifies that the snapshot carries the counts of the session pool as the counters hold them, each in its own member.
	/// </summary>
	[Fact]
	public void GetSnapshot_ReportsTheCountsOfTheSessionPool()
	{
		// Arrange
		_counters.PoolIdleChanged(3);
		_counters.PoolInUseChanged(2);
		_counters.PoolHit();
		_counters.PoolHit();
		_counters.PoolMiss();
		_counters.PoolEvicted();
		_counters.PoolDiscarded();
		_counters.PoolDiscarded();
		_counters.PoolHealthCheckFailed();

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(new NetTillerPoolCounts(Idle: 3, InUse: 2, Hits: 2, Misses: 1, Evictions: 1, Discards: 2, HealthCheckFailures: 1), snapshot.Pool);
		Assert.Equal(2, snapshot.PoolHitsWithin);
		Assert.Equal(1, snapshot.PoolFailuresWithin);
	}

	/// <summary>
	/// Verifies that the snapshot carries the counts of the device slots as the lease observer holds them, with the time since the last grant or release taken from the clock of the service.
	/// </summary>
	[Fact]
	public void GetSnapshot_ReportsTheCountsOfTheDeviceSlots()
	{
		// Arrange
		_counters.Leases.Granted("device-a", 2, 1);
		_counters.Leases.WaitStarted();
		_time.Advance(TimeSpan.FromSeconds(30));

		// Act
		NetTillerLeaseCounts leases = _health.GetSnapshot(TimeSpan.FromMinutes(5)).Leases;

		// Assert
		Assert.Equal(new NetTillerLeaseCounts(Devices: 1, DevicesAtCapacity: 0, HeldSlots: 1, CapacitySlots: 2, Waiters: 1, Granted: 1, BusyRejections: 0, LostLeases: 0, BusyInWindow: 0, LostInWindow: 0, SinceProgress: TimeSpan.FromSeconds(30)), leases);
	}

	/// <summary>
	/// Verifies that the snapshot says when the counters started, which is when the telemetry of the process did, and that it is not the time of the snapshot.
	/// </summary>
	[Fact]
	public void GetSnapshot_ReportsWhenTheCountersStarted()
	{
		// Arrange
		DateTimeOffset started = _time.GetUtcNow();
		_time.Advance(TimeSpan.FromHours(2));

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(started, snapshot.StartedAt);
		Assert.Equal(started + TimeSpan.FromHours(2), snapshot.CapturedAt);
	}

	#endregion

	#region The credential domains

	/// <summary>
	/// Verifies that the snapshot lists the last failure of each credential domain next to its last success, leaves out a domain that never failed, and leaves out the outcomes that say nothing about the domain.
	/// </summary>
	[Fact]
	public void GetSnapshot_ListsTheLastFailureOfEachDomainThatFailed()
	{
		// Arrange
		DateTimeOffset start = _time.GetUtcNow();
		_counters.NoteSuccess("lab");
		_counters.NoteSuccess("steady");
		_time.Advance(TimeSpan.FromMinutes(1));
		_counters.NoteFailure("lab", NetTillerTelemetryNames.OUTCOME_CONNECT);
		_counters.NoteFailure(null, NetTillerTelemetryNames.OUTCOME_AUTH);
		_counters.NoteFailure("quiet", NetTillerTelemetryNames.OUTCOME_CANCELED);
		_time.Advance(TimeSpan.FromMinutes(1));
		_counters.NoteFailure("lab", NetTillerTelemetryNames.OUTCOME_READ_TIMEOUT);

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(2, snapshot.LastFailureByDomain.Count);
		Assert.Equal(start + TimeSpan.FromMinutes(2), snapshot.LastFailureByDomain["lab"]);
		Assert.Equal(start + TimeSpan.FromMinutes(1), snapshot.LastFailureByDomain["default"]);
		Assert.Equal(2, snapshot.LastSuccessByDomain.Count);
		Assert.Equal(start, snapshot.LastSuccessByDomain["lab"]);
		Assert.Equal(start, snapshot.LastSuccessByDomain["steady"]);
	}

	/// <summary>
	/// Verifies that a failure of a domain beyond the limit of named domains is listed under <c>other</c>, as its success is, so that the map stays as small as the limit says.
	/// </summary>
	[Fact]
	public void GetSnapshot_WithMoreDomainsThanTheLimit_ListsTheFailuresOfTheRestUnderOther()
	{
		// Arrange
		for (int i = 0; i < 33; i++)
		{
			_counters.NoteFailure($"domain-{i}", NetTillerTelemetryNames.OUTCOME_CONNECT);
		}

		// Act
		NetTillerHealthSnapshot snapshot = _health.GetSnapshot(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(33, snapshot.LastFailureByDomain.Count);
		Assert.Contains("domain-31", snapshot.LastFailureByDomain.Keys);
		Assert.DoesNotContain("domain-32", snapshot.LastFailureByDomain.Keys);
		Assert.Contains("other", snapshot.LastFailureByDomain.Keys);
	}

	/// <summary>
	/// Verifies the name that a credential domain is counted under: the name itself when it is a plain name, <c>default</c> for none and <c>other</c> for a name of another shape.
	/// </summary>
	/// <param name="domain">The service key, or <see langword="null"/>.</param>
	/// <param name="expected">The name it is counted under.</param>
	[Theory]
	[InlineData(null, "default")]
	[InlineData("", "default")]
	[InlineData("   ", "default")]
	[InlineData("default", "default")]
	[InlineData("lab", "lab")]
	[InlineData("Lab-1.eu:west_2", "Lab-1.eu:west_2")]
	[InlineData("two words", "other")]
	[InlineData("café", "other")]
	[InlineData("slash/key", "other")]
	public void BoundDomain_NamesThePlainNamesAndBoundsTheRest(string? domain, string expected) => Assert.Equal(expected, NetTillerHealth.BoundDomain(domain));

	/// <summary>
	/// Verifies that a name of 64 characters is a plain name and a name of 65 is counted under <c>other</c>.
	/// </summary>
	[Fact]
	public void BoundDomain_LimitsTheLengthOfAName()
	{
		// Arrange
		string longest = new('a', 64);
		string tooLong = new('a', 65);

		// Act and Assert
		Assert.Equal(longest, NetTillerHealth.BoundDomain(longest));
		Assert.Equal("other", NetTillerHealth.BoundDomain(tooLong));
	}

	#endregion
}
