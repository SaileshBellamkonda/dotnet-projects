// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace GoldBull.NetTiller.Health;

/// <summary>
/// Tests of <see cref="NetTillerDomainHealthCheck"/>: that only a domain that is failing now is judged, how long it may go without a success, that domains do not affect each other, and that the options of a domain are its own.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class NetTillerDomainHealthCheckTests
{
	private static readonly TimeSpan _minute = TimeSpan.FromMinutes(1);

	private static HealthCheckRig Rig(Action<NetTillerHealthOptions>? configure = null, (string Key, Action<NetTillerHealthOptions> Configure)? named = null) => new(
		o =>
		{
			o.Window = TimeSpan.FromMinutes(5);
			o.DomainDegradedAfter = TimeSpan.FromMinutes(5);
			o.DomainUnhealthyAfter = TimeSpan.FromMinutes(15);
			configure?.Invoke(o);
		},
		named);

	private static NetTillerDomainHealthCheck Check(HealthCheckRig rig, string? domain = "lab", string? optionsName = null) =>
		new(rig.Source, rig.Options, optionsName ?? domain ?? Options.DefaultName, domain);

	private static void Fail(HealthCheckRig rig, string? domain = "lab") => Note(rig, domain, success: false);

	private static void Succeed(HealthCheckRig rig, string? domain = "lab") => Note(rig, domain, success: true);

	private static void Note(HealthCheckRig rig, string? domain, bool success)
	{
		string name = NetTillerHealth.BoundDomain(domain);
		NetTillerHealthSnapshot current = rig.Source.Snapshot;
		DateTimeOffset now = rig.Time.GetUtcNow();
		rig.Source.Snapshot = success
			? current with { LastSuccessByDomain = new Dictionary<string, DateTimeOffset>(current.LastSuccessByDomain) { [name] = now } }
			: current with { LastFailureByDomain = new Dictionary<string, DateTimeOffset>(current.LastFailureByDomain) { [name] = now } };
	}

	/// <summary>
	/// Verifies that a process that has done nothing is healthy, however old it is: a domain with no failure is never judged.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfADomainThatDidNothing_IsHealthyHoweverOldTheProcessIs()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromDays(7));

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(NetTillerDomainHealthCheck.HEALTHY, result.Description);
		Assert.Null(result.Exception);
		Assert.Equal(["failing"], result.Data.Keys);
		Assert.Equal(false, result.Data["failing"]);
	}

	/// <summary>
	/// Verifies that a domain that worked and has been idle since is healthy: a last success of long ago is not a problem without a failure after it.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfADomainThatWorkedAndIsIdle_IsHealthy()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		Succeed(rig);
		rig.Time.Advance(TimeSpan.FromDays(3));

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(3L * 24 * 60 * 60, result.Data["lastSuccessAgeSeconds"]);
		Assert.False(result.Data.ContainsKey("lastFailureAgeSeconds"));
	}

	/// <summary>
	/// Verifies the limits of a domain that worked and now fails: it is healthy until the time without a success reaches the degraded limit, degraded from there, and unhealthy from the unhealthy limit, while the failures keep coming.
	/// </summary>
	/// <param name="seconds">The time since the last success, at which the domain still fails.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(60, HealthStatus.Healthy)]
	[InlineData(299, HealthStatus.Healthy)]
	[InlineData(300, HealthStatus.Degraded)]
	[InlineData(899, HealthStatus.Degraded)]
	[InlineData(900, HealthStatus.Unhealthy)]
	[InlineData(7200, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_OfAFailingDomain_GradesTheTimeWithoutASuccess(int seconds, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromHours(1));
		Succeed(rig);
		rig.Time.Advance(TimeSpan.FromSeconds(seconds - 30));
		Fail(rig);
		rig.Time.Advance(TimeSpan.FromSeconds(30));

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		string description = expected switch
		{
			HealthStatus.Unhealthy => NetTillerDomainHealthCheck.FAILING,
			HealthStatus.Degraded => NetTillerDomainHealthCheck.DEGRADED,
			_ => NetTillerDomainHealthCheck.HEALTHY,
		};
		Assert.Equal(description, result.Description);
		Assert.Equal(true, result.Data["failing"]);
		Assert.Equal((long)seconds, result.Data["lastSuccessAgeSeconds"]);
		Assert.Equal(30L, result.Data["lastFailureAgeSeconds"]);
	}

	/// <summary>
	/// Verifies that a domain that has never succeeded is measured from the start of the process.
	/// </summary>
	/// <param name="seconds">The time since the start of the process, at which the domain still fails.</param>
	/// <param name="expected">The status.</param>
	[Theory]
	[InlineData(299, HealthStatus.Healthy)]
	[InlineData(300, HealthStatus.Degraded)]
	[InlineData(900, HealthStatus.Unhealthy)]
	public async Task CheckHealthAsync_OfADomainThatNeverSucceeded_IsMeasuredFromTheStartOfTheProcess(int seconds, HealthStatus expected)
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromSeconds(seconds - 10));
		Fail(rig);
		rig.Time.Advance(TimeSpan.FromSeconds(10));

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(expected, result.Status);
		Assert.False(result.Data.ContainsKey("lastSuccessAgeSeconds"));
		Assert.Equal(true, result.Data["failing"]);
	}

	/// <summary>
	/// Verifies that a success after the failure ends the failing, however many failures came before.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_AfterASuccessFollowsTheFailures_IsHealthyAgain()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		Fail(rig);
		HealthCheckResult failing = await HealthCheckRig.Run(Check(rig));
		rig.Time.Advance(_minute);

		// Act
		Succeed(rig);
		HealthCheckResult recovered = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, failing.Status);
		Assert.Equal(HealthStatus.Healthy, recovered.Status);
		Assert.Equal(false, recovered.Data["failing"]);
	}

	/// <summary>
	/// Verifies that a failure that is older than the window no longer counts as failing: a domain that stopped being used after a failure is idle, not unhealthy for ever.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WhenTheLastFailureIsOlderThanTheWindow_IsHealthy()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		Succeed(rig);
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		Fail(rig);
		rig.Time.Advance(TimeSpan.FromMinutes(5) + TimeSpan.FromSeconds(1));

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(false, result.Data["failing"]);
	}

	/// <summary>
	/// Verifies that the failure that decides is the last one: a domain that keeps failing stays failing, however old its first failure is.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WhileTheFailuresKeepComing_StaysUnhealthy()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		Succeed(rig);
		for (int i = 0; i < 30; i++)
		{
			rig.Time.Advance(_minute);
			Fail(rig);
		}

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
	}

	/// <summary>
	/// Verifies that a domain is judged by its own successes and failures: a failing domain does not touch the check of another, nor the default domain.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_JudgesEachDomainByItsOwnActivity()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		Fail(rig, "lab");
		Succeed(rig, "prod");

		// Act
		HealthCheckResult lab = await HealthCheckRig.Run(Check(rig, "lab"));
		HealthCheckResult prod = await HealthCheckRig.Run(Check(rig, "prod"));
		HealthCheckResult defaults = await HealthCheckRig.Run(Check(rig, null));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, lab.Status);
		Assert.Equal(HealthStatus.Healthy, prod.Status);
		Assert.Equal(HealthStatus.Healthy, defaults.Status);
	}

	/// <summary>
	/// Verifies that the check of a credential domain reads the options of its own service key: the same failure is degraded under one set of limits and healthy under another.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReadsTheOptionsOfItsOwnServiceKey()
	{
		// Arrange
		using HealthCheckRig rig = Rig(named: ("lab", static o =>
		{
			o.DomainDegradedAfter = TimeSpan.FromHours(1);
			o.DomainUnhealthyAfter = TimeSpan.FromHours(2);
		}));
		rig.Time.Advance(TimeSpan.FromMinutes(6));
		Fail(rig, "lab");
		Fail(rig, "other-lab");

		// Act
		HealthCheckResult lab = await HealthCheckRig.Run(Check(rig, "lab"));
		HealthCheckResult otherLab = await HealthCheckRig.Run(Check(rig, "other-lab", Options.DefaultName));

		// Assert
		Assert.Equal(HealthStatus.Healthy, lab.Status);
		Assert.Equal(HealthStatus.Degraded, otherLab.Status);
	}

	/// <summary>
	/// Verifies that the failure status of the registration decides what an unhealthy domain is reported as.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_ReportsAnUnhealthyDomainAsTheFailureStatusOfTheRegistration()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		Fail(rig);

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig), HealthStatus.Degraded);

		// Assert
		Assert.Equal(HealthStatus.Degraded, result.Status);
		Assert.Equal(NetTillerDomainHealthCheck.FAILING, result.Description);
	}

	/// <summary>
	/// Verifies that the check asks the source for the window of its options.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_AsksTheSourceForTheWindowOfTheOptions()
	{
		// Arrange
		using HealthCheckRig rig = Rig(static o => o.Window = TimeSpan.FromMinutes(23));

		// Act
		_ = await HealthCheckRig.Run(Check(rig, "lab", Options.DefaultName));

		// Assert
		Assert.Equal([TimeSpan.FromMinutes(23)], rig.Source.Windows);
	}

	/// <summary>
	/// Verifies that a credential domain is judged by the name the counters list it under: a service key that is not a plain name shares the activity of <c>other</c>.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfAKeyThatIsNotAPlainName_ReadsTheActivityListedUnderOther()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		Fail(rig, "other");

		// Act
		HealthCheckResult odd = await HealthCheckRig.Run(Check(rig, "two words"));
		HealthCheckResult plain = await HealthCheckRig.Run(Check(rig, "lab"));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, odd.Status);
		Assert.Equal(HealthStatus.Healthy, plain.Status);
	}

	/// <summary>
	/// Verifies that a domain the counters did not name, because 32 other domains were named first, is read under <c>other</c>, where its activity was noted, and that the default domain and a domain that was named are not.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfADomainBeyondTheLimitOfNamedDomains_ReadsTheActivityListedUnderOther()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		for (int i = 0; i < 32; i++)
		{
			Succeed(rig, $"domain-{i}");
		}

		Fail(rig, "other");

		// Act
		HealthCheckResult beyond = await HealthCheckRig.Run(Check(rig, "domain-32"));
		HealthCheckResult named = await HealthCheckRig.Run(Check(rig, "domain-31"));
		HealthCheckResult defaults = await HealthCheckRig.Run(Check(rig, null));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, beyond.Status);
		Assert.Equal(HealthStatus.Healthy, named.Status);
		Assert.Equal(HealthStatus.Healthy, defaults.Status);
	}

	/// <summary>
	/// Verifies that a domain the counters did not name yet, while there is room for another named domain, is read under its own name and not under <c>other</c>.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_OfADomainWithRoomLeft_ReadsItsOwnActivity()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		for (int i = 0; i < 31; i++)
		{
			Succeed(rig, $"domain-{i}");
		}

		Fail(rig, "other");

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig, "domain-31"));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(false, result.Data["failing"]);
	}

	/// <summary>
	/// Verifies that a domain that only failed is a named domain: with 32 named domains, 16 that succeeded and failed and 16 that only failed, a domain that only failed is read under its own name (its failure of 90 seconds ago),
	/// and a 33rd domain is read under <c>other</c> (its failure of 30 seconds ago).
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithNamedDomainsThatOnlyFailed_CountsThemAmongTheNamedDomains()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		for (int i = 0; i < 16; i++)
		{
			Succeed(rig, $"both-{i}");
		}

		rig.Time.Advance(TimeSpan.FromSeconds(60));
		for (int i = 0; i < 16; i++)
		{
			Fail(rig, $"both-{i}");
			Fail(rig, $"failed-{i}");
		}

		rig.Time.Advance(TimeSpan.FromSeconds(60));
		Fail(rig, "other");
		rig.Time.Advance(TimeSpan.FromSeconds(30));

		// Act
		HealthCheckResult onlyFailed = await HealthCheckRig.Run(Check(rig, "failed-7"));
		HealthCheckResult beyond = await HealthCheckRig.Run(Check(rig, "domain-32"));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, onlyFailed.Status);
		Assert.Equal(90L, onlyFailed.Data["lastFailureAgeSeconds"]);
		Assert.False(onlyFailed.Data.ContainsKey("lastSuccessAgeSeconds"));
		Assert.Equal(HealthStatus.Unhealthy, beyond.Status);
		Assert.Equal(30L, beyond.Data["lastFailureAgeSeconds"]);
		Assert.False(beyond.Data.ContainsKey("lastSuccessAgeSeconds"));
	}

	/// <summary>
	/// Verifies that the default domain does not count among the 32 named domains: with 31 named domains and a success of the default domain, the 32nd domain is read under its own name and not under <c>other</c>.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithTheDefaultDomainNoted_DoesNotCountItAmongTheNamedDomains()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		for (int i = 0; i < 31; i++)
		{
			Succeed(rig, $"domain-{i}");
		}

		Succeed(rig, null);
		Fail(rig, "other");

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig, "domain-31"));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(["failing"], result.Data.Keys);
		Assert.Equal(false, result.Data["failing"]);
	}

	/// <summary>
	/// Verifies that a domain that succeeded and failed counts once among the 32 named domains: with 31 named domains, 16 of which succeeded and failed, the 32nd domain is read under its own name and not under <c>other</c>.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithDomainsThatSucceededAndFailed_CountsEachNamedDomainOnce()
	{
		// Arrange
		using HealthCheckRig rig = Rig();
		rig.Time.Advance(TimeSpan.FromMinutes(20));
		for (int i = 0; i < 16; i++)
		{
			Succeed(rig, $"both-{i}");
		}

		rig.Time.Advance(TimeSpan.FromSeconds(60));
		for (int i = 0; i < 16; i++)
		{
			Fail(rig, $"both-{i}");
		}

		for (int i = 0; i < 15; i++)
		{
			Fail(rig, $"failed-{i}");
		}

		Fail(rig, "other");

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig, "domain-31"));

		// Assert
		Assert.Equal(HealthStatus.Healthy, result.Status);
		Assert.Equal(["failing"], result.Data.Keys);
		Assert.Equal(false, result.Data["failing"]);
	}

	/// <summary>
	/// Verifies that the options of the domain, when they are not valid, are reported as a failure with a fixed description.
	/// </summary>
	[Fact]
	public async Task CheckHealthAsync_WithInvalidOptions_ReportsAFailureWithAFixedDescription()
	{
		// Arrange
		using HealthCheckRig rig = Rig(named: ("lab", static o => o.DomainDegradedAfter = TimeSpan.Zero));

		// Act
		HealthCheckResult result = await HealthCheckRig.Run(Check(rig, "lab"));

		// Assert
		Assert.Equal(HealthStatus.Unhealthy, result.Status);
		Assert.Equal(NetTillerHealthResult.INVALID_OPTIONS, result.Description);
	}
}
