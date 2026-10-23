// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Health;

/// <summary>
/// Tests of what <see cref="NetTillerHealthCounters"/> keeps for the health checks: the failures and successes of a credential domain, the recent window of the events a check judges, and the bound on the domains.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerHealthCountersTests
{
	private readonly ManualTimeProvider _time = new();

	private NetTillerHealthCounters NewCounters() => new(_time);

	/// <summary>
	/// Verifies that a domain nobody used has neither a success nor a failure.
	/// </summary>
	[Fact]
	public void DomainActivity_OfADomainThatDidNothing_IsZero()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();

		// Act
		(long success, long failure) = counters.DomainActivity("lab");

		// Assert
		Assert.Equal(0, success);
		Assert.Equal(0, failure);
	}

	/// <summary>
	/// Verifies that the last success and the last failure are kept apart for each domain, from the injected clock, and that the default domain is the one without a key.
	/// </summary>
	[Fact]
	public void DomainActivity_KeepsTheLastSuccessAndTheLastFailureOfEachDomain()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		long start = _time.GetUtcNow().UtcTicks;

		// Act
		counters.NoteSuccess("lab");
		_time.Advance(TimeSpan.FromMinutes(1));
		counters.NoteFailure("lab", NetTillerTelemetryNames.OUTCOME_CONNECT);
		counters.NoteFailure(null, NetTillerTelemetryNames.OUTCOME_AUTH);
		_time.Advance(TimeSpan.FromMinutes(1));
		counters.NoteSuccess("lab");

		// Assert
		Assert.Equal((start + TimeSpan.FromMinutes(2).Ticks, start + TimeSpan.FromMinutes(1).Ticks), counters.DomainActivity("lab"));
		Assert.Equal((0L, start + TimeSpan.FromMinutes(1).Ticks), counters.DomainActivity(null));
		Assert.Equal((0L, start + TimeSpan.FromMinutes(1).Ticks), counters.DomainActivity("default"));
		Assert.Equal((0L, 0L), counters.DomainActivity("other-domain"));
	}

	/// <summary>
	/// Verifies that the outcomes that say nothing about whether a domain can reach and operate its devices are not failures of the domain.
	/// </summary>
	/// <param name="outcome">The outcome of the operation.</param>
	[Theory]
	[InlineData(NetTillerTelemetryNames.OUTCOME_CANCELED)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_BUSY)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_UNSUPPORTED)]
	public void NoteFailure_IgnoresTheOutcomesThatAreNotAFailureOfTheDomain(string outcome)
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();

		// Act
		counters.NoteFailure("lab", outcome);

		// Assert
		Assert.Equal((0L, 0L), counters.DomainActivity("lab"));
	}

	/// <summary>
	/// Verifies that every other outcome is a failure of the domain.
	/// </summary>
	/// <param name="outcome">The outcome of the operation.</param>
	[Theory]
	[InlineData(NetTillerTelemetryNames.OUTCOME_AUTH)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_HOST_KEY)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_CONNECT_TIMEOUT)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_CONNECT)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_READ_TIMEOUT)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_PROMPT)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_CONFIG)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_TRANSFER)]
	[InlineData(NetTillerTelemetryNames.OUTCOME_ERROR)]
	public void NoteFailure_RecordsEveryOtherOutcome(string outcome)
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();

		// Act
		counters.NoteFailure("lab", outcome);

		// Assert
		Assert.NotEqual(0, counters.DomainActivity("lab").Failure);
	}

	/// <summary>
	/// Verifies that a domain that only failed is not listed as a success in the public snapshot, but still counts against the limit of named domains.
	/// </summary>
	[Fact]
	public void Snapshot_DoesNotListADomainThatOnlyFailed()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		NetTillerHealth health = new(counters, _time);

		// Act
		counters.NoteFailure("lab", NetTillerTelemetryNames.OUTCOME_CONNECT);
		counters.NoteSuccess("prod");
		NetTillerHealthSnapshot snapshot = health.GetSnapshot();

		// Assert
		Assert.Equal(["prod"], snapshot.LastSuccessByDomain.Keys);
	}

	/// <summary>
	/// Verifies that the domains are bounded for failures too: a named domain beyond the limit is noted, and read, under <c>other</c>.
	/// </summary>
	[Fact]
	public void NoteFailure_BeyondTheLimitOfNamedDomains_IsNotedUnderOther()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		for (int index = 0; index < NetTillerHealth.MAX_CREDENTIAL_DOMAINS; index++)
		{
			counters.NoteFailure($"domain-{index}", NetTillerTelemetryNames.OUTCOME_CONNECT);
		}

		// Act
		counters.NoteFailure("one-too-many", NetTillerTelemetryNames.OUTCOME_CONNECT);

		// Assert
		long other = counters.DomainActivity("other").Failure;
		Assert.NotEqual(0, other);
		Assert.Equal(other, counters.DomainActivity("one-too-many").Failure);
		Assert.NotEqual(0, counters.DomainActivity("domain-0").Failure);
		Assert.Equal(other, counters.DomainActivity("not a valid name!").Failure);
	}

	/// <summary>
	/// Verifies that the abandoned closes of the window are counted apart from the total, and forgotten once the window has passed.
	/// </summary>
	[Fact]
	public void AbandonedClosesWithin_CountsOnlyTheWindow()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		NetTillerHealth health = new(counters, _time);
		counters.CloseAbandoned();
		counters.CloseAbandoned();
		_time.Advance(TimeSpan.FromMinutes(10));
		counters.CloseAbandoned();

		// Act
		long recent = counters.AbandonedClosesWithin(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(1, recent);
		Assert.Equal(3, health.GetSnapshot().AbandonedCloses);
	}

	/// <summary>
	/// Verifies that the reuses of pooled sessions of the window are counted apart for those that worked and those that did not answer.
	/// </summary>
	[Fact]
	public void PoolReusesWithin_CountsTheReusesThatWorkedAndThoseThatFailed()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		counters.PoolHit();
		counters.PoolHit();
		counters.PoolHealthCheckFailed();
		_time.Advance(TimeSpan.FromMinutes(10));
		counters.PoolHit();

		// Act
		(long hits, long failures) = counters.PoolReusesWithin(TimeSpan.FromMinutes(5));

		// Assert
		Assert.Equal(1, hits);
		Assert.Equal(0, failures);
		Assert.Equal(new NetTillerPoolCounts(0, 0, 3, 0, 0, 0, 1), counters.PoolCounts());
	}

	/// <summary>
	/// Verifies that the counters remember when they started, from the injected clock.
	/// </summary>
	[Fact]
	public void StartedAt_IsTheTimeTheCountersWereCreated()
	{
		// Arrange
		DateTimeOffset created = _time.GetUtcNow();
		NetTillerHealthCounters counters = NewCounters();

		// Act
		_time.Advance(TimeSpan.FromHours(1));

		// Assert
		Assert.Equal(created, counters.StartedAt);
	}
}
