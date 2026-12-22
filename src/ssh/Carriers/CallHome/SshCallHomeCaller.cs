// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Carriers.CallHome;

/// <summary>
/// The server's side of call home: it opens the connection to a client, serves it and calls again when it ends.
/// </summary>
/// <remarks>
/// <para>
/// Only the roles of TCP are turned around, so what serves the carrier is an SSH server. Keepalives are global requests
/// under a name that no client knows and that want a reply, so that any reply shows the client is there.
/// </para>
/// <para>
/// Specification: RFC 8071 sections 1.4 and 4.1.
/// </para>
/// </remarks>
public sealed class SshCallHomeCaller : IAsyncDisposable
{
	/// <summary>Initializes a new instance of the <see cref="SshCallHomeCaller"/> class.</summary>
	/// <param name="options">Where to call and how to keep the connection.</param>
	/// <param name="serve">
	/// Runs the SSH server over a carrier up to an authenticated connection. It is cancelled when the client has not
	/// authenticated in time, and it takes the carrier over.
	/// </param>
	/// <param name="connector">Opens the carrier; <see langword="null"/> opens a TCP connection.</param>
	public SshCallHomeCaller(
		SshCallHomeCallerOptions options,
		Func<ISshCarrier, CancellationToken, ValueTask<ISshConnection>> serve,
		ISshCarrierConnector? connector = null) => throw new NotImplementedException();

	/// <summary>Starts calling in the background.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	/// <exception cref="InvalidOperationException">Thrown when no port is set.</exception>
	public ValueTask StartAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <summary>Stops calling and closes the connection; no call is made after it returns.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="ValueTask"/> that represents the asynchronous operation.</returns>
	public ValueTask StopAsync(CancellationToken cancellationToken = default) => throw new NotImplementedException();

	/// <inheritdoc/>
	public ValueTask DisposeAsync() => throw new NotImplementedException();
}
