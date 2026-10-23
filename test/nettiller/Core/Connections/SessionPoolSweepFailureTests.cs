// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Telemetry;

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Core.Connections;

/// <summary>
/// Tests of what the session pool does with a sweep that fails: the observer is told, and the telemetry logs the bounded type name and nothing the exception says.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class SessionPoolSweepFailureTests
{
	private static readonly TimeSpan _pastTheSecondTick = TimeSpan.FromSeconds(61);

	private static CancellationToken Ct => TestSessions.Token;

	/// <summary>
	/// Verifies that a sweep whose close fails is reported to the observer once, with the exception, instead of being dropped.
	/// </summary>
	[Fact]
	public async Task Timer_WhenTheSweepFails_TellsTheObserver()
	{
		// Arrange
		InvalidOperationException failure = new("the close delegate is defective");
		await using SessionPoolRig rig = new(_ => throw failure);
		PooledSession pooled = await rig.AcquireAsync(Ct);
		await rig.Pool.ReleaseAsync(pooled, succeeded: true);

		// Act
		rig.Time.Advance(_pastTheSecondTick);
		Exception reported = await rig.Observer.NextSweepFailure.WaitAsync(TimeSpan.FromSeconds(5), Ct);

		// Assert
		Assert.Same(failure, reported);
		Assert.Same(failure, Assert.Single(rig.Observer.SweepFailures));
	}

	/// <summary>
	/// Verifies that a sweep that failed does not stop the pool: the session it picked is not idle any more, and a session that is pooled later is closed by the next sweep as before.
	/// </summary>
	[Fact]
	public async Task SweepAsync_AfterAFailedSweep_ThePoolGoesOn()
	{
		// Arrange
		bool fail = true;
		await using SessionPoolRig rig = new(_ => fail ? throw new InvalidOperationException("the close delegate is defective") : ValueTask.CompletedTask);
		PooledSession first = await rig.AcquireAsync(Ct);
		await rig.Pool.ReleaseAsync(first, succeeded: true);
		rig.Time.Advance(_pastTheSecondTick);
		_ = await rig.Observer.NextSweepFailure.WaitAsync(TimeSpan.FromSeconds(5), Ct);
		fail = false;
		PooledSession second = await rig.AcquireAsync(Ct);
		await rig.Pool.ReleaseAsync(second, succeeded: true);
		rig.Time.Advance(_pastTheSecondTick);

		// Act
		await rig.Pool.SweepAsync();

		// Assert
		Assert.Equal(0, rig.Pool.IdleCount);
		Assert.Equal(2, rig.Closed.Count);
		_ = Assert.Single(rig.Observer.SweepFailures);
	}

	/// <summary>
	/// Verifies that the telemetry of the pool logs a failed sweep once, as a warning, with the type name of the exception and none of its text.
	/// </summary>
	[Fact]
	public void SweepFailed_LogsTheTypeNameAsAWarningAndNothingElse()
	{
		// Arrange
		EventLogger logger = new();
		SessionPoolTelemetry telemetry = new(new NetTillerTelemetry(meterFactory: null, new ManualTimeProvider()), logger);

		// Act
		telemetry.SweepFailed(new InvalidOperationException("secret device text from /var/log/p4ssword"));

		// Assert
		LoggedEvent logged = Assert.Single(logger.Events);
		Assert.Equal(LogLevel.Warning, logged.Level);
		Assert.Equal(NetTillerLogEvents.Pool.SWEEP_FAILED, logged.EventId);
		Assert.Equal("PooledSessionSweepFailed", logged.EventName);
		Assert.Equal("InvalidOperationException", logged.State["ExceptionType"]);
		Assert.Null(logged.Exception);
		Assert.DoesNotContain("secret", logger.AllText, StringComparison.Ordinal);
		Assert.DoesNotContain("p4ssword", logger.AllText, StringComparison.Ordinal);
	}

	/// <summary>
	/// Verifies that a logger that throws does not fail the pool through the telemetry.
	/// </summary>
	[Fact]
	public void SweepFailed_WhenTheLoggerThrows_DoesNotThrow()
	{
		// Arrange
		SessionPoolTelemetry telemetry = new(new NetTillerTelemetry(meterFactory: null, new ManualTimeProvider()), new ThrowingLogger());

		// Act
		Exception? thrown = Record.Exception(() => telemetry.SweepFailed(new InvalidOperationException("x")));

		// Assert
		Assert.Null(thrown);
	}

	private sealed class ThrowingLogger : ILogger
	{
		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
			throw new InvalidOperationException("the logger is defective");
	}
}
