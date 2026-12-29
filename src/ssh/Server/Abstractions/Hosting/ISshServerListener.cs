// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.Ssh.Server.Hosting;

/// <summary>
/// A place that takes the connections of a server.
/// </summary>
/// <remarks>
/// <para>
/// The server applies the carrier layers to what it accepts, without waiting for them before it accepts again. Address
/// policies then use the address of the carrier that comes out of the layers. So does the limit per source where a layer
/// replaces the address (<see cref="ISshCarrierLayer.ReplacesRemoteEndPoint"/>); else it applies to the accepted one.
/// </para>
/// <para>
/// Disposing it stops listening. Carriers it handed out stay open. The server calls <see cref="AcceptAsync"/> once at a
/// time, and can dispose the listener while a call waits.
/// </para>
/// <para>
/// Specification: RFC 4253 section 4.
/// </para>
/// </remarks>
public interface ISshServerListener : IAsyncDisposable
{
	/// <summary>Gets the address it listens on.</summary>
	/// <value>
	/// With the port it actually has; <see langword="null"/> when it has no network address, or listens on several.
	/// </value>
	EndPoint? LocalEndPoint { get; }

	/// <summary>Waits for the next connection.</summary>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>
	/// A <see cref="ValueTask{TResult}"/> that returns the carrier, which the caller owns. Any exception other than the
	/// ones below means that one accept failed: the server logs it, waits and calls again. The wait is short at first,
	/// doubles while accepts keep failing, is at most one second and starts over after an accept that succeeds.
	/// </returns>
	/// <exception cref="ObjectDisposedException">Thrown when the listener is disposed, a pending call included.</exception>
	/// <exception cref="OperationCanceledException">Thrown when the token is cancelled.</exception>
	ValueTask<ISshCarrier> AcceptAsync(CancellationToken cancellationToken = default);
}
