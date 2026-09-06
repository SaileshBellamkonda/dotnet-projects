// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// Moves the bytes of one file between a stream and a path on the device.
/// </summary>
/// <remarks>
/// <para>
/// This is the codec half of a file transfer. The orchestration stays in Core: it resolves and confines the local path (<see cref="FileTransferRequest.LocalPath"/>), checks free space
/// and existing files with the platform's commands, stages an upload under a temporary name, hashes the content while it streams, verifies the hash on the device, and fills the parts of
/// <see cref="FileTransferResult"/> that need those steps (<see cref="FileTransferResult.Sha256"/>, <see cref="FileTransferResult.Verified"/>,
/// <see cref="FileTransferResult.Skipped"/>, <see cref="FileTransferResult.Duration"/>). A provider only moves bytes, so it never sees a local path, never decides whether a
/// destination may be replaced, and never runs a device command other than the one that carries the protocol.
/// </para>
/// <para>
/// A protocol package implements the provider over a channel that it opens on the connection of the lease, so a transfer needs no second connection when the
/// platform multiplexes channels. The provider is obtained from the lease as a capability (<see cref="IDeviceCapabilityProvider{T}"/>).
/// </para>
/// <para>
/// A transfer is cancellable and bounded: cancelling the token ends the transfer within a bound and leaves no half-open channel. The provider reads and writes <c>local</c> in blocks and never
/// buffers the whole file.
/// </para>
/// </remarks>
public interface IFileTransferProvider
{
	/// <summary>Gets the name of the protocol the provider speaks.</summary>
	/// <value>A short lower-case name such as <c>scp</c>, used in logs and as a telemetry tag.</value>
	string Protocol { get; }

	/// <summary>Moves a file between <paramref name="local"/> and <paramref name="remotePath"/>.</summary>
	/// <param name="direction"><see cref="FileTransferDirection.Put"/> reads <paramref name="local"/> to its end and writes it to the device; <see cref="FileTransferDirection.Get"/> reads the file on the device and writes it to <paramref name="local"/>.</param>
	/// <param name="remotePath">The full path on the device, already validated for the platform by the orchestration.</param>
	/// <param name="local">The local side: a readable stream for a put, a writable stream for a get. The provider does not
	/// dispose it. A stream for a put reports its <see cref="Stream.Length"/> and <see cref="Stream.Position"/>: the
	/// protocol announces the size before the first byte, and the provider sends exactly <c>Length - Position</c>
	/// bytes.</param>
	/// <param name="createMode">The permissions the file is created with on the device for a put, or <see langword="null"/> for the server's default. Ignored for a get.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns a result with <see cref="FileTransferResult.BytesTransferred"/> set; the other members are the orchestration's.</returns>
	/// <remarks>
	/// <para>
	/// A failure of the protocol (the server refused the path, the connection dropped, fewer bytes arrived than announced) throws a <see cref="DeviceFileTransferException"/> whose message names
	/// no path and no device text.
	/// </para>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	Task<FileTransferResult> TransferAsync(
		FileTransferDirection direction,
		string remotePath,
		Stream local,
		UnixFileMode? createMode = null,
		CancellationToken cancellationToken = default);
}
