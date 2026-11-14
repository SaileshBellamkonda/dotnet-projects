// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.TestKit.Fixtures;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The server's own keep-alive probes against a real OpenSSH server. The in-process server cannot decide this: it probes with global requests, which the SSH library always answers, while OpenSSH
/// probes with a channel request that the library answers with a failure unless the transport removes it from the requests the library knows, and a probe that is answered with a failure counts as an
/// answer. The pair below is the proof: the same server and the same silent command, once with the probes answered (the transport as shipped) and once with them left to the library.
/// </summary>
/// <param name="fixture">The container of the Docker tier.</param>
[Trait("Category", "Docker")]
[Collection(OpenSshCollection.NAME)]
public sealed class OpenSshProbeTests(OpenSshLabFixture fixture)
{
	private const int TIMEOUT_MILLISECONDS = 240_000;

	// The text of the command holds "$((40+2))" and the marker is "done-42": a terminal echoes the command line, and the marker must only appear once the command has run.
	private const string SILENT_COMMAND = "sleep 9; echo done-$((40+2))";

	private const string DONE_MARKER = "done-42";

	private const string CLIENT_TIMEOUT_LINE = "client not responding";

	private static readonly string[] _shortServerWindow = ["LogLevel INFO", "ClientAliveInterval 2", "ClientAliveCountMax 2"];

	/// <summary>
	/// A command that prints nothing for nine seconds completes under a server that probes after two idle seconds and ends the session after two unanswered probes (a window of about six
	/// seconds). The probes are answered, so the server logs no timeout for the session and the output arrives.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ServerProbe2x2_9sSilentCommandCompletes()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(_shortServerWindow, ct);
			string effective = await lab.ExecAsync($"sshd.pam -T -f {SshLabScripts.CONFIG_FILE} | grep -i -E '^clientalive(interval|countmax) '", ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			int timeoutsBefore = await lab.CountLogAsync(CLIENT_TIMEOUT_LINE, ct);
			await using IDeviceTransport transport = await SshHarness.Factory(endpoint.Pinned()).CreateAsync(endpoint.Request(), ct);

			TimeSpan took = await ProbeScenarios.ServerProbe2x2_9sSilentCommandCompletesAsync(transport, SILENT_COMMAND, DONE_MARKER, ct);
			await lab.SyncLogAsync(ct);

			Assert.Equal("clientalivecountmax 2\nclientaliveinterval 2", string.Join('\n', effective.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Order(StringComparer.Ordinal)));
			Assert.Equal(timeoutsBefore, await lab.CountLogAsync(CLIENT_TIMEOUT_LINE, ct));
			TestMetrics.Report($"OpenSSH ServerProbe2x2_9sSilentCommandCompletes: silent command took {took.TotalSeconds:0.00} s, server logged no timeout");
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}

	/// <summary>
	/// The negative control of the test above: with the probes left to the SSH library (the transport does not remove the request the library knows), the same server cuts the same session during the
	/// silence and logs <c>client not responding</c> for it. The keep-alive the library sends on its own (ten seconds) is too slow to help, which is the behaviour this transport was written to fix.
	/// </summary>
	[Fact(Timeout = TIMEOUT_MILLISECONDS)]
	public async Task ServerProbe2x2_WithTheProbesLeftToTheLibrary_TheServerCutsTheSession()
	{
		CancellationToken ct = TestContext.Current.CancellationToken;
		SshLab lab = await fixture.RequireAsync();

		try
		{
			await lab.ApplySshdConfigAsync(_shortServerWindow, ct);
			SshScenarioEndpoint endpoint = OpenSshLabFixture.EndpointOf(lab);
			SshOptions options = endpoint.Pinned();
			options.AnswerServerProbes = false;
			int timeoutsBefore = await lab.CountLogAsync(CLIENT_TIMEOUT_LINE, ct);
			await using IDeviceTransport transport = await SshHarness.Factory(options).CreateAsync(endpoint.Request(), ct);

			TimeSpan cutAfter = await ProbeScenarios.UnansweredProbesCutTheSessionAsync(transport, SILENT_COMMAND, DONE_MARKER, ct);

			Assert.Equal(timeoutsBefore + 1, await lab.WaitForLogCountAsync(CLIENT_TIMEOUT_LINE, timeoutsBefore + 1, ct));
			TestMetrics.Report($"OpenSSH negative control (probes left to the library): the server cut the session after {cutAfter.TotalSeconds:0.00} s and logged the timeout");
		}
		finally
		{
			await lab.RestoreAsync(CancellationToken.None);
		}
	}
}
