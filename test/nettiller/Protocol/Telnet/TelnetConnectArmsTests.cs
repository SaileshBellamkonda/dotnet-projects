// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// The two ways a connect can end that no other test reaches: the caller cancels after the checks and before the socket is connected, and a NetTiller exception comes out of the connect.
/// </summary>
public sealed class TelnetConnectArmsTests
{
	private const string CLOCK_FAILURE = "The clock failed.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Connect_CancelledAfterTheChecks_IsACancellation_AndOpensNoSocket()
	{
		await using LoopbackDevice device = new();
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

		// The factory logs that Telnet is used after it checked the token and before it connects: the token is cancelled at that moment.
		CancellingLogger logger = new(cancel);

		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(
			async () => await TelnetHarness.AllowedFactory().CreateAsync(TelnetHarness.Request(device.Port, logger: logger), cancel.Token));

		await Task.Delay(200, Ct);
		Assert.True(logger.Cancelled);
		Assert.False(device.HasPendingConnection);
	}

	[Fact]
	public async Task Connect_WhenANetTillerExceptionComesOut_PassesItOn_AndLogsItsType()
	{
		await using LoopbackDevice device = new();
		RecordingLogger logger = new();
		DeviceConnectionException expected = new(CLOCK_FAILURE);

		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(
			async () => await TelnetHarness.AllowedFactory().CreateAsync(TelnetHarness.Request(device.Port, logger: logger, timeProvider: new FailingTimeProvider(expected)), Ct));

		Assert.Same(expected, failure);
		(LogLevel Level, EventId Id, string Message) entry = Assert.Single(logger.Entries, static entry => entry.Id.Id == 1201);
		Assert.Equal($"Connecting to 127.0.0.1:{device.Port} over Telnet failed. Outcome={nameof(DeviceConnectionException)}.", entry.Message);
		await Task.Delay(200, Ct);
		Assert.False(device.HasPendingConnection);
	}

	/// <summary>A clock whose timers cannot be created: it throws the exception it was given.</summary>
	private sealed class FailingTimeProvider(Exception failure) : TimeProvider
	{
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) => throw failure;
	}

	/// <summary>A logger that cancels a token when the Telnet connection is logged as used (event 1200).</summary>
	private sealed class CancellingLogger(CancellationTokenSource cancel) : ILogger
	{
		internal bool Cancelled { get; private set; }

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => true;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (eventId.Id == 1200)
			{
				Cancelled = true;
				cancel.Cancel();
			}
		}
	}
}
