// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.NetTiller.Protocol.Ssh;

/// <summary>
/// The server's keep-alive probes, and what the SSH client is asked to connect with.
/// </summary>
[Collection(SshExclusiveCollection.NAME)]
public sealed class ProbeTests
{
	private static CancellationToken Ct => TestContext.Current.CancellationToken;

	/// <summary>
	/// The in-process server probes with global requests, so this test cannot tell a client that answers the channel-level probe of OpenSSH from one that does not: the Docker tier does (with a negative
	/// control). What it does prove is that the shell survives nine silent seconds under a server that probes every two.
	/// </summary>
	[Fact]
	public async Task ServerProbe2x2_9sSilentCommandCompletes_InProcess()
	{
		await using CarrierServer server = await CarrierServer.StartAsync(new CarrierServerOptions { KeepaliveIdle = TimeSpan.FromSeconds(2) }, cancellationToken: Ct);
		await using SshShellTransport transport = await SshHarness.ConnectAsync(server, Ct);
		_ = await SshHarness.ReadUntilAsync(transport, "lab$ ", TimeSpan.FromSeconds(20), Ct);

		TimeSpan took = await ProbeScenarios.ServerProbe2x2_9sSilentCommandCompletesAsync(transport, "silent 9", "silent done", Ct);

		TestMetrics.Report($"in-process ServerProbe2x2_9sSilentCommandCompletes: silent command took {took.TotalSeconds:0.00} s");
	}

	[Fact]
	public void Identity_CarriesTheEndpointTheUserAndTheHostCheck()
	{
		using SshConnectionContext context = CreateContext();

		Assert.Equal("device.example", context.Identity.HostName);
		Assert.Equal(22, context.Identity.Port);
		Assert.Equal("netops", context.Identity.UserName);
		Assert.Same(context, context.Identity.HostTrust?.Verifier);
		Assert.Null(context.Identity.CarrierConnector);
	}

	[Fact]
	public void ConfigureConnectionIdentity_ChangesTheIdentity_ButCannotReplaceTheHostCheck()
	{
		using SshConnectionContext context = CreateContext(configure: static identity => identity with { UserName = "changed", HostTrust = new SshHostTrust { Verifier = new HostKeyOfAnother() } });

		Assert.Equal("changed", context.Identity.UserName);
		Assert.Same(context, context.Identity.HostTrust?.Verifier);
	}

	[Fact]
	public void Identity_AuthenticationChain_FollowsTheCredentials()
	{
		using SshConnectionContext passwordOnly = CreateContext();
		using SshConnectionContext passwordWithoutInteractive = CreateContext(allowKeyboardInteractive: false);
		using SshConnectionContext keyAndPassword = CreateContext(privateKey: ClientKeyMaterial.Create().PrivateKey);

		Assert.Equal(["password", "keyboard-interactive"], passwordOnly.Identity.Credentials?.Methods.Select(static method => method.Name));
		Assert.Equal(["password"], passwordWithoutInteractive.Identity.Credentials?.Methods.Select(static method => method.Name));
		Assert.Equal(["publickey", "password", "keyboard-interactive"], keyAndPassword.Identity.Credentials?.Methods.Select(static method => method.Name));
	}

	private sealed class HostKeyOfAnother : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}

	private static SshConnectionContext CreateContext(bool allowKeyboardInteractive = true, string? privateKey = null, Func<SshConnectionIdentity, SshConnectionIdentity>? configure = null) =>
		SshConnectionContextFactory.Create(
			"device.example",
			22,
			new SshCredentials("netops", "pw", privateKey, null, null),
			new SshConnectionSettings(
				6,
				allowKeyboardInteractive,
				SshHostKeyVerificationMode.AcceptAny,
				new Dictionary<string, string>(),
				configure,
				Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance),
			SshHarness.Stack.Registry);
}
