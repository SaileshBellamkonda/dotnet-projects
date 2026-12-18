// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

using GoldBull.NetTiller.Core.Capabilities;
using GoldBull.NetTiller.Core.Sessions;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// A lease of a device for a protocol other than the command line: the connection of the package of the protocol, and the slot it counts in. Disposing it closes the facilities and the connection and gives the slot back.
/// </summary>
/// <remarks>
/// Governance differs from <see cref="DeviceSessionLease"/>. What a caller does with the session of a command-line lease is not filtered again after the lease was opened, while an operation that runs on an endpoint lease
/// passes the whole pipeline.
/// </remarks>
[Experimental("GBNP0003", Message = "The endpoint model is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class DeviceEndpointLease : IDeviceLeaseHandle
{
	internal const string WRONG_CONNECTION_MESSAGE = "The connection of this endpoint lease is not of the requested type.";

	private readonly IAsyncDisposable _connection;

	private readonly LeaseCapabilities _capabilities;

	private readonly Func<ValueTask> _releaseSlot;

	private readonly Action? _onLost;

	private readonly Lazy<Task> _close;

	private CancellationTokenRegistration _lostRegistration;

	private int _lost;

	private int _disposed;

	internal DeviceEndpointLease(
		ResolvedEndpoint endpoint,
		DeviceEndpointInfo info,
		IAsyncDisposable connection,
		long fenceToken,
		LeaseCapabilities capabilities,
		BoundedCloser closer,
		Func<ValueTask> releaseSlot,
		Action? onLost = null,
		CancellationToken lostToken = default)
	{
		ArgumentNullException.ThrowIfNull(endpoint);
		ArgumentNullException.ThrowIfNull(info);
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(capabilities);
		ArgumentNullException.ThrowIfNull(closer);
		ArgumentNullException.ThrowIfNull(releaseSlot);

		Endpoint = endpoint;
		Info = info;
		_connection = connection;
		FenceToken = fenceToken;
		LostToken = lostToken;
		_capabilities = capabilities;
		_releaseSlot = releaseSlot;
		_onLost = onLost;

		// The connection is closed once, by a lost lease or by disposal, and a close that does not end is abandoned at the limit of the closer.
		_close = new Lazy<Task>(() => closer.RunAsync(() => Task.Run(() => _connection.DisposeAsync().AsTask(), CancellationToken.None)).AsTask());

		// Registering last: a token that is already cancelled runs the callback at once, and it needs every field above.
		_lostRegistration = lostToken.CanBeCanceled ? lostToken.Register(OnLost) : default;
	}

	/// <summary>Gets the endpoint that is leased.</summary>
	public ResolvedEndpoint Endpoint { get; }

	/// <summary>Gets what the connect step learned about the server.</summary>
	public DeviceEndpointInfo Info { get; }

	/// <inheritdoc/>
	public string Identity => Endpoint.Identity;

	/// <inheritdoc/>
	public long FenceToken { get; }

	/// <inheritdoc/>
	public CancellationToken LostToken { get; }

	/// <summary>Gets the connection object of the package of the protocol. The lease owns it and disposes it.</summary>
	/// <typeparam name="T">The type of the connection, or a type that it implements.</typeparam>
	/// <returns>The connection.</returns>
	/// <exception cref="InvalidOperationException">The connection is not a <typeparamref name="T"/>.</exception>
	/// <exception cref="ObjectDisposedException">The lease was disposed.</exception>
	/// <exception cref="DeviceConnectionException">The lease was lost.</exception>
	public T Connection<T>()
		where T : class
	{
		ThrowIfUnusable();
		return _connection as T ?? throw new InvalidOperationException(WRONG_CONNECTION_MESSAGE);
	}

	/// <inheritdoc/>
	public ValueTask<T?> GetCapabilityAsync<T>(CancellationToken cancellationToken = default)
		where T : class
	{
		ThrowIfUnusable();
		return _capabilities.GetAsync<T>(cancellationToken);
	}

	/// <summary>Closes the facilities and then the connection, and gives the slot back. It does not throw, and only the first call does anything.</summary>
	/// <returns>A task that ends when the slot is given back.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: a slot that cannot be given back frees itself when the lease expires.")]
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await _lostRegistration.DisposeAsync().ConfigureAwait(false);
		await _capabilities.DisposeAsync().ConfigureAwait(false);
		await _close.Value.ConfigureAwait(false);
		try
		{
			await _releaseSlot().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	private void OnLost()
	{
		// The token runs the callback once.
		Volatile.Write(ref _lost, 1);
		_ = _close.Value;
		_onLost?.Invoke();
	}

	private void ThrowIfUnusable()
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
		if (Volatile.Read(ref _lost) != 0)
		{
			throw new DeviceConnectionException(DeviceSessionLease.LOST_MESSAGE);
		}
	}
}
