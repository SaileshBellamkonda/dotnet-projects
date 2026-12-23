// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using System.Diagnostics.CodeAnalysis;
using System.Net;
using System.Runtime.ExceptionServices;
using System.Threading.Channels;

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// The client's side of call home: it takes the connections that servers open, runs the SSH client over them and
/// authenticates to the servers it knows.
/// </summary>
/// <remarks>
/// <para>
/// Only the roles of TCP are turned around. The server still presents its host key, and the client checks it before it
/// offers any credential.
/// </para>
/// <para>
/// Specification: RFC 8071 sections 1.4, 3.1 and 5.
/// </para>
/// </remarks>
[SuppressMessage("Usage", "CA2213:Disposable fields should be disposed", Justification = "A call that is still under way reads its token; it has no timer and no wait handle.")]
public sealed class SshCallHomeListener : IAsyncDisposable
{
	private readonly ISshCarrierClient _client;
	private readonly ISshCallHomeCarrierListener _carriers;
	private readonly SshConnectionIdentity[] _servers;
	private readonly SshCallHomeAdmission _admission;
	private readonly TimeSpan _handshakeTimeout;
	private readonly TimeSpan _authenticationTimeout;
	private readonly int _prefixLength;
	private readonly TimeProvider _time;
	private readonly ILogger? _logger;
	private readonly Channel<Outcome> _outcomes;
	private readonly CancellationTokenSource _stopping = new();
	private readonly Lock _gate = new();
	private readonly HashSet<Task> _calls = [];
	private Task? _accepting;
	private bool _disposed;

	/// <summary>Initializes a new instance of the <see cref="SshCallHomeListener"/> class.</summary>
	/// <param name="options">The servers that may call and the limits, which are read now.</param>
	/// <param name="client">The client that runs each connection.</param>
	/// <param name="carriers">Where connections arrive; the listener takes it over.</param>
	/// <exception cref="ArgumentException">
	/// Thrown when a server entry has no name, no user, a port out of range, no host trust or no credentials.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">Thrown when a limit is not positive.</exception>
	public SshCallHomeListener(SshCallHomeListenerOptions options, ISshCarrierClient client, ISshCallHomeCarrierListener carriers)
	{
		ArgumentNullException.ThrowIfNull(options);
		ArgumentNullException.ThrowIfNull(client);
		ArgumentNullException.ThrowIfNull(carriers);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumPendingCallers);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumPendingCallersPerAddress);
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(options.MaximumCallersPerAddressPerSecond);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.HandshakeTimeout, TimeSpan.Zero);
		ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(options.AuthenticationTimeout, TimeSpan.Zero);
		ArgumentOutOfRangeException.ThrowIfLessThan(options.IPv6SourcePrefixLength, 1);
		ArgumentOutOfRangeException.ThrowIfGreaterThan(options.IPv6SourcePrefixLength, 128);
		_servers = [.. options.Servers];

		// An entry that the client would refuse is refused here, where it is seen, and not at every call.
		if (!_servers.All(Complete))
		{
			throw new ArgumentException("Each server needs a name, a user, a port, a host trust and credentials.", nameof(options));
		}

		_client = client;
		_carriers = carriers;
		_handshakeTimeout = options.HandshakeTimeout;
		_authenticationTimeout = options.AuthenticationTimeout;
		_prefixLength = options.IPv6SourcePrefixLength;
		_time = options.TimeProvider;
		_logger = options.Logger;
		_admission = new SshCallHomeAdmission(
			options.MaximumPendingCallers,
			options.MaximumPendingCallersPerAddress,
			options.MaximumCallersPerAddressPerSecond,
			options.TimeProvider);
		_outcomes = System.Threading.Channels.Channel.CreateBounded<Outcome>(options.MaximumPendingCallers);
	}

	/// <summary>Gets the address that is listened on.</summary>
	/// <value><see langword="null"/> when there is none.</value>
	public EndPoint? LocalEndPoint => _carriers.LocalEndPoint;

	/// <summary>Starts taking connections, so that the limits apply from then on.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	/// <exception cref="ObjectDisposedException">Thrown when the listener is disposed.</exception>
	public ValueTask StartAsync(CancellationToken cancellationToken = default)
	{
		cancellationToken.ThrowIfCancellationRequested();

		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);
			_accepting ??= Task.Run(AcceptCarriersAsync, CancellationToken.None);
		}

		return ValueTask.CompletedTask;
	}

	/// <summary>Waits for the next caller that completed its key exchange.</summary>
	/// <remarks>
	/// A caller that is closed before its key exchange completed, by a limit or by what it sent, is logged and not
	/// reported here. A failure that is reported concerns that caller only, and the call can be made again.
	/// </remarks>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask{TResult}"/> that returns the authenticated connection.</returns>
	/// <exception cref="InvalidOperationException">Thrown when the listener was not started.</exception>
	/// <exception cref="ObjectDisposedException">Thrown when the listener is disposed.</exception>
	/// <exception cref="SshHostKeyException">
	/// Thrown when the key of the caller belongs to no registered server, as an
	/// <see cref="SshHostKeyChangedException"/> when a server's trust says that its key changed.
	/// </exception>
	/// <exception cref="SshException">
	/// Thrown when the caller's key could not be judged because a verifier failed, when the caller refuses the
	/// credentials, its connection is lost or it does not authenticate in time, and when no further caller can be taken.
	/// </exception>
	public async ValueTask<SshCallHomeConnection> AcceptAsync(CancellationToken cancellationToken = default)
	{
		lock (_gate)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			if (_accepting is null)
			{
				throw new InvalidOperationException("The listener is not started.");
			}
		}

		Outcome outcome;

		try
		{
			outcome = await _outcomes.Reader.ReadAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (ChannelClosedException exception)
		{
			ObjectDisposedException.ThrowIf(_disposed, this);

			throw new SshException("No further caller can be taken.", exception.InnerException ?? exception);
		}

		outcome.Failure?.Throw();

		return outcome.Connection!;
	}

	/// <inheritdoc/>
	/// <remarks>Connections that <see cref="AcceptAsync"/> returned stay open; those still waiting are closed.</remarks>
	public async ValueTask DisposeAsync()
	{
		lock (_gate)
		{
			if (_disposed)
			{
				return;
			}

			_disposed = true;
		}

		await _stopping.CancelAsync().ConfigureAwait(false);
		await _carriers.DisposeAsync().ConfigureAwait(false);

		if (_accepting is not null)
		{
			await _accepting.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		}

		Task[] running;

		lock (_gate)
		{
			running = [.. _calls];
		}

		await Task.WhenAll(running).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
		_ = _outcomes.Writer.TryComplete();

		while (_outcomes.Reader.TryRead(out Outcome waiting))
		{
			if (waiting.Connection is { } connection)
			{
				await connection.Connection.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One accept's failure never stops the listener.")]
	private async Task AcceptCarriersAsync()
	{
		CancellationToken stopping = _stopping.Token;
		TimeSpan delay = TimeSpan.Zero;

		while (!stopping.IsCancellationRequested)
		{
			try
			{
				ISshCarrier carrier = await _carriers.AcceptAsync(stopping).ConfigureAwait(false);
				delay = TimeSpan.Zero;
				Admit(carrier);
			}
			catch (OperationCanceledException) when (stopping.IsCancellationRequested)
			{
				return;
			}
			catch (ObjectDisposedException exception)
			{
				if (!stopping.IsCancellationRequested)
				{
					SshCallHomeLog.ListenerLost(_logger, exception.GetType().Name);
					_ = _outcomes.Writer.TryComplete(exception);
				}

				return;
			}
			catch (Exception exception)
			{
				SshCallHomeLog.AcceptFailed(_logger, exception.GetType().Name);
				delay = delay == TimeSpan.Zero
					? TimeSpan.FromMilliseconds(5)
					: TimeSpan.FromTicks(Math.Min(delay.Ticks * 2, TimeSpan.TicksPerSecond));
				await Task.Delay(delay, _time, stopping).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
			}
		}
	}

	// Nothing here waits for the caller.
	private void Admit(ISshCarrier carrier)
	{
		EndPoint? remoteEndPoint = carrier.RemoteEndPoint;
		IPAddress? source = SshCallHomeAdmission.SourceOf(remoteEndPoint, _prefixLength);

		if (!_admission.TryTake(source))
		{
			SshCallHomeLog.Refused(_logger, remoteEndPoint?.ToString());
			Track(DropAsync(carrier));

			return;
		}

		Track(Task.Run(() => ServeAsync(carrier, remoteEndPoint, source), CancellationToken.None));
	}

	private void Track(Task call)
	{
		lock (_gate)
		{
			_ = _calls.Add(call);
		}

		_ = call.ContinueWith(
			done =>
			{
				lock (_gate)
				{
					_ = _calls.Remove(done);
				}
			},
			CancellationToken.None,
			TaskContinuationOptions.ExecuteSynchronously,
			TaskScheduler.Default);
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "One caller's failure never reaches another or the listener.")]
	private async Task ServeAsync(ISshCarrier carrier, EndPoint? remoteEndPoint, IPAddress? source)
	{
		CancellationToken stopping = _stopping.Token;

		try
		{
			ISshServerHandshake handshake;

			try
			{
				using CancellationTokenSource limit = new(_handshakeTimeout, _time);
				using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, stopping);
				handshake = await _client.HandshakeAsync(carrier, _servers, either.Token).ConfigureAwait(false);
			}
			catch (SshException exception) when (IsAboutTheKey(exception))
			{
				// The caller proved a key, so this is about a server and not about noise on the port.
				SshCallHomeLog.Failed(_logger, remoteEndPoint?.ToString(), exception.GetType().Name);
				await ReportAsync(new Outcome(null, ExceptionDispatchInfo.Capture(exception))).ConfigureAwait(false);

				return;
			}
			catch (Exception exception)
			{
				SshCallHomeLog.Dropped(_logger, remoteEndPoint?.ToString(), exception.GetType().Name);
				await carrier.DisposeAsync().ConfigureAwait(false);

				return;
			}

			await using (handshake.ConfigureAwait(false))
			{
				ISshConnection connection;

				try
				{
					connection = await AuthenticateAsync(handshake, stopping).ConfigureAwait(false);
				}
				catch (Exception exception) when (!stopping.IsCancellationRequested)
				{
					SshCallHomeLog.Failed(_logger, remoteEndPoint?.ToString(), exception.GetType().Name);
					await ReportAsync(new Outcome(null, ExceptionDispatchInfo.Capture(exception))).ConfigureAwait(false);

					return;
				}

				SshCallHomeConnection accepted = new()
				{
					Server = handshake.Server,
					Connection = connection,
					RemoteEndPoint = remoteEndPoint,
				};
				await ReportAsync(new Outcome(accepted, null)).ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (stopping.IsCancellationRequested)
		{
			SshCallHomeLog.Dropped(_logger, remoteEndPoint?.ToString(), exception.GetType().Name);
		}
		finally
		{
			_admission.Release(source);
		}
	}

	// A method that waits for something, also one that does not watch its token, does not keep the place.
	[SuppressMessage("Reliability", "CA2025:Ensure tasks using 'IDisposable' instances complete before the instances are disposed", Justification = "The task holds the connection it disposes and no other disposable.")]
	private async Task<ISshConnection> AuthenticateAsync(ISshServerHandshake handshake, CancellationToken stopping)
	{
		using CancellationTokenSource limit = new(_authenticationTimeout, _time);
		using CancellationTokenSource either = CancellationTokenSource.CreateLinkedTokenSource(limit.Token, stopping);
		Task<ISshConnection> authenticating = handshake.AuthenticateAsync(either.Token).AsTask();

		try
		{
			return await authenticating.WaitAsync(either.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException exception)
		{
			_ = SshCallHomeLate.CloseAsync(authenticating);
			stopping.ThrowIfCancellationRequested();

			throw new SshDisconnectedException("The caller's authentication did not finish in time.", exception)
			{
				DisconnectReason = SshDisconnectReason.ByApplication,
			};
		}
	}

	private static bool Complete(SshConnectionIdentity? server) =>
		server is { HostTrust: not null, Credentials: not null, Port: > 0 and <= ushort.MaxValue }
		&& !string.IsNullOrWhiteSpace(server.HostName)
		&& !string.IsNullOrEmpty(server.UserName);

	// The key was refused, or judging it failed. What a caller says about its own disconnect does not count.
	private static bool IsAboutTheKey(SshException exception) =>
		exception.DisconnectReason == SshDisconnectReason.HostKeyNotVerifiable
		&& exception is not SshDisconnectedException { Disconnect.SentByPeer: true };

	// Waits for room, so that the caller stays counted as pending while nobody takes the results.
	private async ValueTask ReportAsync(Outcome outcome)
	{
		try
		{
			await _outcomes.Writer.WriteAsync(outcome, _stopping.Token).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is OperationCanceledException or ChannelClosedException)
		{
			if (outcome.Connection is { } accepted)
			{
				await accepted.Connection.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Nothing observes this task.")]
	private async Task DropAsync(ISshCarrier carrier)
	{
		try
		{
			await carrier.DisposeAsync().ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			SshCallHomeLog.AcceptFailed(_logger, exception.GetType().Name);
		}
	}

	// What AcceptAsync gives next: a connection, or why a caller got none.
	private readonly record struct Outcome(SshCallHomeConnection? Connection, ExceptionDispatchInfo? Failure);
}
