// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Renci.SshNet;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The server's keep-alive probes, and what the transport changes in the connection information of the SSH library to make them work.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ProbeTests
{
	private const string KEEPALIVE_REQUEST = "keepalive@openssh.com";

	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// The in-process server probes with global requests, which the library always answers, so this test cannot tell a transport that answers the channel-level probe of OpenSSH from one that
	/// does not: the Docker tier does (with a negative control). What it does prove is that the shell survives nine silent seconds under a server that probes every two.
	/// </summary>
	[Fact]
	public async Task ServerProbe2x2_9sSilentCommandCompletes_InProcess()
	{
		using CarrierServer server = new(new CarrierServerOptions { KeepaliveIdle = TimeSpan.FromSeconds(2) });
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), Ct);

		TimeSpan took = await ProbeScenarios.ServerProbe2x2_9sSilentCommandCompletesAsync(transport, "silent 9", "silent done", Ct);

		TestMetrics.Report($"in-process ServerProbe2x2_9sSilentCommandCompletes: silent command took {took.TotalSeconds:0.00} s");
	}

	[Fact]
	public void ConnectionInfo_AnswersServerProbes_ByRemovingTheKnownRequest()
	{
		using SshConnectionContext context = CreateContext(answerServerProbes: true);

		Assert.False(context.ConnectionInfo.ChannelRequests.ContainsKey(KEEPALIVE_REQUEST));
	}

	[Fact]
	public void ConnectionInfo_KeepsTheLibrariesBehaviour_WhenAnsweringIsSwitchedOff()
	{
		using SshConnectionContext context = CreateContext(answerServerProbes: false);

		Assert.True(context.ConnectionInfo.ChannelRequests.ContainsKey(KEEPALIVE_REQUEST));
	}

	[Fact]
	public void ConnectionInfo_CarriesTheCarrierRules()
	{
		using SshConnectionContext context = CreateContext(answerServerProbes: true);

		Assert.Equal(6, context.ConnectionInfo.MaxSessions);
		Assert.Equal(TimeSpan.FromSeconds(7), context.ConnectionInfo.Timeout);
		Assert.Equal(1, context.ConnectionInfo.RetryAttempts);
		Assert.Equal(Encoding.UTF8, context.ConnectionInfo.Encoding);
	}

	[Fact]
	public void ConnectionInfo_Hook_RunsLast_AndCanUndoTheDefaults()
	{
		using SshConnectionContext context = CreateContext(answerServerProbes: true, configure: static info => info.Timeout = TimeSpan.FromSeconds(99));

		Assert.Equal(TimeSpan.FromSeconds(99), context.ConnectionInfo.Timeout);
	}

	[Fact]
	public void ConnectionInfo_AuthenticationChain_FollowsTheCredentials()
	{
		using SshConnectionContext passwordOnly = CreateContext(answerServerProbes: true);
		using SshConnectionContext passwordWithoutInteractive = CreateContext(answerServerProbes: true, allowKeyboardInteractive: false);
		using SshConnectionContext keyAndPassword = CreateContext(answerServerProbes: true, privateKey: ClientKeyMaterial.Create().PrivateKey);

		Assert.Equal(["password", "keyboard-interactive"], passwordOnly.ConnectionInfo.AuthenticationMethods.Select(static method => method.Name));
		Assert.Equal(["password"], passwordWithoutInteractive.ConnectionInfo.AuthenticationMethods.Select(static method => method.Name));
		Assert.Equal(["publickey", "password", "keyboard-interactive"], keyAndPassword.ConnectionInfo.AuthenticationMethods.Select(static method => method.Name));
	}

	private static SshConnectionContext CreateContext(bool answerServerProbes, bool allowKeyboardInteractive = true, string? privateKey = null, Action<ConnectionInfo>? configure = null) =>
		SshConnectionContextFactory.Create(
			"device.example",
			22,
			"device.example",
			22,
			new SshCredentials("netops", "pw", privateKey, null, null),
			new SshConnectionSettings(
				TimeSpan.FromSeconds(7),
				Encoding.UTF8,
				6,
				allowKeyboardInteractive,
				SshHostKeyVerificationMode.AcceptAny,
				new Dictionary<string, string>(),
				configure,
				answerServerProbes,
				Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance));
}
