// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

#pragma warning disable GBNP0003 // the endpoint model is experimental; NetTiller.Core implements it

using GoldBull.NetTiller.Core.Capabilities;

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// An open connection of an endpoint: the connection of the package, the facilities that were asked of it, the connection that carries it, and the slot it counts in. A <see cref="DeviceEndpointLease"/> lends it to one caller at a time.
/// </summary>
internal sealed class EndpointSession : IAsyncDisposable
{
	private readonly DeviceFileConnection? _carrier;

	private readonly Func<ValueTask> _releaseSlot;

	private readonly Lazy<Task> _cut;

	private int _disposed;

	internal EndpointSession(IAsyncDisposable connection, DeviceEndpointInfo info, LeaseCapabilities capabilities, BoundedCloser closer, Func<ValueTask> releaseSlot, DeviceFileConnection? carrier = null)
	{
		ArgumentNullException.ThrowIfNull(connection);
		ArgumentNullException.ThrowIfNull(info);
		ArgumentNullException.ThrowIfNull(capabilities);
		ArgumentNullException.ThrowIfNull(closer);
		ArgumentNullException.ThrowIfNull(releaseSlot);

		Connection = connection;
		Info = info;
		Capabilities = capabilities;
		_releaseSlot = releaseSlot;
		_carrier = carrier;

		// The connection is closed once, by a lost lease or by disposal, and a close that does not end is abandoned at the limit of the closer. The connection that carries it closes after it.
		_cut = new Lazy<Task>(() => CloseConnectionAsync(closer));
	}

	internal IAsyncDisposable Connection { get; }

	internal DeviceEndpointInfo Info { get; }

	internal LeaseCapabilities Capabilities { get; }

	// Only a carrier says whether it is still up; the connection of a package is asked nothing.
	internal bool IsAlive => _carrier?.Transport.IsAlive ?? true;

	/// <summary>Closes the connection and its carrier, and keeps the facilities and the slot, which the disposal gives up.</summary>
	/// <returns>A task that ends when both are closed or abandoned, the same task for every call.</returns>
	internal Task CutAsync() => _cut.Value;

	/// <summary>Closes the facilities, then the connection and its carrier, and gives the slot back. It does not throw, and only the first call does anything.</summary>
	/// <returns>A task that ends when the slot is given back.</returns>
	[SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "Disposal must never throw: a slot that cannot be given back frees itself when the lease expires.")]
	public async ValueTask DisposeAsync()
	{
		if (Interlocked.Exchange(ref _disposed, 1) != 0)
		{
			return;
		}

		await Capabilities.DisposeAsync().ConfigureAwait(false);
		await CutAsync().ConfigureAwait(false);
		try
		{
			await _releaseSlot().ConfigureAwait(false);
		}
		catch (Exception ex) when (ex is not OutOfMemoryException)
		{
			_ = ex;
		}
	}

	private async Task CloseConnectionAsync(BoundedCloser closer)
	{
		_ = await closer.RunAsync(() => Task.Run(() => Connection.DisposeAsync().AsTask(), CancellationToken.None)).ConfigureAwait(false);
		if (_carrier is not null)
		{
			await _carrier.DisposeAsync().ConfigureAwait(false);
		}
	}
}
