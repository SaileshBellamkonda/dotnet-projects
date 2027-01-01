// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

public sealed partial class ChaosScenarioTests
{
	/// <summary>
	/// Verifies openers that race for the channels of a connection. Documented ("Channels are budgeted before the library is asked"): a connection may have <c>MaxConcurrentChannels</c> channels open at once, the shell included, and the carrier reserves a channel before it
	/// calls the library and refuses the channel beyond the budget at once with a DeviceBusyException. All openers are released at the same instant and each asks for an exec channel, which the scripted server agrees to and leaves open and silent, so an admitted channel holds its
	/// slot until it is disposed: exactly the free channels (the budget less the shell) are admitted however the openers interleave, every other opener is refused with the fixed message, the server saw an exec request for no more than the admitted channels, and when the admitted
	/// channels are disposed the budget is whole again. A documented gap: the openers go through the network, and a reservation that is not atomic but has no pause in it (a plain read then write) survived this test, so it can be green by luck; it is never
	/// red falsely, and the test below races the reservation itself, round after round, with nothing in between.
	/// </summary>
	/// <param name="budget">The channels the connection may have open, the shell included.</param>
	/// <param name="openers">How many openers race.</param>
	[Theory(Timeout = HANG_GUARD)]
	[InlineData(1, 16)]
	[InlineData(3, 24)]
	public async Task ExecOpens_RacingTheBudget_AdmitExactlyTheFreeChannels_AndTheServerIsAskedForNoMore(int budget, int openers)
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		await using ScriptedSshServer server = await ScriptedSshServer.StartAsync(static () => RawDevices.Create(static _ => null), cancellationToken: cancellationToken);
		ScriptedSshServer.ReceivedLog log = server.StartRecording();
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, cancellationToken, options => options.MaxConcurrentChannels = budget);
		TaskCompletionSource gate = new(TaskCreationOptions.RunContinuationsAsynchronously);
		Task<(ISshChannel? Channel, DeviceBusyException? Refusal)>[] racers = [.. Enumerable.Range(0, openers).Select(_ => OpenWhenAsync(transport, gate.Task, cancellationToken))];

		// Act
		gate.SetResult();
		(ISshChannel? Channel, DeviceBusyException? Refusal)[] outcomes = await Task.WhenAll(racers);
		ISshChannel[] admitted = [.. outcomes.Where(static outcome => outcome.Channel is not null).Select(static outcome => outcome.Channel!)];
		DeviceBusyException[] refused = [.. outcomes.Where(static outcome => outcome.Refusal is not null).Select(static outcome => outcome.Refusal!)];
		int whileOpen = transport.Connection.OpenChannels;
		bool asked = await StreamReading.PollAsync(() => ExecRequests(log) == admitted.Length, TimeSpan.FromSeconds(10), cancellationToken);
		int requests = ExecRequests(log);
		foreach (ISshChannel channel in admitted)
		{
			await channel.DisposeAsync();
		}

		bool whole = await StreamReading.PollAsync(() => transport.Connection.OpenChannels == 1, TimeSpan.FromSeconds(10), cancellationToken);

		// Assert
		Assert.Equal(budget - 1, admitted.Length);
		Assert.Equal(openers - (budget - 1), refused.Length);
		Assert.All(refused, refusal => Assert.Equal($"All {budget} channels of the connection are in use (the interactive shell counts as one). Close a channel first, or raise SshOptions.MaxConcurrentChannels.", refusal.Message));
		Assert.Equal(budget, whileOpen);
		Assert.True(asked, "The server did not see an exec request for each admitted channel.");
		Assert.Equal(budget - 1, requests);
		Assert.Empty(server.RefusedChannels);
		Assert.True(whole, "The disposed channels did not give their slots back to the budget.");
	}

	/// <summary>
	/// Verifies the reservation of a channel itself, the compare-exchange loop that the openers above race through, with nothing between the racers: in each of 300 rounds eight dedicated threads line up on a barrier and then ask the connection to reserve one channel at the same
	/// instant. Documented ("Channels are budgeted before the library is asked"): the carrier reserves a channel before it calls the library and refuses the channel beyond the budget. In every round exactly the free channels (the budget of 3 less the shell) are reserved, never one
	/// more and never one less, and the budget is whole again after the rounds. A lost update (a reservation that is not atomic) fails a round whenever two threads read the same count; no scheduler can be forced, so this is a probabilistic proof, but with eight threads released
	/// together in 300 rounds it is a sharp one, and it is never red falsely.
	/// </summary>
	[Fact(Timeout = HANG_GUARD)]
	public async Task ReserveChannel_RacedByEightThreadsInEveryRound_ReservesExactlyTheFreeChannels()
	{
		CancellationToken cancellationToken = TestContext.Current.CancellationToken;

		// Arrange
		const int budget = 3;
		const int racers = 8;
		const int rounds = 300;
		await using ScriptedSshServer server = await ScriptedSshServer.StartAsync(static () => RawDevices.Create(static _ => null), cancellationToken: cancellationToken);
		await using SshShellTransport transport = await ScriptedConnections.ConnectAsync(server, cancellationToken, options => options.MaxConcurrentChannels = budget);
		SshConnection connection = transport.Connection;
		int free = budget - connection.OpenChannels;

		// Act and Assert
		for (int round = 0; round < rounds; round++)
		{
			int reserved = 0;
			using Barrier line = new(racers);
			List<Task> threads = [];
			for (int racer = 0; racer < racers; racer++)
			{
				threads.Add(Task.Factory.StartNew(
					() =>
					{
						_ = line.SignalAndWait(TimeSpan.FromSeconds(30));
						if (connection.TryReserveChannel())
						{
							_ = Interlocked.Increment(ref reserved);
						}
					},
					cancellationToken,
					TaskCreationOptions.LongRunning,
					TaskScheduler.Default));
			}

			await Task.WhenAll(threads);

			Assert.True(reserved == free, $"Round {round}: {reserved} channels were reserved by {racers} racers, {free} were free.");
			for (int slot = 0; slot < reserved; slot++)
			{
				connection.ReleaseChannel();
			}
		}

		Assert.Equal(1, connection.OpenChannels);
	}

	private static async Task<(ISshChannel? Channel, DeviceBusyException? Refusal)> OpenWhenAsync(SshShellTransport transport, Task start, CancellationToken cancellationToken)
	{
		await start;
		try
		{
			ISshChannel channel = await transport.Channels.OpenExecAsync("cat", cancellationToken: cancellationToken);
			return (channel, null);
		}
		catch (DeviceBusyException refusal)
		{
			return (null, refusal);
		}
	}

	private static int ExecRequests(ScriptedSshServer.ReceivedLog log) => log.Snapshot().Channels.SelectMany(static channel => channel.Requests).Count(static request => request.StartsWith("exec", StringComparison.Ordinal));
}
