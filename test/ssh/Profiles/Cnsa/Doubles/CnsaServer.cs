// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Profiles.Cnsa.Doubles;

/// <summary>
/// A server of the library with the profile and every authentication method enabled, and a client transport that
/// writes the authentication messages itself. Every public key is trusted.
/// </summary>
internal sealed class CnsaServer : IAsyncDisposable
{
	private readonly ServiceProvider _server;
	private readonly ServiceProvider _client;
	private readonly SshEcdsaPrivateKey _hostKey = CnsaHost.HostKey();
	private readonly InMemoryCarrierConnector _connector = new();
	private SshTransport? _transport;

	private CnsaServer()
	{
		ServiceCollection services = new();
		ISshServerBuilder server = services.AddSshServer().UseCnsaProfile(CnsaHost.OWNER);
		server.AddHostKey(CnsaHost.OWNER, "test", _hostKey);
		Verifiers verifiers = new();
		server.UsePublicKeyVerifier(CnsaHost.OWNER, verifiers);
		server.UsePasswordVerifier(CnsaHost.OWNER, verifiers);
		server.UseHostBasedVerifier(CnsaHost.OWNER, verifiers);
		server.UseInteractiveAuthenticator(CnsaHost.OWNER, verifiers);
		server.UseListener(CnsaHost.OWNER, new CarrierListenerFactory(_connector));
		_server = services.BuildServiceProvider();
		_client = CnsaHost.Create(profile: false);
	}

	/// <summary>Starts the server and connects a client transport that has asked for user authentication.</summary>
	public static async Task<CnsaServer> StartAsync(CancellationToken cancellationToken)
	{
		CnsaServer host = new();
		host._server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in host._server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		ISshCarrier carrier = await host._connector.ConnectAsync(new DnsEndPoint("server.example.test", 22), cancellationToken).ConfigureAwait(false);
		SshClientTransportOptions options = new()
		{
			Registry = CnsaHost.Registry(host._client),
			HostName = "server.example.test",
			HostKeyVerifier = new CnsaHost.TrustingVerifier(),
		};
		host._transport = await SshTransport.ConnectAsync(carrier, options, cancellationToken).ConfigureAwait(false);
		await host._transport.RequestServiceAsync("ssh-userauth", cancellationToken).ConfigureAwait(false);

		return host;
	}

	/// <summary>Sends one authentication request and returns the answer.</summary>
	public async Task<SshMessage> RequestAsync(string method, ReadOnlyMemory<byte> fields, CancellationToken cancellationToken)
	{
		SshAuthenticationRequest request = new() { UserName = "alice", ServiceName = "ssh-connection", MethodName = method, MethodFields = fields };
		await _transport!.SendAsync(SshAuthenticationMessages.Request(request), cancellationToken).ConfigureAwait(false);

		return await _transport.ReceiveAsync(cancellationToken).ConfigureAwait(false);
	}

	public async ValueTask DisposeAsync()
	{
		if (_transport is not null)
		{
			await _transport.DisposeAsync().ConfigureAwait(false);
		}

		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _client.DisposeAsync().ConfigureAwait(false);
		await _server.DisposeAsync().ConfigureAwait(false);
		_hostKey.Dispose();
	}

	private sealed class Verifiers : ISshPublicKeyVerifier, ISshPasswordVerifier, ISshHostBasedVerifier, ISshInteractiveAuthenticator
	{
		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPublicKeyVerification { Accepted = true });

		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException("No password is sent.");

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException("No password is sent.");

		public ValueTask<bool> VerifyAsync(SshHostBasedAttempt attempt, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException("No host-based request is sent.");

		public ValueTask<bool> AuthenticateAsync(ISshInteractiveConversation conversation, CancellationToken cancellationToken = default) =>
			throw new NotSupportedException("The method is not offered, so no conversation starts.");
	}

	private sealed class CarrierListenerFactory(InMemoryCarrierConnector connector) : ISshServerListenerFactory
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshServerListener>(new CarrierListener(connector));
	}

	private sealed class CarrierListener(InMemoryCarrierConnector connector) : ISshServerListener
	{
		private readonly CancellationTokenSource _disposed = new();

		public EndPoint? LocalEndPoint => null;

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ObjectDisposedException.ThrowIf(_disposed.IsCancellationRequested, this);
			using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(_disposed.Token, cancellationToken);

			try
			{
				return await connector.AcceptAsync(either.Token).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (_disposed.IsCancellationRequested)
			{
				throw new ObjectDisposedException(nameof(CarrierListener));
			}
		}

		public async ValueTask DisposeAsync()
		{
			await _disposed.CancelAsync().ConfigureAwait(false);
			_disposed.Dispose();
		}
	}
}
