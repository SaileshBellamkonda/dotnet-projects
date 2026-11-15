// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.Metrics;
using GoldBull.NetTiller.TestKit.TestDoubles;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using static GoldBull.NetTiller.Resilience.TokenBucketFixtures;

namespace GoldBull.NetTiller.Resilience;

/// <summary>
/// Tests of what the token bucket records beyond the counter it already had: the instrument it is declared with and publishes, the one log message for a saturated table (once for each episode, never for each refusal, with nothing but the capacity), and that a fault of a listener
/// or of a logger never changes a decision.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class TokenBucketTelemetryTests
{
	private const string SATURATED_TEXT = "The token bucket table is full of buckets in use, so attempts for devices without a bucket are refused until one is free. Capacity=2.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	private static TokenBucketGuard GuardWith(ManualTimeProvider clock, MeterCapture? meters, ILogger? logger, int burst = 1, int refillSeconds = 10, int maxKeys = 2, Func<PolicyContext, string?>? siteOf = null)
	{
		Counter<long>? rejected = meters is null ? null : ResilienceInstruments.RateLimitRejected.CreateCounter(NetTillerTelemetry.GetMeter(meters));
		return new TokenBucketGuard(new TokenBucketOptions { Burst = burst, RefillInterval = TimeSpan.FromSeconds(refillSeconds), MaxKeys = maxKeys, SiteOf = siteOf }, clock, rejected, logger);
	}

	private static TokenBucketGuard GuardOn(Meter meter, ILogger? logger) =>
		new(new TokenBucketOptions { Burst = 1, RefillInterval = TimeSpan.FromSeconds(10), MaxKeys = 2 }, new ManualTimeProvider(), ResilienceInstruments.RateLimitRejected.CreateCounter(meter), logger);

	private static async Task<ConnectionGuardDecision> AskAsync(TokenBucketGuard guard, string device, string? domain = null) => await guard.EvaluateAsync(Attempt(device, domain, host: "host-of-" + device), Ct);

	/// <summary>
	/// Verifies that the first refusal for a full table writes one Warning message with the pinned id, the pinned name, the fixed text and the capacity as its only value, and that further refusals of the same episode write nothing, while every refusal (saturated or exhausted) is one measurement of the counter with no tag.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheTableIsSaturated_LogsOncePerEpisode_AndCountsEveryRefusal()
	{
		// Arrange
		ManualTimeProvider clock = new();
		using MeterCapture meters = new();
		EventLogger logger = new();
		TokenBucketGuard guard = GuardWith(clock, meters, logger);
		Assert.True((await AskAsync(guard, "edge-1")).Allowed);
		Assert.True((await AskAsync(guard, "edge-2")).Allowed);

		// Act
		string saturatedFirst = (await AskAsync(guard, "edge-3")).ReasonCode!;
		string saturatedAgain = (await AskAsync(guard, "edge-4")).ReasonCode!;
		string exhausted = (await AskAsync(guard, "edge-1")).ReasonCode!;

		// Assert
		Assert.Equal<string>(["ratelimit.saturated", "ratelimit.saturated", "ratelimit.exhausted"], [saturatedFirst, saturatedAgain, exhausted]);
		LoggedEvent logged = Assert.Single(logger.Events);
		Assert.Equal((14001, "TokenBucketSaturated", LogLevel.Warning, SATURATED_TEXT), (logged.EventId, logged.EventName, logged.Level, logged.Message));
		Assert.Equal<string[]>(["Capacity", "{OriginalFormat}"], [.. logged.State.Keys.Order(StringComparer.Ordinal)]);
		Assert.Equal(2, logged.State["Capacity"]);
		Assert.Null(logged.Exception);
		IReadOnlyList<ObservedMeasurement> measurements = meters.Of("nettiller.ratelimit.rejected");
		Assert.Equal(3, measurements.Count);
		Assert.All(measurements, measurement =>
		{
			Assert.Equal(1.0, measurement.Value);
			Assert.Empty(measurement.Tags);
		});
	}

	/// <summary>
	/// Verifies that an episode ends when a new device is admitted again and that the next saturation writes the message again: two episodes, two messages, however many refusals each had.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheTableHasRoomAgainAndFillsAgain_LogsTheNextEpisode()
	{
		// Arrange
		ManualTimeProvider clock = new();
		EventLogger logger = new();
		TokenBucketGuard guard = GuardWith(clock, null, logger);
		_ = await AskAsync(guard, "edge-1");
		_ = await AskAsync(guard, "edge-2");
		Assert.Equal("ratelimit.saturated", (await AskAsync(guard, "edge-3")).ReasonCode);
		Assert.Equal("ratelimit.saturated", (await AskAsync(guard, "edge-4")).ReasonCode);
		Assert.Single(logger.Events);

		// Act: the full buckets of the first episode fill again and make room, then the table fills and saturates again
		clock.Advance(TimeSpan.FromSeconds(10));
		bool admittedAfterTheEpisode = (await AskAsync(guard, "edge-5")).Allowed;
		bool admittedWithRoomLeft = (await AskAsync(guard, "edge-6")).Allowed;
		int logsWhileThereWasRoom = logger.Events.Count;
		string saturatedAgain = (await AskAsync(guard, "edge-7")).ReasonCode!;
		string stillSaturated = (await AskAsync(guard, "edge-8")).ReasonCode!;

		// Assert
		Assert.True(admittedAfterTheEpisode);
		Assert.True(admittedWithRoomLeft);
		Assert.Equal(1, logsWhileThereWasRoom);
		Assert.Equal<string>(["ratelimit.saturated", "ratelimit.saturated"], [saturatedAgain, stillSaturated]);
		Assert.Equal<int>([14001, 14001], [.. logger.Events.Select(static logged => logged.EventId)]);
	}

	/// <summary>
	/// Verifies that a refusal that is not a saturation (an empty bucket) and an allowed attempt write nothing: the message is for a table with no room, not for a refusal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_ForAnEmptyBucketAndForAllowedAttempts_LogsNothing()
	{
		// Arrange
		ManualTimeProvider clock = new();
		EventLogger logger = new();
		TokenBucketGuard guard = GuardWith(clock, null, logger, burst: 1, maxKeys: 100);

		// Act
		_ = await AskAsync(guard, "edge-1");
		string refused = (await AskAsync(guard, "edge-1")).ReasonCode!;

		// Assert
		Assert.Equal("ratelimit.exhausted", refused);
		Assert.Empty(logger.Events);
	}

	/// <summary>
	/// Verifies that a refusal that the guard makes because it failed (the function that finds the site throws) writes no message and is still counted once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheGuardFailed_LogsNothing_AndCountsTheRefusal()
	{
		// Arrange
		using MeterCapture meters = new();
		EventLogger logger = new();
		TokenBucketGuard guard = new(
			new TokenBucketOptions { Burst = 1, MaxKeys = 2, SiteOf = static _ => throw new InvalidOperationException("broken") },
			new ManualTimeProvider(),
			ResilienceInstruments.RateLimitRejected.CreateCounter(NetTillerTelemetry.GetMeter(meters)),
			logger);

		// Act
		string code = (await AskAsync(guard, "edge-1")).ReasonCode!;

		// Assert
		Assert.Equal("ratelimit.failed", code);
		Assert.Empty(logger.Events);
		Assert.Equal(1.0, Assert.Single(meters.Of("nettiller.ratelimit.rejected")).Value);
	}

	/// <summary>
	/// Verifies that a logger that throws does not change the decision: the refusal is the same saturated refusal, the logger was reached once, and the next refusal of the episode does not reach it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheLoggerThrows_StillRefusesAsSaturated()
	{
		// Arrange
		ThrowingLogger logger = new();
		TokenBucketGuard guard = GuardWith(new ManualTimeProvider(), null, logger);
		_ = await AskAsync(guard, "edge-1");
		_ = await AskAsync(guard, "edge-2");

		// Act
		ConnectionGuardDecision first = await AskAsync(guard, "edge-3");
		ConnectionGuardDecision second = await AskAsync(guard, "edge-4");

		// Assert
		Assert.Equal<string?>(["ratelimit.saturated", "ratelimit.saturated"], [first.ReasonCode, second.ReasonCode]);
		Assert.Equal(1, logger.LogCalls);
	}

	/// <summary>
	/// Verifies that a logger that runs out of memory is not hidden by the guard, as the telemetry of the connect retry does not hide it.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheLoggerRunsOutOfMemory_DoesNotHideIt()
	{
		// Arrange
		TokenBucketGuard guard = GuardWith(new ManualTimeProvider(), null, new OutOfMemoryLogger());
		_ = await AskAsync(guard, "edge-1");
		_ = await AskAsync(guard, "edge-2");

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await AskAsync(guard, "edge-3"));
	}

	/// <summary>
	/// Verifies that a meter listener that throws changes nothing: the refusals keep the reason that was decided (a saturated table stays saturated, an empty bucket stays empty, neither becomes a failure of the guard), the message of the saturation is still written, and the listener was reached for every refusal.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheListenerThrows_KeepsTheReason_AndStillWritesTheMessage()
	{
		// Arrange
		using ThrowingMeter throwing = new();
		EventLogger logger = new();
		TokenBucketGuard guard = GuardOn(throwing.Meter, logger);
		_ = await AskAsync(guard, "edge-1");
		_ = await AskAsync(guard, "edge-2");

		// Act
		string saturated = (await AskAsync(guard, "edge-3")).ReasonCode!;
		string exhausted = (await AskAsync(guard, "edge-1")).ReasonCode!;

		// Assert
		Assert.Equal<string>(["ratelimit.saturated", "ratelimit.exhausted"], [saturated, exhausted]);
		Assert.Equal(14001, Assert.Single(logger.Events).EventId);
		Assert.Equal(2, throwing.Calls);
	}

	/// <summary>
	/// Verifies that a meter listener that runs out of memory is not hidden by the guard.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheListenerRunsOutOfMemory_DoesNotHideIt()
	{
		// Arrange
		using ThrowingMeter throwing = ThrowingMeter.OutOfMemory();
		TokenBucketGuard guard = GuardOn(throwing.Meter, null);
		_ = await AskAsync(guard, "edge-1");
		_ = await AskAsync(guard, "edge-2");

		// Act and Assert
		_ = await Assert.ThrowsAsync<OutOfMemoryException>(async () => await AskAsync(guard, "edge-3"));
	}

	/// <summary>
	/// Verifies that a logger that throws does not take away the count of the same refusal: the refusal is counted once, and the logger was reached once.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task Evaluate_WhenTheLoggerThrows_StillCountsTheRefusal()
	{
		// Arrange
		using MeterCapture meters = new();
		ThrowingLogger logger = new();
		TokenBucketGuard guard = GuardWith(new ManualTimeProvider(), meters, logger);
		_ = await AskAsync(guard, "edge-1");
		_ = await AskAsync(guard, "edge-2");

		// Act
		string code = (await AskAsync(guard, "edge-3")).ReasonCode!;

		// Assert
		Assert.Equal("ratelimit.saturated", code);
		Assert.Equal(1, logger.LogCalls);
		Assert.Equal(1.0, Assert.Single(meters.Of("nettiller.ratelimit.rejected")).Value);
	}

	/// <summary>
	/// Verifies that nothing about the device, the host, the credential domain or the site leaves the guard: whatever they are, the message holds the capacity and the fixed words only, and no tag exists. A control shows that the text that is searched does hold a value that is logged.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task TheMessageAndTheCounter_NameNoDeviceHostCredentialDomainOrSite()
	{
		// Arrange
		using MeterCapture meters = new();
		EventLogger logger = new();
		TokenBucketGuard guard = GuardWith(new ManualTimeProvider(), meters, logger, siteOf: static _ => "secret-site-y");
		_ = await AskAsync(guard, "secret-edge-1", "secret-domain-x");
		_ = await AskAsync(guard, "secret-edge-2", "secret-domain-x");
		EventLogger control = new();
		LoggerControl.Write(control, "Site", "secret-site-y");

		// Act
		_ = await AskAsync(guard, "secret-edge-3", "secret-domain-x");

		// Assert
		string text = logger.AllText;
		Assert.Contains("secret-site", control.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-edge", text, StringComparison.Ordinal);
		Assert.DoesNotContain("host-of", text, StringComparison.Ordinal);
		Assert.DoesNotContain("fingerprint", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-domain", text, StringComparison.Ordinal);
		Assert.DoesNotContain("secret-site", text, StringComparison.Ordinal);
		Assert.Empty(Assert.Single(meters.Of("nettiller.ratelimit.rejected")).Tags);
	}

	/// <summary>
	/// Verifies, through the verb and a container, that the meter of NetTiller publishes exactly one instrument of the bucket, the counter of refusals, with the pinned name, unit and description, and that the guard of the container logs a saturated table under the category of the guard.
	/// </summary>
	/// <returns>A task that completes when the test has run.</returns>
	[Fact]
	public async Task AddTokenBucket_PublishesTheOneCounter_AndLogsUnderTheCategoryOfTheGuard()
	{
		// Arrange
		using MeterCapture meters = new();
		using InstrumentCapture instruments = new(meters);
		EventLogger logger = new();
		ServiceCollection services = new();
		_ = services.AddSingleton<IMeterFactory>(meters);
		_ = services.AddSingleton<ILogger<TokenBucketGuard>>(new TypedEventLogger<TokenBucketGuard>(logger));
		_ = services.AddSingleton<TimeProvider>(new ManualTimeProvider());
		_ = services.AddNetTiller().ConfigureGovernance(static governance => governance.AddTokenBucket().UpdateTokenBucket(static options =>
		{
			options.Burst = 1;
			options.MaxKeys = 1;
		}));
		using ServiceProvider provider = services.BuildServiceProvider();
		TokenBucketGuard guard = Assert.Single(provider.GetServices<IConnectionGuard>().OfType<TokenBucketGuard>());

		// Act
		_ = await guard.EvaluateAsync(Attempt("edge-1"), Ct);
		string code = (await guard.EvaluateAsync(Attempt("edge-2"), Ct)).ReasonCode!;

		// Assert
		Assert.Equal("ratelimit.saturated", code);
		Assert.Equal(
			new PublishedInstrument("GoldBull.NetTiller", "nettiller.ratelimit.rejected", "{attempt}", "The attempts to connect to a device that the token bucket refused.", "Counter`1"),
			Assert.Single(instruments.Named("nettiller.ratelimit.")));
		Assert.Equal(14001, Assert.Single(logger.Events).EventId);
		Assert.Equal(["GoldBull.NetTiller.Resilience.TokenBucket.TokenBucketGuard"], logger.Categories);
	}
}
