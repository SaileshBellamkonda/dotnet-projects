// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Agent.Doubles;

/// <summary>The client library over in-memory carriers, with agent forwarding added unless a test speaks for itself.</summary>
internal sealed class AgentSshClient : IAsyncDisposable
{
	private readonly ServiceProvider _provider;

	public AgentSshClient(
		ISshCarrierConnector connector,
		bool forwarding = true,
		Action<SshAgentForwardingOptions>? options = null,
		Action<ISshClientBuilder>? configure = null,
		Action<IServiceCollection>? before = null)
	{
		ServiceCollection services = new();
		before?.Invoke(services);
		ISshClientBuilder builder = services.AddSshClient();
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(AgentHarness.OWNER, connector));

		if (forwarding)
		{
			builder.ConfigureForwarding(scope => scope.AddAgentForwarding(AgentHarness.OWNER, options));
		}

		configure?.Invoke(builder);
		_provider = services.BuildServiceProvider();
	}

	public ISshSessionClient Sessions => _provider.GetRequiredService<ISshSessionClient>();

	/// <summary>Connects with <paramref name="method"/>, or with the password of the test servers.</summary>
	public Task<ISshConnection> ConnectAsync(CancellationToken cancellationToken, ISshClientAuthenticationMethod? method = null) =>
		_provider.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = PeerSshServer.HOST,
				UserName = PeerSshServer.USER,
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = [method ?? new PasswordMethod()] },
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
			await context.SendRequestAsync(new PeerDataWriter().WriteBoolean(false).WriteString(PeerSshServer.PASSWORD).ToArray(), cancellationToken).ConfigureAwait(false);
			await context.ReceiveAsync(cancellationToken).ConfigureAwait(false);
		}
	}
}
