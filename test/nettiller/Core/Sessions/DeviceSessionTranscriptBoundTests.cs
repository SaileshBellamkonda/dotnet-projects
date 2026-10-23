// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core;

/// <summary>
/// Tests of a <see cref="DeviceSession"/> whose transcript sink never answers: the operation that records ends with the fixed failure of the transcript after the close timeout, and the close of the session returns within it.
/// </summary>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class DeviceSessionTranscriptBoundTests
{
	private static readonly TimeSpan _limit = TimeSpan.FromSeconds(3);

	private static readonly TimeSpan _step = TimeSpan.FromSeconds(1);

	private readonly ManualTimeProvider _time = new();

	private readonly RecordingTranscriptSink _sink = new();

	private static CancellationToken Ct => TestSessions.Token;

	private async Task<(DeviceSession Session, CiscoIosScript Device)> OpenIosAsync()
	{
		CiscoIosScript device = new("router", startPrivileged: true);
		ScriptedDeviceTransport transport = device.Attach(_time);
		DeviceSession session = await TestSessions.OpenAsync(transport, TestSessions.Options("cisco_ios", _time, transcriptSink: _sink, sessionCloseTimeout: _limit));
		return (session, device);
	}

	/// <summary>
	/// Verifies that a command whose reply cannot be recorded because the sink never answers ends with the fixed failure of the transcript after the close timeout, and leaves the shell state unknown.
	/// </summary>
	[Fact]
	public async Task SendCommandAsync_WhenTheSinkNeverReturns_FailsWithTheFixedMessageAfterTheCloseTimeout()
	{
		// Arrange
		(DeviceSession session, CiscoIosScript device) = await OpenIosAsync();
		device.ShowOutputs["show version"] = ["IOS 15.2"];
		_sink.Transcript.AppendGate = new TaskCompletionSource().Task;

		// Act
		Task<CommandResult> send = session.SendCommandAsync("show version", null, Ct);
		await _time.AdvanceUntilCompletedAsync(send, _step, maxSteps: 50);

		// Assert
		Assert.True(send.IsCompleted, "The command is still waiting for the sink after the close timeout and more.");
		NetTillerException error = await Assert.ThrowsAsync<NetTillerException>(() => send);
		Assert.Equal(SessionTranscriptRecorder.FAILURE_MESSAGE, error.Message);
		Assert.False(session.IsShellStateKnown);

		// Not in a using block: a close that waits for the sink would otherwise hang the test instead of failing it.
		await session.DisposeAsync();
	}

	/// <summary>
	/// Verifies that closing a session whose sink never answers returns after one close timeout, not several: the first entry of the close that the sink does not answer fails the transcript, and the rest of the close goes on without it.
	/// </summary>
	[Fact]
	public async Task DisposeAsync_WhenTheSinkNeverReturns_ReturnsAfterOneCloseTimeout()
	{
		// Arrange
		(DeviceSession session, _) = await OpenIosAsync();
		_sink.Transcript.AppendGate = new TaskCompletionSource().Task;

		// Act
		Task close = session.DisposeAsync().AsTask();
		await _time.AdvanceUntilCompletedAsync(close, _step, maxSteps: 50);

		// Assert
		Assert.True(close.IsCompletedSuccessfully, "The close is still waiting for the sink after the close timeout and more.");
		Assert.True(_time.Elapsed >= _limit);
		Assert.True(_time.Elapsed < 2 * _limit);
	}
}
