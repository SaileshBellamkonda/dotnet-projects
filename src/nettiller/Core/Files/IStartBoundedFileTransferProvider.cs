// ----------------------------------------------------------------------------------
// Copyright (c) 2026 Sailesh Bellamkonda.
// Licensed under the MIT License. See LICENSE file in the project root for full license information.
// ----------------------------------------------------------------------------------

namespace GoldBull.NetTiller.Core.Files;

/// <summary>
/// An <see cref="IFileTransferProvider"/> that bounds the time the device takes to start answering, separately from the limit of the whole transfer.
/// </summary>
/// <remarks>
/// <para>
/// A device or server that refuses or swallows the command that starts the transfer can stay silent for good while the connection stays up, and the library that carries the channel does not always report the refusal.
/// The only limit left is then the one of the whole transfer (<see cref="NetTillerOptions.FileTransferTimeout"/>, 30 minutes by default). A provider that implements this interface fails such a transfer much
/// sooner: when the device has said nothing within <c>startTimeout</c> of the start of the exchange, the transfer ends with a <see cref="DeviceFileTransferException"/> of a fixed sentence and the channel is closed.
/// </para>
/// <para>
/// The interface is the seam between the file transfer orchestration of the core and the file transfer codecs of the transport packages: the SCP codec of the SSH package and a codec of a package written by a third party
/// implement it through the same public contract. The orchestration calls <see cref="TransferAsync(FileTransferDirection, string, Stream, UnixFileMode?, TimeSpan, CancellationToken)"/> with the configured
/// <see cref="NetTillerOptions.FileTransferStartTimeout"/> when a provider implements the interface, and <see cref="IFileTransferProvider.TransferAsync"/> otherwise; a provider that does not implement it (a test double,
/// a simple codec) keeps the limit of the whole transfer only.
/// </para>
/// </remarks>
public interface IStartBoundedFileTransferProvider : IFileTransferProvider
{
	/// <summary>Moves one file, failing when the device does not start the transfer within <paramref name="startTimeout"/>.</summary>
	/// <param name="direction">Whether the file is sent to the device or fetched from it.</param>
	/// <param name="remotePath">The path of the file on the device.</param>
	/// <param name="local">The stream the content is read from (put) or written to (get).</param>
	/// <param name="createMode">The permissions of the file a put creates, or <see langword="null"/> for the default of the codec.</param>
	/// <param name="startTimeout">The longest time from the start of the exchange to the first answer of the device. Positive.</param>
	/// <param name="cancellationToken">A <see cref="CancellationToken"/> to observe while waiting for the task to complete.</param>
	/// <returns>A <see cref="Task{TResult}"/> that returns the number of bytes moved.</returns>
	/// <exception cref="DeviceFileTransferException">The device did not start the transfer in time, or any failure that <see cref="IFileTransferProvider.TransferAsync"/> reports.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="startTimeout"/> is not positive.</exception>
	/// <remarks>
	/// <para>This method is asynchronous and supports cancellation via the <paramref name="cancellationToken"/> parameter.</para>
	/// </remarks>
	Task<FileTransferResult> TransferAsync(
		FileTransferDirection direction,
		string remotePath,
		Stream local,
		UnixFileMode? createMode,
		TimeSpan startTimeout,
		CancellationToken cancellationToken);
}
