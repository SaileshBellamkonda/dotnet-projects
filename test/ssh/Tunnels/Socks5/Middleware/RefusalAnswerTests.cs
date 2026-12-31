// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

// Specification: none (GoldBull design).

using System.Diagnostics.CodeAnalysis;

using GoldBull.Ssh.Client.Authentication;
using GoldBull.Ssh.Client.Connections;
using GoldBull.Ssh.Client.Features;
using GoldBull.Ssh.Client.Middleware;
using GoldBull.Ssh.Middleware;
using GoldBull.Ssh.Tunnels.Socks5.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Tunnels.Socks5.Middleware;

/// <summary>A forwarding the client's middleware refuses is answered as refused (RFC 1928 section 6).</summary>
/// <remarks>Specification: none (GoldBull design).</remarks>
[SuppressMessage("Naming", "CA1707:Identifiers should not contain underscores", Justification = "Underscores improve readability in test method names.")]
public sealed class RefusalAnswerTests : IDisposable
{
	private const string OWNER = "Contoso.Ssh.Tests";

	private readonly CancellationTokenSource _timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);

	public RefusalAnswerTests() => _timeout.CancelAfter(TimeSpan.FromSeconds(30));

	private CancellationToken Token => _timeout.Token;

	public void Dispose() => _timeout.Dispose();

	[Fact]
	[Trait("Case", "TC-MWCLI-024")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The dialogue owns the client.")]
	public async Task RefusedForwarding_GetsReplyNotAllowed()
	{
		await using PeerSshServer server = new();
		ForwardingChannelHandler channels = new();
		server.ChannelHandlers.Add(channels);
		InMemoryCarrierConnector network = new();
		await using ServiceProvider provider = Client(network, new Refusing());
		await using ISshConnection connection = await ConnectAsync(server, provider, network, Token);
		await using SshSocks5Forwarding forwarding = await connection.ForwardDynamicSocks5Async(cancellationToken: Token);
		System.Net.Sockets.TcpClient local = new();
		await local.ConnectAsync(System.Net.IPAddress.Loopback, forwarding.Binding.Port, Token);
		using SocksDialogue dialogue = new(local);
		await dialogue.OfferAsync([0], Token);

		byte reply = await dialogue.RequestAsync(SocksDialogue.ConnectToName("db.example.com"), Token);

		Assert.Equal(2, reply);
		Assert.Empty(channels.Targets);
	}

	// A connection of the client, whose middleware is what a front of the tunnel meets.
	private static async Task<ISshConnection> ConnectAsync(PeerSshServer server, ServiceProvider provider, InMemoryCarrierConnector network, CancellationToken cancellationToken = default)
	{
		Task<SshConnection> serving = Task.Run(async () => await server.AcceptAsync(await network.AcceptAsync(cancellationToken), cancellationToken), cancellationToken);
		ISshConnection connection = await provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = PeerSshServer.HOST,
				UserName = PeerSshServer.USER,
				HostTrust = new SshHostTrust { Verifier = new Trusting() },
				Credentials = new SshCredentialSet { Methods = [new SshPasswordAuthenticationMethod(new FixedPassword())] },
			},
			cancellationToken);
		await serving;

		return connection;
	}

	private static ServiceProvider Client(InMemoryCarrierConnector network, Refusing middleware)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, network));
		builder.AddMiddleware(OWNER, "refusing", middleware);

		return services.BuildServiceProvider();
	}

	private sealed class Refusing : ISshClientMiddleware<SshClientForwardingMiddlewareContext>
	{
		public ValueTask InvokeAsync(
			SshClientForwardingMiddlewareContext context,
			SshMiddlewareNext<SshClientForwardingMiddlewareContext> next,
			CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
	}

	private sealed class Trusting : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}

	private sealed class FixedPassword : ISshPasswordProvider
	{
		public ValueTask<char[]?> GetPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(PeerSshServer.PASSWORD.ToCharArray());

		public ValueTask<char[]?> GetNewPasswordAsync(SshPasswordRequest request, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<char[]?>(null);
	}
}
