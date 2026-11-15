// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Protocol.Telnet;

/// <summary>
/// A connect that fails in a way the factory did not foresee (here, the clock of the request cannot create the timer of the connection timeout): the caller gets the connection failure the transport contract documents, never the raw exception of the platform.
/// </summary>
public sealed class TelnetConnectFailureMappingTests
{
	private const string LIBRARY_TEXT = "The timer could not be created.";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	[Fact]
	public async Task Connect_WhenTheClockFails_IsAConnectionFailure_AndOpensNoSocket()
	{
		// Arrange
		await using LoopbackDevice device = new();
		DeviceTransportRequest request = TelnetHarness.Request(device.Port, timeProvider: new FailingTimeProvider());

		// Act
		DeviceConnectionException failure = await Assert.ThrowsAsync<DeviceConnectionException>(async () => await TelnetHarness.AllowedFactory().CreateAsync(request, Ct));

		// Assert
		Assert.Equal($"Failed to connect to '127.0.0.1:{device.Port}' ({nameof(InvalidOperationException)}).", failure.Message);
		Assert.DoesNotContain(LIBRARY_TEXT, failure.Message, StringComparison.Ordinal);
		Assert.IsType<InvalidOperationException>(failure.InnerException);
		await Task.Delay(200, Ct);
		Assert.False(device.HasPendingConnection);
	}

	/// <summary>A clock whose timers cannot be created.</summary>
	private sealed class FailingTimeProvider : TimeProvider
	{
		public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
			throw new InvalidOperationException(LIBRARY_TEXT);
	}
}
