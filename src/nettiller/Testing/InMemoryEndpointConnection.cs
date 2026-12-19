// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Testing;

/// <summary>
/// A connection to an <see cref="InMemoryEndpointDevice"/>.
/// </summary>
[Experimental("GBNP0003", Message = "The operation runner is experimental: it has no protocol package yet and may change in a minor release.")]
public sealed class InMemoryEndpointConnection : IAsyncDisposable
{
	private readonly InMemoryEndpointDevice _device;

	private int _disposed;

	internal InMemoryEndpointConnection(InMemoryEndpointDevice device)
	{
		_device = device;
	}

	/// <summary>Sends a request and waits for its answer.</summary>
	/// <param name="request">The request.</param>
	/// <param name="cancellationToken">A token to cancel the wait.</param>
	/// <returns>The answer.</returns>
	/// <exception cref="ObjectDisposedException">The connection was closed; nothing reached the device.</exception>
	/// <exception cref="InvalidOperationException">No rule answers the request.</exception>
	public ValueTask<string> SendAsync(string request, CancellationToken cancellationToken = default)
	{
		ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);
		cancellationToken.ThrowIfCancellationRequested();

		return _device.ExchangeAsync(request, cancellationToken);
	}

	/// <summary>Closes the connection.</summary>
	/// <returns>A completed task.</returns>
	public ValueTask DisposeAsync()
	{
		Volatile.Write(ref _disposed, 1);
		return ValueTask.CompletedTask;
	}
}
