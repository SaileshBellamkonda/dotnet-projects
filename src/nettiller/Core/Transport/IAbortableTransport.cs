// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Transport;

/// <summary>
/// A transport whose connection can be torn down from any thread without waiting: the way to free a call that is blocked inside the wire library and
/// cannot be cancelled by a token.
/// </summary>
/// <remarks>
/// <para>
/// A transport that sits on a library with blocking calls (a shell read, a channel open, a close) cannot honour a <see cref="CancellationToken"/> inside those calls.
/// The only interrupt such a library supports is closing the connection under the blocked call, so the owner of the transport (the session, the lease) calls
/// <see cref="Abort"/> when it gives up on an operation: a cancelled command, an expired deadline, an output limit that was hit, a close that did not finish in time.
/// </para>
/// <para>
/// <see cref="Abort"/> starts the teardown and returns. It never blocks, never throws, is idempotent, and is safe to call from any thread, including a cancellation
/// callback and the transport's own threads. After it was called <see cref="IDeviceTransport.IsAlive"/> is <see langword="false"/>, every pending and later
/// <see cref="IDeviceTransport.WaitForDataAsync"/> completes (with the output that arrived before the abort still readable), and later writes fail with a
/// <see cref="DeviceConnectionException"/>. The teardown itself runs on a thread of its own and closes the connection in the order the wire library requires (a library
/// whose stream and channel disposal deadlock against each other when the stream is disposed first closes the client first and the streams after it).
/// </para>
/// <para>
/// <see cref="IAsyncDisposable.DisposeAsync"/> remains required after an abort: it waits, bounded by the close limit of the connection, for the teardown that
/// <see cref="Abort"/> started, and releases what is left.
/// </para>
/// </remarks>
public interface IAbortableTransport
{
	/// <summary>Starts tearing the connection down and returns at once, without waiting for the teardown.</summary>
	/// <remarks>
	/// <para>Idempotent; the first call starts the teardown and every later call, from any thread, does nothing. The method never throws.</para>
	/// </remarks>
	void Abort();
}
