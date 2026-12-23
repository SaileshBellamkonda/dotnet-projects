// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Tunnels.Tcp.Doubles;

/// <summary>A client with TCP forwarding, unless a test leaves it out to speak for itself.</summary>
internal sealed class ForwardingClient : IAsyncDisposable
{
	public const string HOST = "server.example";
	public const string USER = "tester";
	public const string PASSWORD = "correct-horse";
	public const string OWNER = "Contoso.Ssh.Tests";

	private readonly ServiceProvider _provider;

	public ForwardingClient(
		ISshCarrierConnector connector,
		bool tcpForwarding = true,
		Action<ISshClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, connector));

		if (tcpForwarding)
		{
			builder.ConfigureForwarding(forwarding => forwarding.AddTcpForwarding(OWNER));
		}

		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
		Client = _provider.GetRequiredService<ISshClient>();
	}

	public ISshClient Client { get; }

	public ISshConnectionPool Pool => _provider.GetRequiredService<ISshConnectionPool>();

	/// <summary>Makes an identity that trusts the server's key and offers one password.</summary>
	public static SshConnectionIdentity Identity(
		string hostName = HOST,
		string password = PASSWORD,
		SshHostKeyDecision decision = SshHostKeyDecision.Trusted) => new()
		{
			HostName = hostName,
			UserName = USER,
			HostTrust = new SshHostTrust { Verifier = new FixedVerifier(decision) },
			Credentials = new SshCredentialSet { Methods = [new PasswordMethod(password)] },
		};

	public Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken) =>
		Client.ConnectAsync(Identity(), cancellationToken).AsTask();

	public ValueTask DisposeAsync() => _provider.DisposeAsync();

	private sealed class FixedVerifier(SshHostKeyDecision decision) : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = decision });
	}

	/// <summary>A password method as a consumer would supply one (RFC 4252 section 8).</summary>
	private sealed class PasswordMethod(string password) : ISshClientAuthenticationMethod
	{
		public string Name => "password";

		public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
		{
			await context.SendRequestAsync(new PeerDataWriter().WriteBoolean(false).WriteString(password).ToArray(), cancellationToken);
			await context.ReceiveAsync(cancellationToken);
		}
	}
}
