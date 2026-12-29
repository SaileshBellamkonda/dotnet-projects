// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Authentication;
using GoldBull.Ssh.Server.Authority;
using GoldBull.Ssh.Server.Doubles;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Separation;

/// <summary>
/// The in-process authority behind a server transport that holds no host key, and a client peer on the other end.
/// </summary>
internal sealed class AuthorityHarness : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private SshTransport? _server;
	private Task<ClientPeer> _connecting = null!;
	private ClientPeer? _client;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private AuthorityHarness()
	{
		ServiceCollection services = new();
		services.AddSsh();
		_provider = services.BuildServiceProvider();
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	}

	public SshInProcessAuthority Authority { get; private set; } = null!;

	public ClientPeer Client => _client!;

	public SshTransportConversation Conversation => new(_server!);

	public ISshRegistry Registry => _server!.Registry;

	public SshTransport Server => _server!;

	public SshPublicKey HostKey => _hostKey.PublicKey;

	/// <summary>Gets the authentication the authority runs; only after <see cref="Authenticate"/>.</summary>
	public Task<SshAuthenticatedUser> Login { get; private set; } = null!;

	/// <summary>Connects through the key exchange of the authority; authentication is not started.</summary>
	public static async Task<AuthorityHarness> ConnectAsync(
		Func<ISshRegistry, SshServerAuthenticationSettings> settings,
		CancellationToken cancellationToken,
		ISshAuditRecorder? audit = null)
	{
		AuthorityHarness harness = new();
		ISshRegistry registry = harness._provider.GetRequiredService<ISshRegistry>();
		harness.Authority = new SshInProcessAuthority(
			new SshServerAuthentication(settings(registry)),
			new SshServerTransportOptions { Registry = registry, HostKeys = [harness._hostKey] },
			Doubles.AuthenticationSession.Source,
			audit);
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		Task serving = harness.AcceptAsync(far, registry, cancellationToken);
		// The client asks for the service at once; the answer comes when the authority runs.
		harness._connecting = ClientPeer.HandshakeAsync(near, cancellationToken);
		await serving;

		return harness;
	}

	/// <summary>Starts authentication and waits until the client has the service.</summary>
	public async Task AuthenticateAsync(CancellationToken cancellationToken)
	{
		Login = Authority.AuthenticateAsync(Conversation, loggedIn: null, cancellationToken);
		_client = await _connecting;
	}

	public async ValueTask DisposeAsync()
	{
		if (_client is not null)
		{
			await _client.DisposeAsync();
		}

		if (_server is not null)
		{
			await _server.DisposeAsync();
		}

		if (Login is not null)
		{
			try
			{
				await Login;
			}
			catch (Exception exception) when (exception is SshException or OperationCanceledException)
			{
				// The connection ends under a login that was not finished.
			}
		}

		Authority.Dispose();
		await _provider.DisposeAsync();
		_hostKey.Dispose();
	}

	private async Task AcceptAsync(InMemoryCarrier carrier, ISshRegistry registry, CancellationToken cancellationToken) =>
		_server = await SshTransport.AcceptAsync(
			carrier,
			new SshServerTransportOptions { Registry = registry, HostKeys = [], KeyExchangeAuthority = Authority },
			cancellationToken);
}
