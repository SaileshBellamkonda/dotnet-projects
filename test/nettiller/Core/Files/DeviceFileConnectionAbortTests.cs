// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Tests of the close of a file connection whose transport does not close in time and cannot be aborted either.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceFileConnectionAbortTests
{
	private readonly ManualTimeProvider _time = new();

	private ControlledCloseTransport NewHangingTransport() => new(TestSessions.NewTransport(_time), CloseBehavior.Hang);

	/// <summary>
	/// Verifies that a close that does not finish within the limit and whose abort throws still releases the caller without an exception, reports the abandoned close with the device type, and logs
	/// the failure of the abort by its type only.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheCloseHangsAndTheAbortThrows_ReleasesTheCallerAndLogsTheFailure()
	{
		// Arrange
		List<string> abandoned = [];
		CapturingLogger logger = new();
		ControlledCloseTransport transport = NewHangingTransport();
		transport.AbortThrows = true;
		DeviceConnectionOptions options = new()
		{
			Host = "device.example.com",
			Port = 22,
			DeviceType = "generic",
			SessionCloseTimeout = TimeSpan.FromSeconds(6),
			TimeProvider = _time,
			Logger = logger,
			OnSessionCloseAbandoned = abandoned.Add,
		};
		DeviceFileConnection connection = DeviceFileConnection.ForTransport(transport, options, TransportDescriptor.ForSshLike());

		// Act
		Task close = connection.DisposeAsync().AsTask();
		await _time.AdvanceUntilCompletedAsync(close, TimeSpan.FromSeconds(1));
		await close;

		// Assert
		Assert.Equal(["generic"], abandoned);
		Assert.Equal(1, transport.AbortCalls);
		Assert.Contains("A best-effort operation failed and was ignored. DeviceType=generic, Error=InvalidOperationException.", logger.AllText, StringComparison.Ordinal);

		transport.CompleteClose();
	}
}
