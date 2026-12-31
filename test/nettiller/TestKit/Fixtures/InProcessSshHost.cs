// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Security.Cryptography;

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace GoldBull.NetTiller.TestKit.Fixtures;

/// <summary>
/// GoldBull.Ssh.Server, listening on one loopback port, without a generic host: what the in-process servers of the tests are built on. It counts the connections, says when each one ends and keeps what the server logs as an error.
/// </summary>
/// <remarks>
/// The defences that a server has against strangers (the attempt guard, the limits on new and unauthenticated connections) are set out of the way: the tests of one process log in wrongly on purpose and connect side by side from the same address.
/// </remarks>
internal sealed class InProcessSshHost : IAsyncDisposable
{
	private const string OWNER = "NetTiller.TestKit";

	private const int UNLIMITED = 1_000_000;

	private static readonly TimeSpan _stopTimeout = TimeSpan.FromSeconds(5);

	[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "StopAsync disposes it, within its time limit.")]
	private readonly ServiceProvider _provider;

	private readonly SshEcdsaPrivateKey _hostKey;

	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The logger factory holds nothing to dispose.")]
	private InProcessSshHost(int port, SshEcdsaPrivateKey hostKey, Action<ISshServerBuilder> configure, Func<EndPoint?, Action> accepted, Action<string> error)
	{
		_hostKey = hostKey;
		ServiceCollection services = new();
		_ = services.AddSingleton<ILoggerFactory>(new ErrorLog(error));
		_ = services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
		ISshServerBuilder builder = services.AddSshServer();
		_ = services.Configure<SshServerOptions>(static options => options.AllowAdministratorLogin = true);
		_ = services.Configure<SshServerDefenceOptions>(static options =>
		{
			options.MaximumNewConnectionsPerSecond = UNLIMITED;
			options.MaximumNewConnectionsPerSecondPerSource = UNLIMITED;
			options.MaximumUnauthenticatedConnections = UNLIMITED;
			options.MaximumUnauthenticatedPerSource = UNLIMITED;
			options.LockoutFailures = UNLIMITED;
			options.AccountFailureThreshold = UNLIMITED;
		});
		_ = builder.AddHostKey(OWNER, "host", hostKey);
		SshServerListenOptions listen = new() { Port = port };
		listen.Addresses.Add(IPAddress.Loopback.ToString());
		_ = builder.UseListener(OWNER, new CountingListenerFactory(new SshTcpServerListenerFactory(listen), accepted, bound => Port = bound));
		configure(builder);
		_provider = services.BuildServiceProvider();
	}

	/// <summary>Builds a server and starts listening.</summary>
	/// <param name="port">The port on the loopback address, or 0 for a free one (see <see cref="Port"/>).</param>
	/// <param name="hostKey">The host key, which the host owns from here on.</param>
	/// <param name="configure">Adds the verifiers, policies and handlers of the server.</param>
	/// <param name="accepted">Is told of each connection the server accepts, with the address of the client; returns what is run when the connection has ended.</param>
	/// <param name="error">Receives what the server logs as an error.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the listening host.</returns>
	/// <exception cref="ArgumentOutOfRangeException">The port is out of range.</exception>
	/// <exception cref="System.Net.Sockets.SocketException">The port cannot be bound.</exception>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "Ownership passes to the caller; a failed start disposes what was built.")]
	internal static async Task<InProcessSshHost> StartAsync(int port, SshEcdsaPrivateKey hostKey, Action<ISshServerBuilder> configure, Func<EndPoint?, Action> accepted, Action<string> error, CancellationToken cancellationToken = default)
	{
		InProcessSshHost host = new(port, hostKey, configure, accepted, error);
		bool started = false;
		try
		{
			foreach (IHostedService service in host._provider.GetServices<IHostedService>())
			{
				await service.StartAsync(cancellationToken).ConfigureAwait(false);
			}

			started = true;
			return host;
		}
		finally
		{
			if (!started)
			{
				await host._provider.DisposeAsync().ConfigureAwait(false);
				hostKey.Dispose();
			}
		}
	}

	/// <summary>Gets the port the server listens on.</summary>
	/// <value>The bound port.</value>
	internal int Port { get; private set; }

	/// <summary>Gets the identification string of the server, which its transport assembly versions.</summary>
	/// <value>The string without the line end.</value>
	internal static string Identification { get; } = string.Create(CultureInfo.InvariantCulture, $"SSH-2.0-GoldBull_{typeof(SshTransport).Assembly.GetName().Version!.ToString(2)}");

	/// <summary>Gets the connections that are open now, those still logging in included.</summary>
	/// <value>The view of the running server.</value>
	internal ISshServerConnections Connections => _provider.GetRequiredService<ISshServerConnections>();

	/// <summary>Makes a host key on the curve nistp256, which every client of the tests knows.</summary>
	/// <param name="parameters">The key to use again, or <see langword="null"/> for a fresh one.</param>
	/// <returns>The key.</returns>
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The private key owns the ECDsa key it is given and disposes it.")]
	internal static SshEcdsaPrivateKey CreateHostKey(ECParameters? parameters = null) =>
		new(parameters is { } existing ? ECDsa.Create(existing) : ECDsa.Create(ECCurve.NamedCurves.nistP256));

	/// <summary>Gets the fingerprint of a host key in the form a pin uses: unpadded base64 of the SHA-256 of the public key blob, without a prefix.</summary>
	/// <param name="hostKey">The key.</param>
	/// <returns>The fingerprint.</returns>
	internal static string Fingerprint(SshEcdsaPrivateKey hostKey) => Convert.ToBase64String(SHA256.HashData(hostKey.PublicKey.Blob.Span)).TrimEnd('=');

	/// <summary>Stops the server and ends its connections, waiting for it a bounded time.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns <see langword="true"/> when the server stopped and its listener is closed.</returns>
	internal async Task<bool> StopAsync(CancellationToken cancellationToken = default)
	{
		Task stop = Task.Run(async () =>
		{
			foreach (IHostedService service in _provider.GetServices<IHostedService>())
			{
				// A canceled token: the connections are ended at once.
				await service.StopAsync(new CancellationToken(canceled: true)).ConfigureAwait(false);
			}

			await _provider.DisposeAsync().ConfigureAwait(false);
			_hostKey.Dispose();
		}, CancellationToken.None);

		try
		{
			await stop.WaitAsync(_stopTimeout, cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (TimeoutException)
		{
			return false;
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync() => _ = await StopAsync(CancellationToken.None).ConfigureAwait(false);

	private sealed class CountingListenerFactory(ISshServerListenerFactory inner, Func<EndPoint?, Action> accepted, Action<int> listening) : ISshServerListenerFactory
	{
		public async ValueTask<ISshServerListener> ListenAsync(CancellationToken cancellationToken = default)
		{
			ISshServerListener listener = await inner.ListenAsync(cancellationToken).ConfigureAwait(false);
			if (listener.LocalEndPoint is IPEndPoint bound)
			{
				listening(bound.Port);
			}

			return new CountingListener(listener, accepted);
		}
	}

	private sealed class CountingListener(ISshServerListener inner, Func<EndPoint?, Action> accepted) : ISshServerListener
	{
		public EndPoint? LocalEndPoint => inner.LocalEndPoint;

		public async ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default)
		{
			ISshCarrier carrier = await inner.AcceptAsync(cancellationToken).ConfigureAwait(false);
			return new CountedCarrier(carrier, accepted(carrier.RemoteEndPoint));
		}

		public ValueTask DisposeAsync() => inner.DisposeAsync();
	}

	// The server disposes the carrier of a connection when the connection has ended, however it ended.
	private sealed class CountedCarrier(ISshCarrier inner, Action ended) : ISshCarrier
	{
		private Action? _ended = ended;

		public Stream Stream => inner.Stream;

		public EndPoint? RemoteEndPoint => inner.RemoteEndPoint;

		public EndPoint? LocalEndPoint => inner.LocalEndPoint;

		public ValueTask CompleteWritesAsync(CancellationToken cancellationToken = default) => inner.CompleteWritesAsync(cancellationToken);

		public async ValueTask DisposeAsync()
		{
			try
			{
				await inner.DisposeAsync().ConfigureAwait(false);
			}
			finally
			{
				Interlocked.Exchange(ref _ended, null)?.Invoke();
			}
		}
	}

	private sealed class ErrorLog(Action<string> error) : ILoggerFactory, ILogger
	{
		public void AddProvider(ILoggerProvider provider)
		{
		}

		public ILogger CreateLogger(string categoryName) => this;

		public IDisposable? BeginScope<TState>(TState state)
			where TState : notnull => null;

		public bool IsEnabled(LogLevel logLevel) => logLevel is LogLevel.Error or LogLevel.Critical;

		public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
		{
			if (IsEnabled(logLevel))
			{
				error("SSH server: " + formatter(state, exception));
			}
		}

		public void Dispose()
		{
		}
	}
}
