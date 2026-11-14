// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// What a real OpenSSH server does to the transport when it refuses to serve it: a session limit that is lower than the transport's own budget, and a peer that stops answering.
/// </summary>
/// <param name="fixture">The container of the Docker tier.</param>
[Trait("Category", "Docker")]
[Collection(OpenSshCollection.NAME)]
public sealed class OpenSshServerLimitTests(OpenSshLabFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	// Ends by itself when the channel is closed (its input ends), so the session of the server is freed with the channel; a command that keeps running would keep the session, and the limit, occupied.
	private const string HOLDING_COMMAND = "cat";

	/// <summary>
	/// The server allows two sessions (<c>MaxSessions 2</c>) and the shell is one of them. One command channel fits; the next is refused by the server, and the transport reports it as a busy device
	/// at once (the library would otherwise wait for a reply that does not come, or retry), keeps the connection and the shell alive, gives the slot back, and opens a channel again when one is free.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task MaxSessions_AChannelBeyondTheServersLimit_IsADeviceBusyFailure_AndTheConnectionSurvives()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(["MaxSessions 2"], ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			await using SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(), ct);
			SshChannelProvider provider = transport.Channels;
			Assert.True(provider.Capabilities.MaxConcurrentChannels > 2, "The transport's own budget must be above the server's limit, or the test would prove the budget.");

			ISshChannel first = await provider.OpenExecAsync(HOLDING_COMMAND, cancellationToken: ct);
			try
			{
				Stopwatch watch = Stopwatch.StartNew();
				DeviceBusyException refused = await Assert.ThrowsAsync<DeviceBusyException>(async () => await provider.OpenExecAsync(HOLDING_COMMAND, cancellationToken: ct));
				watch.Stop();

				Assert.True(watch.Elapsed < TimeSpan.FromSeconds(10), $"The refusal took {watch.Elapsed.TotalSeconds:0.0} s.");
				Assert.Contains("refused", refused.Message, StringComparison.Ordinal);
				Assert.True(transport.IsAlive);
				Assert.Equal(2, transport.Connection.OpenChannels);
				await AuthenticationScenarios.AssertShellAnswersAsync(transport, ct);
			}
			finally
			{
				await first.DisposeAsync();
			}

			Assert.True(await StreamReading.PollAsync(() => transport.Connection.OpenChannels == 1, TimeSpan.FromSeconds(10), ct), "The slot of the first channel was not given back.");
			await OpensWhenTheServerHasFreedTheSessionAsync(provider, ct);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// A peer that is on the network and says nothing: the session processes of the server are frozen (<c>SIGSTOP</c>) while a command is in flight. Aborting the transport returns at once, disposing it
	/// finishes within the close limit with nothing abandoned, and once the processes continue the server has no session of the stalled client left.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task FrozenServer_AbortReturnsAtOnce_DisposeIsBounded_AndNoSessionIsLeftBehind()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();
		TimeSpan closeTimeout = TimeSpan.FromSeconds(5);
		int abandoned = 0;

		try
		{
			await WaitForNoSessionProcessesAsync(lab, ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(endpoint.Pinned())
				.CreateAsync(SshHarness.Request(endpoint.Host, endpoint.Port, endpoint.User, endpoint.Password, closeTimeout: closeTimeout, onAbandoned: _ => Interlocked.Increment(ref abandoned)), ct);
			await transport.WriteAsync("sleep 3; echo late\n", ct);
			await WaitForProcessAsync(lab, "^sleep 3$", ct);
			IReadOnlyList<int> sessions = await lab.FindSessionProcessesAsync(ct);
			Assert.NotEmpty(sessions);
			await lab.SignalAsync("STOP", sessions, ct);

			Stopwatch abort = Stopwatch.StartNew();
			transport.Abort();
			abort.Stop();
			Stopwatch dispose = Stopwatch.StartNew();
			await transport.DisposeAsync();
			dispose.Stop();
			await lab.SignalAsync("CONT", sessions, ct);
			await WaitForNoSessionProcessesAsync(lab, ct);

			Assert.True(abort.Elapsed < TimeSpan.FromMilliseconds(500), $"Abort took {abort.Elapsed.TotalMilliseconds:0} ms.");
			Assert.True(dispose.Elapsed < closeTimeout + TimeSpan.FromSeconds(2), $"Dispose took {dispose.Elapsed.TotalSeconds:0.0} s.");
			Assert.False(transport.IsAlive);
			Assert.Equal(0, Volatile.Read(ref abandoned));
			TestMetrics.Report($"OpenSSH frozen server: abort {abort.Elapsed.TotalMilliseconds:0} ms, dispose {dispose.Elapsed.TotalMilliseconds:0} ms, abandoned closes {abandoned}");
		}
		finally
		{
			_ = await lab.TryExecAsync("for p in $(pgrep -f '^sshd-session\\.pam: '); do kill -CONT \"$p\"; done; true", CancellationToken.None);
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>The server frees the session a moment after it saw the channel close, so a channel opened right after the client closed one can still be refused: it must open within a few seconds.</summary>
	private static async Task OpensWhenTheServerHasFreedTheSessionAsync(SshChannelProvider provider, CancellationToken cancellationToken)
	{
		Stopwatch watch = Stopwatch.StartNew();
		while (true)
		{
			try
			{
				await ChannelScenarios.ExecReturnsOutputAndStatusAsync(provider, "echo again", "again\n", 0, cancellationToken);
				return;
			}
			catch (DeviceBusyException) when (watch.Elapsed < TimeSpan.FromSeconds(10))
			{
				await Task.Delay(TimeSpan.FromMilliseconds(100), cancellationToken);
			}
		}
	}

	private static async Task WaitForProcessAsync(SshLab lab, string commandLinePattern, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(20));
		while ((await lab.TryExecAsync($"pgrep -f {SshLabScripts.Quote(commandLinePattern)}", limit.Token)).ExitCode != 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(50), limit.Token);
		}
	}

	private static async Task WaitForNoSessionProcessesAsync(SshLab lab, CancellationToken cancellationToken)
	{
		using CancellationTokenSource limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
		limit.CancelAfter(TimeSpan.FromSeconds(20));
		while ((await lab.FindSessionProcessesAsync(limit.Token)).Count > 0)
		{
			await Task.Delay(TimeSpan.FromMilliseconds(100), limit.Token);
		}
	}
}
