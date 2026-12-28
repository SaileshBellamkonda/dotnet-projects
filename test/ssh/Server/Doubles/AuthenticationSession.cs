// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Security.Cryptography;

using GoldBull.Ssh.Server.Authentication;

using Microsoft.Extensions.DependencyInjection;

namespace GoldBull.Ssh.Server.Doubles;

/// <summary>
/// The server's authentication alone over one in-memory connection, without a server host: a transport that is accepted
/// and handed to <see cref="SshServerAuthentication"/>, and a client peer on the other end.
/// </summary>
internal sealed class AuthenticationSession : IAsyncDisposable
{
	private readonly ServiceProvider _provider;
	private readonly SshEcdsaPrivateKey _hostKey;
	private SshTransport? _server;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private AuthenticationSession(Action<ISshBuilder>? algorithms)
	{
		ServiceCollection services = new();
		ISshBuilder builder = services.AddSsh();
		algorithms?.Invoke(builder);
		_provider = services.BuildServiceProvider();
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
	}

	/// <summary>Gets the address the server sees the client at.</summary>
	public static IPEndPoint Source { get; } = new(IPAddress.Parse("192.0.2.10"), 50000);

	public ClientPeer Client { get; private set; } = null!;

	/// <summary>Gets what the server's authentication came to.</summary>
	public Task<SshAuthenticatedUser> Login { get; private set; } = null!;

	public SshTransport Server => _server ?? throw new InvalidOperationException("The server has no transport.");

	/// <summary>Connects and asks for the authentication service.</summary>
	public static async Task<AuthenticationSession> StartAsync(
		Func<ISshRegistry, SshServerAuthenticationSettings> settings,
		CancellationToken cancellationToken,
		Action<ISshBuilder>? algorithms = null,
		ISshAuditRecorder? audit = null)
	{
		AuthenticationSession session = new(algorithms);
		(InMemoryCarrier near, InMemoryCarrier far) = InMemoryCarrier.CreatePair();
		session.Login = session.ServeAsync(far, settings, audit, cancellationToken);
		session.Client = await ClientPeer.HandshakeAsync(near, cancellationToken, algorithms);

		return session;
	}

	public async ValueTask DisposeAsync()
	{
		await Client.DisposeAsync();

		try
		{
			await Login;
		}
		catch (Exception exception) when (exception is SshException or OperationCanceledException)
		{
			// The connection ends under a login that was not finished.
		}

		if (_server is not null)
		{
			await _server.DisposeAsync();
		}

		await _provider.DisposeAsync();
		_hostKey.Dispose();
	}

	private async Task<SshAuthenticatedUser> ServeAsync(
		InMemoryCarrier carrier,
		Func<ISshRegistry, SshServerAuthenticationSettings> settings,
		ISshAuditRecorder? audit,
		CancellationToken cancellationToken)
	{
		ISshRegistry registry = _provider.GetRequiredService<ISshRegistry>();
		SshServerTransportOptions options = new() { Registry = registry, HostKeys = [_hostKey] };
		_server = await SshTransport.AcceptAsync(carrier, options, cancellationToken);

		return await new SshServerAuthentication(settings(registry)).RunAsync(_server, Source, accepted: null, audit, cancellationToken);
	}
}
