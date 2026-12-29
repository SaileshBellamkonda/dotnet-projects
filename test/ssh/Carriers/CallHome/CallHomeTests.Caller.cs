// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Carriers.CallHome.Doubles;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>The calling side: how long it waits, how it keeps a connection and when it calls again.</summary>
public sealed partial class CallHomeTests
{
	[Fact]
	[Trait("Case", "TC-CALLHOME-010")]
	public async Task ClientThatDoesNotAuthenticate_IsClosedAfterTwoMinutes()
	{
		TaskCompletionSource serving = new(TaskCreationOptions.RunContinuationsAsynchronously);
		DialDouble network = new(_time) { Connects = static call => call == 1 };
		await using SshCallHomeCaller caller = new(
			CallerOptions(),
			async (_, token) =>
			{
				serving.TrySetResult();
				await Task.Delay(Timeout.InfiniteTimeSpan, token);

				return new ServedConnection(answers: true);
			},
			network);
		await caller.StartAsync(Token);
		await serving.Task.WaitAsync(Token);
		Assert.True(network.Reached.TryPeek(out InMemoryCarrier? client));
		Task<byte[]> closed = ReadToCloseAsync(client);

		_time.Advance(TimeSpan.FromMinutes(2) - TimeSpan.FromSeconds(1));
		Assert.NotSame(closed, await Task.WhenAny(closed, Task.Delay(TimeSpan.FromMilliseconds(200), Token)));
		_time.Advance(TimeSpan.FromSeconds(1));

		await closed;
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-016")]
	public async Task QuietConnection_GetsAKeepaliveAfterThirtySeconds()
	{
		ServedConnection connection = new(answers: true);
		await using SshCallHomeCaller caller = await StartServingAsync(connection, new DialDouble(_time) { Connects = static _ => true });

		_time.Advance(TimeSpan.FromSeconds(29));
		await Task.Delay(TimeSpan.FromMilliseconds(200), Token);
		Assert.Empty(connection.Requests);
		_time.Advance(TimeSpan.FromSeconds(1));
		SshRequest keepalive = await connection.FirstRequest.WaitAsync(Token);

		Assert.True(keepalive.WantReply);
		Assert.Contains('@', keepalive.Name);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-017")]
	public async Task ClientThatStopsAnswering_IsLeftAndCalledAgain()
	{
		ServedConnection connection = new(answers: false);
		DialDouble network = new(_time) { Connects = static _ => true };
		await using SshCallHomeCaller caller = await StartServingAsync(connection, network);
		DateTimeOffset served = _time.GetUtcNow();

		await AdvanceUntilAsync(() => connection.IsClosed, TimeSpan.FromSeconds(1));
		TimeSpan silent = _time.GetUtcNow() - served;
		await AdvanceUntilAsync(() => network.Calls.Count > 1, TimeSpan.FromSeconds(1));

		Assert.InRange(silent, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(150));
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-018")]
	public async Task RefusedCalls_AreRepeatedWithDoublingDelays()
	{
		DialDouble network = new(_time);
		await using SshCallHomeCaller caller = new(CallerOptions(), Serve(new ServedConnection(answers: true)), network);
		await caller.StartAsync(Token);

		await AdvanceUntilAsync(() => network.Calls.Count >= 8, TimeSpan.FromSeconds(1));

		DateTimeOffset[] calls = [.. network.Calls.Take(8)];
		int[] delays = [1, 2, 4, 8, 16, 30, 30];

		for (int index = 0; index < delays.Length; index++)
		{
			Assert.InRange((calls[index + 1] - calls[index]).TotalSeconds, delays[index], delays[index] + 2);
		}
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-019")]
	public async Task SuccessfulCall_StartsTheDelaysAgain()
	{
		ServedConnection connection = new(answers: true);
		DialDouble network = new(_time) { Connects = static call => call == 7 };
		await using SshCallHomeCaller caller = new(CallerOptions(), Serve(connection), network);
		await caller.StartAsync(Token);
		await AdvanceUntilAsync(() => network.Calls.Count >= 7, TimeSpan.FromSeconds(1));
		await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
		DateTimeOffset dropped = _time.GetUtcNow();

		connection.Drop();
		await Task.Delay(TimeSpan.FromMilliseconds(100), Token);
		await AdvanceUntilAsync(() => network.Calls.Count >= 8, TimeSpan.FromSeconds(1));

		Assert.InRange((network.Calls.ElementAt(7) - dropped).TotalSeconds, 1, 3);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-020")]
	public async Task ManyServers_CallAgainAtDifferentTimes()
	{
		DialDouble[] networks = [.. Enumerable.Range(0, 50).Select(_ => new DialDouble(_time))];
		List<SshCallHomeCaller> callers = [];

		foreach (DialDouble network in networks)
		{
			SshCallHomeCallerOptions options = new() { Host = "client.example", Port = 7000, TimeProvider = _time };
			SshCallHomeCaller caller = new(options, Serve(new ServedConnection(answers: true)), network);
			callers.Add(caller);
			await caller.StartAsync(Token);
		}

		await AdvanceUntilAsync(() => networks.All(static network => !network.Calls.IsEmpty), TimeSpan.Zero);
		await AdvanceUntilAsync(() => networks.All(static network => network.Calls.Count >= 2), TimeSpan.FromMilliseconds(10));

		Assert.True(networks.Select(static network => network.Calls.ElementAt(1)).Distinct().Count() > 10);

		foreach (SshCallHomeCaller caller in callers)
		{
			await caller.DisposeAsync();
		}
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-021")]
	public async Task StoppedCaller_DoesNotCallAgain()
	{
		DialDouble network = new(_time);
		await using SshCallHomeCaller caller = new(CallerOptions(), Serve(new ServedConnection(answers: true)), network);
		await caller.StartAsync(Token);
		await AdvanceUntilAsync(() => !network.Calls.IsEmpty, TimeSpan.Zero);

		await caller.StopAsync(Token);
		_time.Advance(TimeSpan.FromMinutes(10));
		await Task.Delay(TimeSpan.FromMilliseconds(200), Token);

		Assert.Single(network.Calls);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-022")]
	public async Task CallerWithoutAPort_DoesNotStart()
	{
		DialDouble network = new(_time);
		SshCallHomeCallerOptions options = new() { Host = "client.example", TimeProvider = _time };
		await using SshCallHomeCaller caller = new(options, Serve(new ServedConnection(answers: true)), network);

		await Assert.ThrowsAsync<InvalidOperationException>(() => caller.StartAsync(Token).AsTask());

		Assert.Empty(network.Calls);
	}

	[Fact]
	[Trait("Case", "TC-CALLHOME-018")]
	public async Task ConnectionThatDoesNotOpen_IsGivenUpAndTriedAgain()
	{
		DialDouble network = new(_time) { Hangs = true };
		await using SshCallHomeCaller caller = new(CallerOptions(), Serve(new ServedConnection(answers: true)), network);
		await caller.StartAsync(Token);

		// The clock stands until the first call is noted, so that its time is the one its limit started at.
		await AdvanceUntilAsync(() => !network.Calls.IsEmpty, TimeSpan.Zero);
		await AdvanceUntilAsync(() => network.Calls.Count >= 2, TimeSpan.FromSeconds(1));

		DateTimeOffset[] calls = [.. network.Calls.Take(2)];

		// 30 seconds for the connection and the first delay.
		Assert.InRange((calls[1] - calls[0]).TotalSeconds, 31, 34);
	}

	private static Func<ISshCarrier, CancellationToken, ValueTask<ISshConnection>> Serve(ISshConnection connection) =>
		(_, _) => ValueTask.FromResult(connection);

	// Without the random part the delays are exact.
	private SshCallHomeCallerOptions CallerOptions() => new()
	{
		Host = "client.example",
		Port = 7000,
		Jitter = static () => 0,
		TimeProvider = _time,
	};

	private async Task<SshCallHomeCaller> StartServingAsync(ServedConnection connection, DialDouble network)
	{
		TaskCompletionSource served = new(TaskCreationOptions.RunContinuationsAsynchronously);
		SshCallHomeCaller caller = new(
			CallerOptions(),
			(_, _) =>
			{
				served.TrySetResult();

				return ValueTask.FromResult<ISshConnection>(connection);
			},
			network);
		await caller.StartAsync(Token);
		await served.Task.WaitAsync(Token);
		await Task.Delay(TimeSpan.FromMilliseconds(100), Token);

		return caller;
	}

	// Each step is followed by a pause, so that what a timer released can set its next one.
	private async Task AdvanceUntilAsync(Func<bool> reached, TimeSpan step)
	{
		while (!reached())
		{
			Token.ThrowIfCancellationRequested();
			_time.Advance(step);
			await Task.Delay(TimeSpan.FromMilliseconds(5), Token);
		}
	}
}
