// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Tunnels.X11.Doubles;

/// <summary>A client with X11 forwarding, unless a test leaves it out to speak for itself.</summary>
internal sealed class X11Client : IAsyncDisposable
{
	public const string OWNER = "Contoso.Ssh.Tests";

	private readonly ServiceProvider _provider;

	public X11Client(ISshCarrierConnector connector, bool x11Forwarding = true, Action<ISshClientBuilder>? configure = null)
	{
		ServiceCollection services = new();
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, connector));

		if (x11Forwarding)
		{
			builder.ConfigureForwarding(forwarding => forwarding.AddX11Forwarding(OWNER));
		}

		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	public ISshSessionClient Sessions => _provider.GetRequiredService<ISshSessionClient>();

	public Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken) =>
		_provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = PeerSshServer.HOST,
				UserName = PeerSshServer.USER,
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = [new PasswordMethod()] },
			},
			cancellationToken).AsTask();

	public ValueTask DisposeAsync() => _provider.DisposeAsync();

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}

	/// <summary>A password method as a consumer would supply one (RFC 4252 section 8).</summary>
	private sealed class PasswordMethod : ISshClientAuthenticationMethod
	{
		public string Name => "password";

		public SshTransportProtections RequiredProtection => SshTransportProtections.Confidentiality | SshTransportProtections.Integrity;

		public IReadOnlyList<SshMessageDeclaration> Messages => [];

		public async ValueTask AuthenticateAsync(ISshClientAuthenticationContext context, CancellationToken cancellationToken = default)
		{
			await context.SendRequestAsync(new PeerDataWriter().WriteBoolean(false).WriteString(PeerSshServer.PASSWORD).ToArray(), cancellationToken);
			await context.ReceiveAsync(cancellationToken);
		}
	}
}
