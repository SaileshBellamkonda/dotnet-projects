// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Runtime.Versioning;

using GoldBull.Ssh.Client.Connections;

namespace GoldBull.Ssh.Broker;

/// <summary>
/// Shares authenticated connections between the processes of one user, through a local endpoint.
/// </summary>
/// <remarks>
/// <para>
/// A client reaches only the channels it opened, and no message carries a credential, a key or a session identifier.
/// Disposing the broker ends its endpoint and its connections.
/// </para>
/// <para>
/// Only processes of the broker's user can use it, on Linux through a Unix domain socket and on Windows through a named
/// pipe. Any of them can do on the server what the account can, so sharing is off until
/// <see cref="SshBrokerOptions.Enabled"/> is set. The broker writes no credential and no state to disk.
/// </para>
/// <para>
/// Specification: RFC 4254 section 5, RFC 4251 section 5 and RFC 9987 section 10.
/// </para>
/// </remarks>
public sealed class SshBroker : IAsyncDisposable
{
	private readonly SshBrokerOptions _options;
	private readonly ISshClient _client;
	private readonly ISshBrokerTargetResolver _targets;
	private readonly ISshBrokerIdentityCheck _check;
	private readonly ISshAuditSink? _audit;
	private readonly ISshCommandRedactor? _redactor;
	private readonly TimeProvider _clock;
	private readonly CancellationTokenSource _stopping = new();

	[SuppressMessage("Reliability", "CA2213:Disposable fields should be disposed", Justification = "A later call still waits on it; it has no wait handle to release.")]
	private readonly SemaphoreSlim _gate = new(1);
	private readonly Lock _sessionsGate = new();
	private readonly HashSet<Task> _sessions = [];
	private ISshBrokerListener? _listener;
	private SshBrokerSharedConnections? _connections;
	private Task _accepting = Task.CompletedTask;
	private bool _disposed;

	/// <summary>Creates a broker.</summary>
	/// <param name="options">Its settings, read when it starts.</param>
	/// <param name="client">
	/// What makes the connections. It must have no channel handler and no forwarding, since the broker cannot see what is
	/// registered with it, and a server could otherwise open a channel on a shared connection.
	/// <see cref="SshBrokerServiceCollectionExtensions.AddSshBroker"/> makes and checks such a client.
	/// </param>
	/// <param name="targets">What gives the credentials of a target.</param>
	/// <param name="identityCheck">What checks peers and endpoints, or <see langword="null"/> for the built-in check.</param>
	/// <param name="audit">
	/// Where refusals and requests are recorded, or <see langword="null"/> for nowhere. A request whose event the sink
	/// does not take is refused.
	/// </param>
	/// <param name="timeProvider">The clock of the idle time and the other limits, or <see langword="null"/> for the system's.</param>
	/// <param name="commandRedactor">
	/// What masks the secrets of a command line before <paramref name="audit"/> gets it, or <see langword="null"/> to
	/// record the whole line. The client the broker connects with records with a redactor of its own.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// Thrown when <paramref name="options"/>, <paramref name="client"/> or <paramref name="targets"/> is
	/// <see langword="null"/>.
	/// </exception>
	public SshBroker(
		SshBrokerOptions options,
		ISshClient client,
		ISshBrokerTargetResolver targets,
		ISshBrokerIdentityCheck? identityCheck = null,
		ISshAuditSink? audit = null,
		TimeProvider? timeProvider = null,
		ISshCommandRedactor? commandRedactor = null)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(targets);

		_options = options;
		_client = client;
		_targets = targets;
		_check = identityCheck ?? new SshBrokerSystemIdentityCheck();
		_audit = audit;
		_clock = timeProvider ?? TimeProvider.System;
		_redactor = commandRedactor;
	}

	// What says whether this process is elevated. A test replaces it, as it cannot become elevated.
	internal Func<bool> IsElevated { get; set; } = static () => Environment.IsPrivilegedProcess;

	/// <summary>Makes the endpoint and serves clients, unless sharing is off.</summary>
	/// <param name="cancellationToken">
	/// A <see cref="CancellationToken"/> to observe while waiting for the task to complete.
	/// </param>
	/// <returns>A <see cref="ValueTask"/> that completes when the endpoint takes clients.</returns>
	/// <exception cref="SshBrokerException">
	/// Thrown when another broker answers at the endpoint or holds its lock, the name is taken by something that is not a
	/// stale endpoint of the current user, the endpoint breaks a rule of its files, the process is elevated and
	/// <see cref="SshBrokerOptions.AllowElevated"/> is not set, a setting is out of range, or the system is neither Linux
	/// on x64 or Arm64 nor Windows.
	/// </exception>
	/// <exception cref="InvalidOperationException">Thrown when the broker was started before.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the broker was disposed.</exception>
	public async ValueTask StartAsync(CancellationToken cancellationToken = default)
	{
		await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			if (!_options.Enabled)
			{
				return;
			}

			if (_listener is not null)
			{
				throw new InvalidOperationException("The broker was started before.");
			}

			TimeSpan idle = _options.IdleTimeout;
			int buffered = _options.MaximumBufferedBytes;

			if (buffered < SshBrokerProtocol.MINIMUM_BUFFERED || idle <= TimeSpan.Zero || idle > TimeSpan.FromDays(49))
			{
				throw new SshBrokerException("A setting of the broker is out of range.");
			}

			if (!_options.AllowElevated && IsElevated())
			{
				throw new SshBrokerException("The broker does not start in an elevated process unless that is set.");
			}

			_listener = await ListenAsync(_options.Endpoint, cancellationToken).ConfigureAwait(false);
			_connections = new SshBrokerSharedConnections(_client, idle, _clock);

			// Half of a channel's share of the buffers is its window toward the server, the other half what is held here.
			SshBrokerServices services = new()
			{
				Targets = _targets,
				Check = _check,
				Connections = _connections,
				Audit = new SshBrokerAudit(_audit, _clock, _redactor),
				Clock = _clock,
				ChannelShare = buffered / SshBrokerProtocol.MAXIMUM_CONNECTION_CHANNELS / 2,
				Stopping = _stopping.Token,
			};
			ISshBrokerListener listener = _listener;
			_accepting = Task.Run(() => AcceptAsync(listener, services), CancellationToken.None);
		}
		finally
		{
			_gate.Release();
		}
	}

	/// <inheritdoc/>
	public async ValueTask DisposeAsync()
	{
		await _gate.WaitAsync().ConfigureAwait(false);

		try
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
			await _stopping.CancelAsync().ConfigureAwait(false);

			if (_listener is not null)
			{
				await _listener.DisposeAsync().ConfigureAwait(false);
			}

			await _accepting.ConfigureAwait(false);
			Task[] sessions;

			lock (_sessionsGate)
			{
				sessions = [.. _sessions];
			}

			// The clients are closed first, so that they see a broker that is gone and not one that ends connections.
			await Task.WhenAll(sessions).ConfigureAwait(false);

			if (_connections is not null)
			{
				await _connections.DisposeAsync().ConfigureAwait(false);
			}

			_stopping.Dispose();
		}
		finally
		{
			_gate.Release();
		}
	}

	private async ValueTask<ISshBrokerListener> ListenAsync(string? endpoint, CancellationToken cancellationToken)
	{
		if (OperatingSystem.IsLinux())
		{
			return await SshBrokerUnixEndpoint.ListenAsync(endpoint ?? SshBrokerUnixEndpoint.DefaultPath(), _check, cancellationToken)
				.ConfigureAwait(false);
		}

		return OperatingSystem.IsWindows()
			? ListenPipe(endpoint)
			: throw new SshBrokerException("The broker runs on Linux and Windows only.");
	}

	[SupportedOSPlatform("windows")]
	private static SshBrokerPipeListener ListenPipe(string? endpoint) =>
		SshBrokerPipeEndpoint.Listen(endpoint is null ? SshBrokerPipeEndpoint.DefaultName() : SshBrokerPipeEndpoint.Name(endpoint));

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One failed accept does not end the broker.")]
	[SuppressMessage("Reliability", "CA2000:Dispose objects before losing scope", Justification = "The session disposes the stream it is given.")]
	private async Task AcceptAsync(ISshBrokerListener listener, SshBrokerServices services)
	{
		CancellationToken stopping = services.Stopping;

		while (!stopping.IsCancellationRequested)
		{
			Stream stream;

			try
			{
				stream = await listener.AcceptAsync(stopping).ConfigureAwait(false);
			}
			catch (Exception) when (!stopping.IsCancellationRequested)
			{
				// A failure that stays, such as no file handle left, is not retried in a tight loop.
				await Task.Delay(TimeSpan.FromMilliseconds(100), stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);

				continue;
			}
			catch (Exception)
			{
				return;
			}

			bool full;

			lock (_sessionsGate)
			{
				_sessions.RemoveWhere(static task => task.IsCompleted);
				full = _sessions.Count >= SshBrokerProtocol.MAXIMUM_CLIENTS;

				if (!full)
				{
					_sessions.Add(Task.Run(() => ServeAsync(services, stream), CancellationToken.None));
				}
			}

			if (full)
			{
				await stream.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	private static async Task ServeAsync(SshBrokerServices services, Stream stream)
	{
		SshBrokerSession session = new(services, stream);

		await using (session.ConfigureAwait(false))
		{
			await session.RunAsync().ConfigureAwait(false);
		}
	}
}
