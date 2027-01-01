// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The channel provider and the teardown against a real OpenSSH server: what the in-process server cannot say (separate standard error, the exit status of a real shell, forwarding that is a real
/// <c>sshd</c> decision) and a close loop that checks the server side too.
/// </summary>
/// <param name="fixture">The container of the Docker tier.</param>
[Trait("Category", "Docker")]
[Collection(OpenSshCollection.NAME)]
public sealed class OpenSshChannelTests(OpenSshLabFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	private const string HOLDING_COMMAND = "echo started; sleep 300";

	private const int CLOSE_LOOP_CYCLES = 20;

	/// <summary>A command's output and exit status arrive, its standard error is a stream of its own, standard input reaches it and ends with the completion of writing, and concurrent commands do not mix.</summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task Exec_ReturnsOutputStatusAndSeparateStandardError_AndTakesInput()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();
		SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
		await using SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(), ct);
		SshChannelProvider provider = transport.Channels;

		ChannelScenarios.CapabilitiesAreReported(provider, SshOptions.DEFAULT_MAX_CONCURRENT_CHANNELS);
		await ChannelScenarios.ExecReturnsOutputAndStatusAsync(provider, "sh -c 'echo hello-exec; exit 7'", "hello-exec\n", 7, ct);
		await ChannelScenarios.ExecSeparatesStandardErrorAsync(provider, ct);
		await ChannelScenarios.ExecStandardInputEndsWithCompleteWritingAsync(provider, "cat", ct);
		await ChannelScenarios.ConcurrentOpensAreIndependentAsync(provider, SshOptions.DEFAULT_MAX_CONCURRENT_CHANNELS - 1, ct);
		await ChannelScenarios.CancelledReadReturnsPromptlyAsync(provider, HOLDING_COMMAND, ct);
		await ChannelScenarios.DisposeOfARunningChannelIsBoundedAsync(transport, HOLDING_COMMAND, ct);
		await AuthenticationScenarios.AssertShellAnswersAsync(transport, ct);
	}

	/// <summary>
	/// A channel that carries a TCP connection through the server: with forwarding switched on, a connection to the server's own <c>sshd</c> returns its banner and carries what the test sends; a
	/// port nobody listens on fails the open or ends the stream without data. The shell is untouched.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task DirectTcpIp_ReachesAServiceBehindTheServer_AndAClosedPortEndsTheStream()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(["AllowTcpForwarding yes"], ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			await using SshShellTransport transport = (SshShellTransport)await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(), ct);

			await using (ISshChannel channel = await transport.Channels.OpenDirectTcpIpAsync("127.0.0.1", SshLabScripts.SSH_PORT, cancellationToken: ct))
			{
				byte[] banner = await StreamReading.ReadExactlyAsync(channel.Stream, "SSH-2.0-".Length, TimeSpan.FromSeconds(20), ct);
				Assert.Equal("SSH-2.0-", Encoding.ASCII.GetString(banner));
				await channel.Stream.WriteAsync("SSH-2.0-nt-test\r\n"u8.ToArray(), ct);
			}

			await ChannelScenarios.DirectTcpIpToARefusedTargetEndsTheStreamAsync(transport.Channels, "127.0.0.1", 1, ct);
			Assert.True(await StreamReading.PollAsync(() => transport.Connection.OpenChannels == 1, TimeSpan.FromSeconds(10), ct), "A slot was not given back.");
			await AuthenticationScenarios.AssertShellAnswersAsync(transport, ct);
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// Connect, use and close twenty times against the real server: every close finishes within its bound with nothing abandoned, and when the loop is over the server holds no session of the
	/// loop (the monitor and session processes of <c>sshd</c> are gone), so client-first teardown ends the connection for the server as well as for the client.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task CloseLoop_TwentyCycles_AllCloseWithinTheBound_AndTheServerKeepsNoSession()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();
		SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
		TimeSpan closeBound = TimeSpan.FromSeconds(5);
		int abandoned = 0;
		List<double> closes = [];

		for (int cycle = 0; cycle < CLOSE_LOOP_CYCLES; cycle++)
		{
			IDeviceTransport transport = await SshHarness.Factory(endpoint.Pinned())
				.CreateAsync(SshHarness.Request(endpoint.Host, endpoint.Port, endpoint.User, endpoint.Password, closeTimeout: closeBound, onAbandoned: _ => Interlocked.Increment(ref abandoned)), ct);
			await AuthenticationScenarios.AssertShellAnswersAsync(transport, ct);

			Stopwatch watch = Stopwatch.StartNew();
			await transport.DisposeAsync();
			watch.Stop();
			closes.Add(watch.Elapsed.TotalMilliseconds);
			Assert.True(watch.Elapsed < closeBound, $"Cycle {cycle}: the close took {watch.Elapsed.TotalSeconds:0.0} s.");
		}

		Assert.Equal(0, Volatile.Read(ref abandoned));
		Assert.True(
			await StreamReading.PollAsync(async () => (await lab.FindSessionProcessesAsync(ct)).Count == 0, TimeSpan.FromSeconds(20), TimeSpan.FromMilliseconds(200), ct),
			"The server still holds a session of the close loop.");
		closes.Sort();
		TestMetrics.Report($"OpenSSH close loop: {CLOSE_LOOP_CYCLES}/{CLOSE_LOOP_CYCLES} closed, close p50 {closes[closes.Count / 2]:0.0} ms, max {closes[^1]:0.0} ms, abandoned {abandoned}, no session left on the server");
	}
}
