// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Endpoints;

/// <summary>
/// What every lease of a device gives, whichever protocol it connects with. Disposing it ends the connection and gives the slot of the device back.
/// </summary>
public interface IDeviceLeaseHandle : IAsyncDisposable
{
	/// <summary>Gets the identity of the leased device.</summary>
	string Identity { get; }

	/// <summary>Gets the fencing token of the lease.</summary>
	long FenceToken { get; }

	/// <summary>Gets a token that is cancelled when the lease is lost.</summary>
	CancellationToken LostToken { get; }

	/// <summary>Gets a facility of the leased connection.</summary>
	/// <typeparam name="T">The facility.</typeparam>
	/// <param name="cancellationToken">A token to cancel the request.</param>
	/// <returns>The facility, or <see langword="null"/> when no provider offers it for this connection.</returns>
	/// <exception cref="ObjectDisposedException">The lease was disposed.</exception>
	/// <exception cref="DeviceConnectionException">The lease was lost.</exception>
	ValueTask<T?> GetCapabilityAsync<T>(CancellationToken cancellationToken = default)
		where T : class;
}
