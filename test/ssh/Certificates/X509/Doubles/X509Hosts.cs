// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using System.Threading.Channels;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Certificates.X509.Doubles;

/// <summary>How a client's look at a server host key ended.</summary>
/// <param name="ClientFailure">What the connect threw, or <see langword="null"/> when the key was accepted.</param>
/// <param name="Reason">The disconnect reason the server received, or <see langword="null"/> when the key was accepted.</param>
/// <param name="Algorithm">The negotiated host key algorithm of an accepted key.</param>
internal sealed record HostKeyOutcome(Exception? ClientFailure, SshDisconnectReason? Reason, string? Algorithm);

/// <summary>
/// The client library against a server on the protocol level: it accepts the key when it asks for a service.
/// </summary>
internal static class HostKeyCheck
{
	public const string OWNER = "test";

	public static async Task<HostKeyOutcome> RunAsync(
		ISshSigner hostKey,
		ISshHostKeyVerifier verifier,
		CancellationToken cancellationToken,
		string hostName = "server.example.test",
		Action<ISshAlgorithmsBuilder>? algorithms = null)
	{
		InMemoryCarrierConnector connector = new();
		Action<ISshAlgorithmsBuilder> added = algorithms ?? (scope => scope.AddX509Algorithms(OWNER));
		ServiceCollection serverServices = new();
		serverServices.AddSsh().ConfigureAlgorithms(added);
		ServiceCollection clientServices = new();
		ISshClientBuilder builder = clientServices.AddSshClient();
		builder.ConfigureAlgorithms(added);
		builder.ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, connector));
		await using ServiceProvider server = serverServices.BuildServiceProvider();
		await using ServiceProvider client = clientServices.BuildServiceProvider();

		Task<ISshConnection> connecting = client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = hostName,
				UserName = "alice",
				HostTrust = new SshHostTrust { Verifier = verifier },
				Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(hostKey)] },
			},
			cancellationToken).AsTask();

		SshServerTransportOptions options = new() { Registry = server.GetRequiredService<ISshRegistry>(), HostKeys = [hostKey] };
		SshDisconnectReason? reason = null;
		string? negotiated = null;

		try
		{
			await using SshTransport transport = await SshTransport.AcceptAsync(await connector.AcceptAsync(cancellationToken), options, cancellationToken);
			await transport.AcceptServiceAsync(cancellationToken);
			negotiated = transport.Algorithms?.HostKey;
		}
		catch (SshDisconnectedException end)
		{
			reason = end.Disconnect?.Reason;
		}

		// An accepted client is left waiting for authentication; closing the transport above ends it.
		await ((Task)connecting).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		Exception? failure = negotiated is null ? connecting.Exception?.InnerException : null;

		return new HostKeyOutcome(failure, reason, negotiated);
	}
}

/// <summary>A server and a client of the libraries with the X.509 algorithms, on in-memory carriers.</summary>
internal sealed class UserKeyHost : IAsyncDisposable
{
	public const string PASSWORD = "correct horse";

	/// <summary>Where the server sees every client come from.</summary>
	public static readonly IPEndPoint CLIENT_ADDRESS = new(IPAddress.Parse("192.0.2.10"), 50000);

	private readonly ServiceProvider _server;
	private readonly ServiceProvider _client;
	private readonly SshEcdsaPrivateKey _hostKey;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private UserKeyHost(SshX509UserKeyOptions users, Action<ISshServerBuilder>? configure)
	{
		AddressedConnector connector = new(CLIENT_ADDRESS);
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));

		ServiceCollection serverServices = new();
		ISshServerBuilder server = serverServices.AddSshServer();
		server.ConfigureAlgorithms(scope => scope.AddX509Algorithms(HostKeyCheck.OWNER));
		server.AddHostKey(HostKeyCheck.OWNER, "test", _hostKey);
		server.UsePublicKeyVerifier(HostKeyCheck.OWNER, new SshX509PublicKeyVerifier(users, new TypedLogger<SshX509PublicKeyVerifier>(Log)));
		server.UsePasswordVerifier(HostKeyCheck.OWNER, new OnePassword());
		server.UseListener(HostKeyCheck.OWNER, new CarrierListenerFactory(connector));
		server.AddAuthorizationPolicy(HostKeyCheck.OWNER, "test", new LoginOnly());
		configure?.Invoke(server);

		ServiceCollection clientServices = new();
		ISshClientBuilder client = clientServices.AddSshClient();
		client.ConfigureAlgorithms(scope => scope.AddX509Algorithms(HostKeyCheck.OWNER));
		client.ConfigureTransport(transport => transport.UseCarrierConnector(HostKeyCheck.OWNER, connector));

		_server = serverServices.BuildServiceProvider();
		_client = clientServices.BuildServiceProvider();
	}

	public RecordingLogger Log { get; } = new();

	public static async Task<UserKeyHost> StartAsync(SshX509UserKeyOptions users, CancellationToken cancellationToken, Action<ISshServerBuilder>? configure = null)
	{
		UserKeyHost host = new(users, configure);
		host._server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in host._server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return host;
	}

	/// <summary>Connects with the methods in order and returns whether a user was let in.</summary>
	public async Task<bool> ConnectAsync(string userName, CancellationToken cancellationToken, params ISshClientAuthenticationMethod[] methods)
	{
		Task<ISshConnection> connecting = _client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.test",
				UserName = userName,
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = methods },
			},
			cancellationToken).AsTask();
		await ((Task)connecting).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

		if (connecting.IsCompletedSuccessfully)
		{
			await using ISshConnection connection = await connecting.ConfigureAwait(false);

			return true;
		}

		// A refusal of every method is the only failure a test expects here.
		await Assert.ThrowsAsync<SshAuthenticationException>(() => connecting).ConfigureAwait(false);

		return false;
	}

	public async ValueTask DisposeAsync()
	{
		foreach (IHostedService service in _server.GetServices<IHostedService>())
		{
			await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
		}

		await _client.DisposeAsync().ConfigureAwait(false);
		await _server.DisposeAsync().ConfigureAwait(false);
		_hostKey.Dispose();
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
	}

	private sealed class OnePassword : ISshPasswordVerifier
	{
		public ValueTask<SshPasswordVerification> VerifyAsync(SshPasswordAttempt attempt, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification
			{
				Status = attempt.Password.Span.SequenceEqual(PASSWORD) ? SshPasswordStatus.Accepted : SshPasswordStatus.Rejected,
			});

		public ValueTask<SshPasswordVerification> ChangeAsync(SshPasswordAttempt attempt, ReadOnlyMemory<char> newPassword, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshPasswordVerification { Status = SshPasswordStatus.Rejected });
	}

	private sealed class CarrierListenerFactory(AddressedConnector connector) : ISshServerListenerFactory
	{
		[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The caller owns the listener.")]
		public ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default) =>
			ValueTask.FromResult<ISshServerListener>(new CarrierListener(connector));
	}

	private sealed class CarrierListener(AddressedConnector connector) : ISshServerListener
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

/// <summary>Carriers in memory whose server end knows where the client is.</summary>
internal sealed class AddressedConnector(IPEndPoint address) : ISshCarrierConnector
{
	private readonly Channel<InMemoryCarrier> _accepted = Channel.CreateUnbounded<InMemoryCarrier>();

	public ValueTask<ISshCarrier> ConnectAsync(EndPoint target, CancellationToken cancellationToken = default)
	{
		(InMemoryCarrier client, InMemoryCarrier server) = InMemoryCarrier.CreatePair(clientEndPoint: address, serverEndPoint: target);
		Assert.True(_accepted.Writer.TryWrite(server));

		return ValueTask.FromResult<ISshCarrier>(client);
	}

	public ValueTask<InMemoryCarrier> AcceptAsync(CancellationToken cancellationToken) => _accepted.Reader.ReadAsync(cancellationToken);
}

/// <summary>Keeps what the server writes to its audit trail.</summary>
internal sealed class RecordingAuditSink : ISshAuditSink
{
	public ConcurrentQueue<SshAuditEvent> Events { get; } = new();

	public ValueTask WriteAsync(SshAuditEvent auditEvent, SshAuditChainLink? chain = null, CancellationToken cancellationToken = default)
	{
		Events.Enqueue(auditEvent);

		return ValueTask.CompletedTask;
	}
}

/// <summary>Lets every user in and grants nothing else: these tests are about who the certificate says the user is.</summary>
internal sealed class LoginOnly : ISshAuthorizationPolicy
{
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(request.Kind == SshAuthorizationKind.Login ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
}
