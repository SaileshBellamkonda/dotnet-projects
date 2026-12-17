// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Guards;
using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Governance;

public sealed partial class SessionWriteGateTests
{
	#region A gate that fails closes the write

	/// <summary>
	/// Verifies that a gate that throws (before it returns a task or in the task it returns) or answers nothing denies the write with the reason code <c>gate.failed</c>, that nothing is written, and that what the gate threw is neither
	/// in the message nor chained, because it may quote the command.
	/// </summary>
	/// <param name="failure">How the gate fails: <c>throws</c>, <c>faults</c> or <c>null</c>.</param>
	/// <returns>A task that completes when the test has run.</returns>
	[Theory]
	[InlineData("throws")]
	[InlineData("faults")]
	[InlineData("null")]
	public async Task AGateThatFails_DeniesTheWriteWithAFixedText(string failure)
	{
		// Arrange
		RecordingGate gate = new((_, _) => failure switch
		{
			"throws" => throw new InvalidOperationException("rule table broken for: reload"),
			"faults" => ValueTask.FromException<CommandPolicyDecision>(new InvalidOperationException("rule table broken for: reload")),
			_ => ValueTask.FromResult<CommandPolicyDecision>(null!),
		});
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("reload", null, Ct));

		// Assert
		Assert.Contains("reason code: gate.failed", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("reload", refusal.Message, StringComparison.Ordinal);
		Assert.DoesNotContain("rule table", refusal.Message, StringComparison.Ordinal);
		Assert.Null(refusal.InnerException);
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller is not a denial: it reaches the caller as the cancellation it is, and nothing is written.
	/// </summary>
	[Fact]
	public async Task WhenTheCallerCancelsWhileTheGateIsAsked_TheCallerSeesACancellation()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		RecordingGate gate = new(
			async (_, token) =>
			{
				await cancel.CancelAsync();
				token.ThrowIfCancellationRequested();
				return CommandPolicyDecision.Allow();
			});
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;

		// Act
		_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.SendCommandAsync("show clock", null, cancel.Token));

		// Assert
		Assert.Equal(writesAfterOpen, transport.Writes.Count);
	}

	/// <summary>
	/// Verifies that the cancellation of the caller ends the wait for a gate that never answers and ignores the token it was given: the caller is not held for as long as the gate hangs, the cancellation is not turned into a
	/// denial, nothing is written, and a failure of the abandoned gate that comes later is read and dropped. The wait of the test is bounded in real time, so that a gate that is waited for without bound fails the test
	/// instead of hanging it.
	/// </summary>
	[Fact]
	public async Task WhenTheGateIgnoresTheTokenAndNeverAnswers_TheCancellationOfTheCallerStillEndsTheCall()
	{
		// Arrange
		using CancellationTokenSource cancel = new();
		TaskCompletionSource asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
		TaskCompletionSource<CommandPolicyDecision> never = new(TaskCreationOptions.RunContinuationsAsynchronously);
		RecordingGate gate = new(
			(_, _) =>
			{
				_ = asked.TrySetResult();
				return new ValueTask<CommandPolicyDecision>(never.Task);
			});
		(DeviceSession session, ScriptedDeviceTransport transport, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;
		int writesAfterOpen = transport.Writes.Count;
		try
		{
			// Act
			Task<CommandResult> call = session.SendCommandAsync("show clock", null, cancel.Token);
			await asked.Task.WaitAsync(_hangBound, TimeProvider.System, Ct);
			await cancel.CancelAsync();

			// Assert
			_ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call.WaitAsync(_hangBound, TimeProvider.System, Ct));
			Assert.Equal(writesAfterOpen, transport.Writes.Count);
		}
		finally
		{
			// The abandoned gate fails late, and nobody waits for it any more: the failure is read and dropped, and it does not reach the caller or crash the process.
			_ = never.TrySetException(new InvalidOperationException("a late failure that quotes the command"));
		}
	}

	/// <summary>
	/// Verifies that a gate which cancels itself while the caller has not is a gate that failed: it denies instead of surfacing a cancellation nobody asked for.
	/// </summary>
	[Fact]
	public async Task WhenTheGateCancelsItselfAndTheCallerHasNot_TheWriteIsDenied()
	{
		// Arrange
		RecordingGate gate = new((_, _) => throw new OperationCanceledException());
		(DeviceSession session, _, _) = await OpenIosAsync(gate);
		await using DeviceSession scope = session;

		// Act
		DeviceUnsupportedException refusal = await Assert.ThrowsAsync<DeviceUnsupportedException>(() => session.SendCommandAsync("show clock", null, Ct));

		// Assert
		Assert.Contains("reason code: gate.failed", refusal.Message, StringComparison.Ordinal);
	}

	#endregion
}
