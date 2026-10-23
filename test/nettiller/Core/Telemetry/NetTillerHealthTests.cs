// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Telemetry;

/// <summary>
/// Tests of <see cref="NetTillerHealth"/> and its counters: the snapshot of a fresh service, the totals, the last success, the bound on credential domains, concurrency, and the absence of any host dependency.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerHealthTests
{
	private readonly ManualTimeProvider _time = new();

	private NetTillerHealthCounters NewCounters() => new(_time);

	/// <summary>
	/// Verifies the snapshot of a service that has done nothing.
	/// </summary>
	[Fact]
	public void GetSnapshot_OfAFreshService_IsAllZero()
	{
		// Arrange
		NetTillerHealth health = new(NewCounters(), _time);

		// Act
		NetTillerHealthSnapshot snapshot = health.GetSnapshot();

		// Assert
		Assert.Equal(_time.GetUtcNow(), snapshot.CapturedAt);
		Assert.Equal(0, snapshot.ActiveSessions);
		Assert.Equal(0, snapshot.ConnectAttempts);
		Assert.Equal(0, snapshot.ConnectFailures);
		Assert.Equal(0, snapshot.CommandRuns);
		Assert.Equal(0, snapshot.CommandFailures);
		Assert.Equal(0, snapshot.AbandonedCloses);
		Assert.Null(snapshot.LastSuccessAt);
		Assert.Empty(snapshot.LastSuccessByDomain);
	}

	/// <summary>
	/// Verifies the totals after a mix of events, and that a snapshot is a copy that does not change afterwards.
	/// </summary>
	[Fact]
	public void GetSnapshot_CountsTheEvents_AndIsACopy()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		NetTillerHealth health = new(counters, _time);

		// Act
		counters.ConnectStarted();
		counters.ConnectStarted();
		counters.ConnectFailed();
		counters.CommandStarted();
		counters.CommandFailed();
		counters.SessionOpened();
		counters.SessionOpened();
		counters.SessionClosed();
		counters.CloseAbandoned();
		NetTillerHealthSnapshot before = health.GetSnapshot();
		counters.ConnectStarted();
		NetTillerHealthSnapshot after = health.GetSnapshot();

		// Assert
		Assert.Equal(2, before.ConnectAttempts);
		Assert.Equal(1, before.ConnectFailures);
		Assert.Equal(1, before.CommandRuns);
		Assert.Equal(1, before.CommandFailures);
		Assert.Equal(1, before.ActiveSessions);
		Assert.Equal(1, before.AbandonedCloses);
		Assert.Equal(3, after.ConnectAttempts);
	}

	/// <summary>
	/// Verifies that the last success is tracked overall and per credential domain, from the injected clock.
	/// </summary>
	[Fact]
	public void NoteSuccess_TracksTheLastSuccessOverallAndPerDomain()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		NetTillerHealth health = new(counters, _time);
		DateTimeOffset first = _time.GetUtcNow();

		// Act
		counters.NoteSuccess(null);
		_time.Advance(TimeSpan.FromMinutes(5));
		counters.NoteSuccess("lab");
		_time.Advance(TimeSpan.FromMinutes(5));
		counters.NoteSuccess("default");
		NetTillerHealthSnapshot snapshot = health.GetSnapshot();

		// Assert
		Assert.Equal(first.AddMinutes(10), snapshot.LastSuccessAt);
		Assert.Equal(2, snapshot.LastSuccessByDomain.Count);
		Assert.Equal(first.AddMinutes(10), snapshot.LastSuccessByDomain["default"]);
		Assert.Equal(first.AddMinutes(5), snapshot.LastSuccessByDomain["lab"]);
	}

	/// <summary>
	/// Verifies that the map of domains is bounded: names of another shape and domains beyond the limit count under <c>other</c>, so a caller cannot grow it.
	/// </summary>
	[Fact]
	public void NoteSuccess_BoundsTheNumberOfDomains()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		NetTillerHealth health = new(counters, _time);

		// Act
		for (int index = 0; index < 500; index++)
		{
			counters.NoteSuccess($"domain-{index}");
		}

		counters.NoteSuccess("not a valid name!");
		counters.NoteSuccess(new string('x', 65));
		counters.NoteSuccess("   ");
		NetTillerHealthSnapshot snapshot = health.GetSnapshot();

		// Assert
		Assert.True(snapshot.LastSuccessByDomain.Count <= NetTillerHealth.MAX_CREDENTIAL_DOMAINS + 2);
		Assert.True(snapshot.LastSuccessByDomain.ContainsKey("other"));
		Assert.True(snapshot.LastSuccessByDomain.ContainsKey("default"));
		Assert.DoesNotContain("not a valid name!", snapshot.LastSuccessByDomain.Keys);
		Assert.Contains("domain-0", snapshot.LastSuccessByDomain.Keys);
		Assert.DoesNotContain("domain-499", snapshot.LastSuccessByDomain.Keys);
	}

	/// <summary>
	/// Verifies how credential domain names are bounded.
	/// </summary>
	/// <param name="domain">The name as given.</param>
	/// <param name="expected">The name used.</param>
	[Theory]
	[InlineData(null, "default")]
	[InlineData("", "default")]
	[InlineData("lab", "lab")]
	[InlineData("NetTiller:Lab", "NetTiller:Lab")]
	[InlineData("a.b-c_d", "a.b-c_d")]
	[InlineData("with space", "other")]
	[InlineData("path/seg", "other")]
	[InlineData("new\nline", "other")]
	public void BoundDomain_KeepsASafeShapeAndFallsBackForTheRest(string? domain, string expected) =>
		Assert.Equal(expected, NetTillerHealthCounters.BoundDomain(domain));

	/// <summary>
	/// Verifies that concurrent updates are not lost.
	/// </summary>
	[Fact]
	public async Task Counters_UnderConcurrentUpdates_LoseNothing()
	{
		// Arrange
		NetTillerHealthCounters counters = NewCounters();
		NetTillerHealth health = new(counters, _time);
		const int Workers = 8;
		const int PerWorker = 5000;

		// Act
		await Task.WhenAll(Enumerable.Range(0, Workers).Select(worker => Task.Run(
			() =>
			{
				for (int index = 0; index < PerWorker; index++)
				{
					counters.CommandStarted();
					counters.SessionOpened();
					counters.SessionClosed();
					counters.NoteSuccess($"d{worker}");
				}
			},
			TestContext.Current.CancellationToken)));
		NetTillerHealthSnapshot snapshot = health.GetSnapshot();

		// Assert
		Assert.Equal(Workers * PerWorker, snapshot.CommandRuns);
		Assert.Equal(0, snapshot.ActiveSessions);
		Assert.Equal(Workers, snapshot.LastSuccessByDomain.Count);
	}

	/// <summary>
	/// Verifies that Core stays free of ASP.NET Core, of the hosting packages and of every health check package: the checks, and the abstractions package that holds the types a check is written against, belong to the health package,
	/// and a host adds the checks to its own health check service.
	/// </summary>
	[Fact]
	public void CoreAssembly_ReferencesNoAspNetCoreNoHostingAndNoHealthCheckPackage()
	{
		// Arrange
		string[] references = [.. typeof(NetTillerHealth).Assembly.GetReferencedAssemblies().Select(static reference => reference.Name ?? string.Empty)];

		// Act
		IEnumerable<string> offenders = references.Where(static name =>
			name.StartsWith("Microsoft.AspNetCore", StringComparison.Ordinal)
			|| name.StartsWith("Microsoft.Extensions.Hosting", StringComparison.Ordinal)
			|| name.Contains("HealthChecks", StringComparison.Ordinal));

		// Assert
		Assert.Contains("Microsoft.Extensions.Options", references);
		Assert.Empty(offenders);
	}

	/// <summary>
	/// Verifies that the telemetry hub wires one set of counters into the metrics and the health, so that recording a metric is recording the health.
	/// </summary>
	[Fact]
	public void NetTillerTelemetry_FeedsTheHealthFromItsMetrics()
	{
		// Arrange
		using TelemetryMeterFactory factory = new();
		NetTillerTelemetry telemetry = new(factory, _time);

		// Act
		telemetry.Metrics.ConnectStarted("linux");
		telemetry.Metrics.SessionOpened("linux");
		NetTillerHealthSnapshot snapshot = telemetry.Health.GetSnapshot();

		// Assert
		Assert.Equal(1, snapshot.ConnectAttempts);
		Assert.Equal(1, snapshot.ActiveSessions);
		Assert.Same(telemetry.Metrics.Meter, telemetry.Meter);
		Assert.Equal(_time.GetUtcNow(), snapshot.CapturedAt);
	}
}
