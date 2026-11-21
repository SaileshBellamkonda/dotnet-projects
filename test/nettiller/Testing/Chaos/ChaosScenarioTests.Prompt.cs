// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Testing.Consumer;

namespace GoldBull.NetTiller.Testing.Chaos;

/// <content>The scenarios in which the end of a prompt arrives in pieces while something else happens to the call.</content>
public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Provokes a cancellation inside the wait for the next piece of a prompt. Documented (section 17.1, a prompt is assembled before it is trusted): when a read matched the base prompt but the line ends in no terminator, "the read waits for the next piece, at most 250 ms per
	/// piece". The last piece of the prompt after the first line of a configuration send is held for 400 ms, the read takes the prompt for unfinished and waits for it, and the token is cancelled 100 ms after that line was written. The wait is one slice of 250 ms: the engine
	/// sees the cancellation when it ends, 250 ms after the line and not when the piece would have come, the line after it is never written, and the session is not vouched for. The device has staged only the first line.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Cancel_InsideTheWaitForTheNextPieceOfAPrompt_IsSeenWhenThePieceWaitEnds_AndTheNextLineIsNeverWritten()
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host(FaultPlan.Empty.SplitPrompt("set a", 1, TimeSpan.FromMilliseconds(400)));
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		using CancellationTokenSource timer = new(Timeout.InfiniteTimeSpan, _clock);
		using CancellationTokenSource cancel = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken, timer.Token);
		gates.AfterWrite = line =>
		{
			if (line == "set a")
			{
				timer.CancelAfter(TimeSpan.FromMilliseconds(100));
			}
		};

		// Act
		Outcome outcome = await RunAsync(provider, (session, token) => session.SendConfigAsync(LabHost.SessionLines(), new ConfigOptions { ExitConfigMode = false, PromptSuffix = ")" }, token), cancel.Token);

		// Assert
		Assert.IsAssignableFrom<OperationCanceledException>(outcome.Failure);
		Assert.False(outcome.ShellStateKnown);
		TimeSpan wroteTheFirstLine = gates.Transports[0].WriteTimes[gates.Transports[0].Writes.ToList().IndexOf("set a")];
		Assert.Equal(TimeSpan.FromMilliseconds(250), outcome.EndedAt - wroteTheFirstLine);
		Assert.Equal("set a", gates.Transports[0].Writes[^1]);
		Assert.Equal(1, gates.Transports[0].Aborts);
		Assert.Equal(["set a"], device.Candidate);
	}

	/// <summary>
	/// Provokes a device that never finishes writing its prompt: after the first line of a configuration send the answer stops at a prompt that the read takes for unfinished, and a piece of padding follows every 200 ms, each inside the 250 ms the read waits for a piece, twenty
	/// times over. Documented (section 17.1, a prompt is assembled before it is trusted): the read waits for the next piece "at most PieceWait for each and TotalWait altogether, so a check of the prompt never hangs". The read ends when the two seconds of the total are used up, ten
	/// pieces after the line, with the padding read up to then; it does not follow the pieces for as long as they keep coming (four seconds), and the last character of the prompt is left unread.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task Prompt_ThatKeepsTricklingIn_IsGivenUpOnAfterTheTotalWait_NotWhenThePiecesStop()
	{
		// Arrange
		(ServiceProvider provider, DeviceGates gates) = Host();
		InMemoryDevice device = provider.GetRequiredService<InMemoryDevices>().For(LabHost.DEVICE_HOST);
		gates.Trickle("set a", " ", 20, TimeSpan.FromMilliseconds(200));

		// Act
		Outcome outcome = await RunAsync(provider, (session, token) => session.SendConfigAsync(["set a"], new ConfigOptions { ExitConfigMode = false, PromptSuffix = ")" }, token), TestContext.Current.CancellationToken);

		// Assert
		Assert.Null(outcome.Failure);
		TimeSpan wroteTheLine = gates.Transports[0].WriteTimes[gates.Transports[0].Writes.ToList().IndexOf("set a")];
		Assert.Equal(TimeSpan.FromSeconds(2), outcome.EndedAt - wroteTheLine);
		Assert.Equal(["set a"], device.Candidate);
	}
}
