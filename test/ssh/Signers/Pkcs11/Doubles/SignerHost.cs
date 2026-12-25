// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GoldBull.Ssh.Signers.Pkcs11.Doubles;

/// <summary>A server that trusts the keys it is told to, and a client of the libraries, on in-memory carriers.</summary>
internal sealed class SignerHost : IAsyncDisposable
{
	private const string OWNER = "test";

	private readonly ServiceProvider _server;
	private readonly ServiceProvider _client;
	private readonly SshEcdsaPrivateKey _hostKey;
	private readonly TrustedKeys _trusted;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The host key owns the key it is given.")]
	private SignerHost(IReadOnlyList<SshPublicKey> trusted, string? banner)
	{
		_trusted = new TrustedKeys(trusted);
		_hostKey = new SshEcdsaPrivateKey(ECDsa.Create(ECCurve.NamedCurves.nistP256));
		InMemoryCarrierConnector connector = new();

		ServiceCollection serverServices = new();
		ISshServerBuilder server = serverServices.AddSshServer();
		server.AddHostKey(OWNER, "test", _hostKey);
		server.UsePublicKeyVerifier(OWNER, _trusted);
		server.UseListener(OWNER, new CarrierListenerFactory(connector));
		server.AddAuthorizationPolicy(OWNER, "login", new LoginOnly());
		server.UpdateServerOptions(OWNER, options => options.Banner = banner);
		serverServices.AddSingleton<ILoggerFactory>(Log);

		ServiceCollection clientServices = new();
		clientServices.AddSshClient().ConfigureTransport(transport => transport.UseCarrierConnector(OWNER, connector));
		clientServices.AddSingleton<ILoggerFactory>(Log);

		_server = serverServices.BuildServiceProvider();
		_client = clientServices.BuildServiceProvider();
	}

	/// <summary>What both ends log, at every level.</summary>
	public RecordingLogs Log { get; } = new();

	/// <summary>Every key the server was asked about, queries included.</summary>
	public ConcurrentQueue<SshPublicKeyAttempt> Attempts => _trusted.Attempts;

	public static Task<SignerHost> StartAsync(CancellationToken cancellationToken, params IReadOnlyList<SshPublicKey> trusted) =>
		StartAsync(banner: null, trusted, cancellationToken);

	public static async Task<SignerHost> StartAsync(string? banner, IReadOnlyList<SshPublicKey> trusted, CancellationToken cancellationToken)
	{
		SignerHost host = new(trusted, banner);
		host._server.GetService<IStartupValidator>()?.Validate();

		foreach (IHostedService service in host._server.GetServices<IHostedService>())
		{
			await service.StartAsync(cancellationToken).ConfigureAwait(false);
		}

		return host;
	}

	public Task<ISshConnection> ConnectAsync(ISshSigner signer, CancellationToken cancellationToken) =>
		_client.GetRequiredService<ISshClient>().ConnectAsync(
			new SshConnectionIdentity
			{
				HostName = "server.example.test",
				UserName = "alice",
				HostTrust = new SshHostTrust { Verifier = new TrustingVerifier() },
				Credentials = new SshCredentialSet { Methods = [new SshPublicKeyAuthenticationMethod(signer)] },
			},
			cancellationToken).AsTask();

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

	private sealed class TrustedKeys(IReadOnlyList<SshPublicKey> trusted) : ISshPublicKeyVerifier
	{
		public ConcurrentQueue<SshPublicKeyAttempt> Attempts { get; } = new();

		public ValueTask<SshPublicKeyVerification> VerifyAsync(SshPublicKeyAttempt attempt, CancellationToken cancellationToken = default)
		{
			Attempts.Enqueue(attempt);

			return ValueTask.FromResult(new SshPublicKeyVerification
			{
				Accepted = trusted.Any(key => key.Blob.Span.SequenceEqual(attempt.PublicKey.Blob.Span)),
			});
		}
	}

	private sealed class TrustingVerifier : ISshHostKeyVerifier
	{
		public ValueTask<SshHostKeyVerification> VerifyAsync(SshHostKeyContext context, CancellationToken cancellationToken = default) =>
			ValueTask.FromResult(new SshHostKeyVerification { Decision = SshHostKeyDecision.Trusted });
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

/// <summary>Keeps every log entry, whatever its category.</summary>
internal sealed class RecordingLogs : ILoggerFactory, ILogger
{
	public ConcurrentQueue<string> Entries { get; } = new();

	public ILogger CreateLogger(string categoryName) => this;

	public void AddProvider(ILoggerProvider provider)
	{
	}

	public IDisposable? BeginScope<TState>(TState state)
		where TState : notnull => null;

	public bool IsEnabled(LogLevel logLevel) => true;

	public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
		Entries.Enqueue($"{formatter(state, exception)} {exception}");

	public void Dispose()
	{
	}
}

/// <summary>Lets every user log in and grants nothing else.</summary>
internal sealed class LoginOnly : ISshAuthorizationPolicy
{
	public ValueTask<SshAuthorizationDecision> AuthorizeAsync(SshAuthorizationRequest request, CancellationToken cancellationToken = default) =>
		ValueTask.FromResult(request.Kind == SshAuthorizationKind.Login ? SshAuthorizationDecision.Allow : SshAuthorizationDecision.Abstain);
}
