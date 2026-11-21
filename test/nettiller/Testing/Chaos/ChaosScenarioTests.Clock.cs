// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing.Chaos;

/// <content>The scenarios in which a cancellation lands at an instant of the manual clock while the engine waits for a device.</content>
public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Provokes a cancellation that fires at an instant in the middle of a wait for a device that is silent. Documented (section 17.1, a read ends at a pattern, then settles): "Every wait is a WaitForDataAsync for the time that is left, cut into slices of at most one second, so a
	/// cancellation is seen within a second even by a transport that does not observe its token." The device answers after thirty seconds, the echo wait is ten, and a timer of the manual clock, started when the operation starts, cancels the token. The engine sees the cancellation
	/// at the end of the slice that contained the instant: a cancel one tick before the end of the second slice, or exactly at that end, is seen at 2 s; one tick after it, or half a slice into the third, at 3 s. It is seen as a cancellation and not as a failure
	/// of the device (not at the end of the 10 s echo wait), the session no longer vouches for the shell, and the session gives up on the transport: it aborts it once.
	/// </summary>
	/// <param name="cancelAfterTicks">When the token is cancelled, in ticks after the operation started.</param>
	/// <param name="seenAfterMilliseconds">When the engine sees the cancellation, in milliseconds after the operation started.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(19_999_999L, 2_000)]
	[InlineData(20_000_000L, 2_000)]
	[InlineData(20_000_001L, 3_000)]
	[InlineData(25_000_000L, 3_000)]
	public async Task Cancel_AtAnInstantInsideASilentWait_IsSeenAtTheEndOfThatSecond_NotAtTheEndOfTheEchoWait(long cancelAfterTicks, int seenAfterMilliseconds)
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host(FaultPlan.Empty.Delay("show version", TimeSpan.FromSeconds(30)));

		// Act
		Outcome outcome = await RunAsync(provider, async (session, token) =>
		{
			using CancellationTokenSource timer = new(TimeSpan.FromTicks(cancelAfterTicks), _clock);
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
			_ = await session.SendCommandAsync("show version", cancellationToken: linked.Token);
		}, TestContext.Current.CancellationToken);

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(outcome.Failure);
		Assert.Equal(TimeSpan.FromMilliseconds(seenAfterMilliseconds), outcome.Elapsed);
		Assert.False(outcome.ShellStateKnown);
		Assert.Equal(1, gates.Transports[0].Aborts);
	}

	/// <summary>
	/// Provokes a cancellation while the answer to a commit is late. Documented (section 8.2): "Cancellation is not wrapped. An OperationCanceledException passes through as it is before, during and after the commit. A cancellation that arrives while the commit is in flight does
	/// not stop the device from acting on a commit line it has received. A caller that cancels a send with CommitAfter reads the device back like after an unknown outcome." The commit line reaches the device, its answer is held for a minute, and the token is cancelled 2.5 s after
	/// the commit began: the call ends in the cancellation at 3 s from there and not in an unknown commit outcome, the session no longer vouches for its shell and aborts the transport once, and the device has committed the staged lines.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Cancel_WhileTheAnswerToACommitIsLate_StaysACancellation_AndTheDeviceHasCommitted()
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host(FaultPlan.Empty.Delay("commit", TimeSpan.FromMinutes(1)));
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		TimeSpan commitBegan = TimeSpan.Zero;

		// Act
		Outcome outcome = await RunAsync(provider, async (session, token) =>
		{
			_ = await session.SendConfigAsync(LabHost.SessionLines(), new ConfigOptions { ExitConfigMode = false }, token);
			using CancellationTokenSource timer = new(TimeSpan.FromMilliseconds(2500), _clock);
			using CancellationTokenSource linked = CancellationTokenSource.CreateLinkedTokenSource(token, timer.Token);
			commitBegan = _clock.Elapsed;
			_ = await session.CommitAsync(cancellationToken: linked.Token);
		}, TestContext.Current.CancellationToken);

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(outcome.Failure);
		Assert.Equal(TimeSpan.FromSeconds(3), outcome.EndedAt - commitBegan);
		Assert.False(outcome.ShellStateKnown);
		Assert.Equal(1, gates.Transports[0].Aborts);
		Assert.Equal(1, device.Commits);
		Assert.Equal(["set a", "set b"], device.Running);
	}
}
